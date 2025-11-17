using Mirror;
using UnityEngine;

/// <summary>
/// Gestisce il contatto palla↔player tramite TRIGGER (niente collisioni fisiche).
/// - Se il player tocca piano: nessun effetto (no magnete).
/// - Se il player arriva veloce: micro-impulso nella sua direzione (molto lieve).
/// - Il kick resta gestito da PlayerKick → BallServer.KickContact.
///
/// ATTENZIONE: questa versione è stata disattivata per prevenire effetti di "magnetismo".
/// </summary>
[RequireComponent(typeof(BallServer))]
public class BallPlayerContactTrigger : NetworkBehaviour
{
    [Header("Trigger Collider")]
    [Tooltip("CircleCollider2D con IsTrigger=ON che copre la palla.")]
    public CircleCollider2D playerTrigger; // assegna il collider trigger

    [Header("Micro-trasferimento (no kick)")]
    [Tooltip("Soglia di velocità del player sotto la quale non succede nulla.")]
    public float playerSpeedThreshold = 7.5f;

    [Tooltip("Coefficiente dell'impulso applicato quando il player supera la soglia.")]
    public float transferCoeff = 0.08f; // 0.05–0.1

    Rigidbody2D ballRb;

    void Awake()
    {
        ballRb = GetComponent<Rigidbody2D>();
        if (playerTrigger == null)
        {
            playerTrigger = GetComponent<CircleCollider2D>();
            if (playerTrigger != null) playerTrigger.isTrigger = true;
        }
    }

    [ServerCallback]
    void OnTriggerStay2D(Collider2D other)
    {
        // DISABLED: intentionally do nothing to avoid any magnetic pull.
        return;

        /*
        if (playerTrigger == null || other == null) return;
        if (!other.TryGetComponent<PlayerKick>(out var pk)) return;

        // se sta kickando, il colpo arriva da PlayerKick → non fare nulla qui
        //if (pk.isHolding) return;

        // prendi la velocità del player
        if (!other.TryGetComponent<Rigidbody2D>(out var prb)) return;
        float speed = prb.velocity.magnitude;

        // sotto soglia: NIENTE (zero attrazione)
        if (speed < playerSpeedThreshold) return;

        // sopra soglia: micro-impulso nella direzione di marcia del player (molto lieve)
        Vector2 dir = prb.velocity.sqrMagnitude > 0.001f ? prb.velocity.normalized : Vector2.zero;
        if (dir == Vector2.zero) return;

        float impulse = speed * transferCoeff * Time.fixedDeltaTime;
        ballRb.AddForce(dir * impulse, ForceMode2D.Impulse);
        */
    }
}
