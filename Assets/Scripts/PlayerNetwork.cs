using Mirror;
using UnityEngine;

/// Player stile HaxBall:
/// v = v * damping + input * acceleration
/// - damping ≈ 0.965 (slitta dopo aver mollato)
/// - acceleration bassa → parte graduale
/// - cap a maxSpeed
[RequireComponent(typeof(Rigidbody2D), typeof(NetworkIdentity))]
public partial class PlayerNetwork : NetworkBehaviour
{
    [Header("Move Physics")]
    [Range(0.90f, 0.999f)] public float dampingPerTick = 0.97f; // tuning attuale
    public float acceleration = 24.0f;                            // tuning attuale
    public float maxSpeed = 9.5f;

    [Header("Hold slow (da HaxKick)")]
    [SyncVar] public float holdSpeedMultiplier = 1f; // 0.3..1 set da HaxKick (1 = nessun rallentamento in hold)

    [SyncVar] float _holdMultiplier = 1f;
    float _originalDrag = -1f;

    Rigidbody2D rb;

    // input ricevuto dal client (server-authoritative)
    [SyncVar] Vector2 serverInput;

    [Header("Testing / Debug")]
    [Tooltip("Se true, l'Update NON legge input dal client (utile nei PlayMode tests).")]
    public bool disableClientInputForTests = false;

    [Header("Anti-magnetism chase")]
    [Tooltip("Se true, applica un piccolo cuscinetto quando insegui la palla da dietro per evitare contatto perfetto (effetto calamita). DEPRECATED: prefer HB_PlayerKick gating instead.")]
    public bool enableAntiMagnetChase = false;  // Disabled: contact gating is now handled in HB_PlayerKick
    [Tooltip("Gap aggiuntivo oltre sumR quando insegui la palla da dietro (m).")]
    public float chaseExtraGap = 0.02f;
    [Tooltip("Minima closing speed lungo la direzione palla per considerare un vero push (m/s). Sotto questa soglia, applichiamo il cuscinetto.")]
    public float chaseMinClosingSpeed = 0.2f;

    // Riferimento alla ball per il cuscinetto (in gioco lo setti via Inspector o con uno script di bootstrap)
    public HB_Ball ballForChase;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.gravityScale = 0f;
        rb.drag = 0f;          // niente drag: tutto via damping
        rb.angularDrag = 0f;
        rb.freezeRotation = true;
        rb.interpolation = RigidbodyInterpolation2D.None;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
    }

    void Update()
    {
        // Nei test non vogliamo toccare NetworkClient / isLocalPlayer
        if (disableClientInputForTests)
            return;

        if (!isLocalPlayer) return;

        Vector2 input = new Vector2(
            Input.GetAxisRaw("Horizontal"),
            Input.GetAxisRaw("Vertical")
        ).normalized;

        CmdSetInput(input);
    }

    [Command(channel = Channels.Unreliable)]
    void CmdSetInput(Vector2 input) => serverInput = input;

    [ServerCallback]
    void FixedUpdate()
    {
        if (rb == null) rb = GetComponent<Rigidbody2D>();

        // damping per tick
        rb.velocity *= dampingPerTick;

        // spinta con input (ridotta in hold)
        float accel = acceleration * Mathf.Clamp01(holdSpeedMultiplier);
        rb.velocity += serverInput * accel * Time.fixedDeltaTime;

        // cap velocità
        if (rb.velocity.sqrMagnitude > maxSpeed * maxSpeed)
            rb.velocity = rb.velocity.normalized * maxSpeed;

        // --- Anti-magnetism chase (solo se attivo e ball nota) ---
        if (enableAntiMagnetChase && ballForChase != null)
        {
            ApplyChaseCushion(ballForChase);
        }
    }

    [Server]
    public void ServerSetHoldMultiplier(float m)
    {
        _holdMultiplier = Mathf.Clamp01(m);

        var rb = GetComponent<Rigidbody2D>();
        if (!rb) return;

        if (_originalDrag < 0f) _originalDrag = rb.drag; // cattura una volta il drag di partenza

        // Più basso è il moltiplicatore, più aumentiamo il drag momentaneamente.
        // 0.55 → un po’ di freno; 1.0 → drag originale.
        float extraDragFactor = 8f; // se vuoi più/meno effetto, cambia questo.
        rb.drag = _originalDrag + (1f - _holdMultiplier) * extraDragFactor;
    }

    /// <summary>
    /// Applica un piccolo "cuscinetto" di distanza quando stai inseguendo la palla da dietro,
    /// per evitare di arrivare a contatto perfetto (sumR), che visivamente sembra calamita.
    /// Non tocca i casi in cui stai davvero spingendo forte (closingSpeed alta).
    /// </summary>
    void ApplyChaseCushion(HB_Ball ball)
    {
        // Leggi posizione e velocità palla
        Vector2 bpos = ball.pos;
        Vector2 bvel = ball.vel;
        Vector2 ppos = rb.position;
        Vector2 pvel = rb.velocity;

        // Se la palla è praticamente ferma, non applichiamo nulla.
        if (bvel.sqrMagnitude < 0.01f)
            return;

        float playerR = 0.5f; // di default; se vuoi puoi esporlo o leggerlo da un componente
        float sumR = playerR + ball.radius;

        Vector2 toBall = bpos - ppos;
        float dist = toBall.magnitude;
        if (dist < 1e-6f) return;

        Vector2 n = toBall / dist;

        // closingSpeed lungo la congiungente player->ball
        float pN = Vector2.Dot(pvel, n);
        float bN = Vector2.Dot(bvel, n);
        float closingSpeed = pN - bN;

        // Stai "dietro" la palla lungo la direzione di movimento X (semplificato: stessa direzione)
        // e sei molto vicino ma non vuoi sfondare.
        float safeDist = sumR + chaseExtraGap;

        // Se sei già più lontano della soglia, non fare nulla.
        if (dist >= safeDist)
            return;

        // Se stai veramente spingendo in avanti (closingSpeed alta), non applichiamo cuscinetto:
        // lasceremo che la logica di contatto faccia il suo lavoro.
        if (closingSpeed > chaseMinClosingSpeed)
            return;

        // Qui: sei troppo vicino (dist < safeDist) ma NON stai spingendo forte.
        // "Riposizioniamo" leggermente il player in modo da mantenere safeDist,
        // senza toccare troppo la velocità per non rompere il feeling generale.
        Vector2 targetPos = bpos - n * safeDist;

        // Sposta direttamente la posizione server del player (e rb)
        rb.position = targetPos;
        // Se la velocità punta ancora troppo verso la palla, riduciamo solo la componente radiale.
        float vN = Vector2.Dot(rb.velocity, n);
        if (vN > 0f)
            rb.velocity -= n * vN * 0.8f; // rimuovi quasi tutta la componente verso la palla
    }
}