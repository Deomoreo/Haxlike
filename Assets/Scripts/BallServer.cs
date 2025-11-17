using Mirror;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(NetworkIdentity))]
public class BallServer : NetworkBehaviour
{
    [Header("Ball Physics")]
    [Range(0.95f, 0.999f)] public float dampingPerTick = 0.992f;
    public float maxSpeed = 24f;
    public float mass = 20f;

    [Header("Post-kick Energy")]
    public float noDecaySeconds = 0.25f;

    [Header("Walls Behavior")]
    [Tooltip("|v_rel⋅n| sotto questo → arrivo gentile → no bounce.")]
    public float gentleNormalRelSpeed = 2.0f; // RIDOTTO per avere più bounce quando serve
    [Tooltip("Gap target dalla parete; correggi solo se separazione < target.")]
    public float wallTargetGap = 0.008f;
    [Tooltip("Max correzione posizione per tick (m).")]
    public float maxGapCorrectionPerTick = 0.008f;
    [Tooltip("Dead-zone per la componente normale (m/s) per evitare vibrazioni.")]
    public float wallNormalDeadZone = 0.15f;

    [Header("Player Contact")]
    public float playerSoftThreshold = 0.9f;
    public float playerHardThreshold = 2.4f;
    [Range(0f, 0.4f)] public float playerRestitution = 0.08f;
    [Range(0f, 0.3f)] public float mediumKeepNormal = 0.02f;
    public float playerMinSeparation = 0.005f;

    [Header("Drag / Driven State")]
    [Tooltip("Finestra (s) considerata recente per logiche accessorie (non più usata per i muri).")]
    public float dragContactWindow = 0.05f;

    // Stato interno
    Rigidbody2D rb;
    float noDecayUntil;
    float preWallSpeed;
    float lastPlayerContactTime;
    bool inPlayerContact; // << NEW: vero contatto in corso

    // Layer cache
    int wallsBallLayer, ballWallLayer, playersLayer, ballPlayerLayer;

    public override void OnStartServer()
    {
        base.OnStartServer();
        rb = GetComponent<Rigidbody2D>();
        rb.mass = mass;
        rb.gravityScale = 0f;
        rb.drag = 0f;
        rb.angularDrag = 0f;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.None;

        wallsBallLayer = LayerMask.NameToLayer("WallsBall");
        ballWallLayer = LayerMask.NameToLayer("Ball_Wall");
        playersLayer = LayerMask.NameToLayer("Players");
        ballPlayerLayer = LayerMask.NameToLayer("Ball_Player");
    }

    [ServerCallback]
    void FixedUpdate()
    {
        if (Time.time >= noDecayUntil)
            rb.velocity *= dampingPerTick;

        float maxSq = maxSpeed * maxSpeed;
        if (rb.velocity.sqrMagnitude > maxSq)
            rb.velocity = rb.velocity.normalized * maxSpeed;
    }

    [Server]
    public void KickContact(Vector2 dir, float impulse, NetworkIdentity _)
    {
        if (dir.sqrMagnitude < 1e-6f) return;
        dir.Normalize();
        rb.AddForce(dir * impulse, ForceMode2D.Impulse);
        noDecayUntil = Time.time + noDecaySeconds;
    }

    [Server]
    public void ServerProjectOutSoft(Vector2 playerCenter, Vector2 dirFromPlayerToBall, float sumR, float eps = 0.002f)
    {
        Vector2 toBall = rb.position - playerCenter;
        float dist = toBall.magnitude;
        float targetDist = sumR + Mathf.Abs(eps);
        float need = targetDist - dist;
        if (need <= 0f) return;

        Vector2 n = (dist > 1e-6f) ? (toBall / dist) :
                    (dirFromPlayerToBall.sqrMagnitude > 1e-12f ? dirFromPlayerToBall.normalized : Vector2.right);

        Vector2 delta = (playerCenter + n * targetDist) - rb.position;
        float maxCorr = 0.015f;
        if (delta.magnitude > maxCorr) delta = delta.normalized * maxCorr;
        rb.MovePosition(rb.position + delta);
    }

    [ServerCallback]
    void OnCollisionEnter2D(Collision2D c)
    {
        int other = c.collider.gameObject.layer;
        int self = c.otherCollider.gameObject.layer;

        // WALLS
        if (other == wallsBallLayer && self == ballWallLayer)
        {
            preWallSpeed = rb.velocity.magnitude;
            var ct = c.GetContact(0);
            Vector2 n = ct.normal;
            float vRelN = Vector2.Dot(c.relativeVelocity, n);

            // NO BOUNCE frontale SOLO se davvero in contatto col player
            if (inPlayerContact)
            {
                float vN = Vector2.Dot(rb.velocity, n);
                if (vN < 0f) rb.velocity -= n * vN;
                return;
            }

            // Arrivo gentile = no bounce
            if (Mathf.Abs(vRelN) < gentleNormalRelSpeed)
            {
                float vN = Vector2.Dot(rb.velocity, n);
                if (Mathf.Abs(vN) > wallNormalDeadZone)
                    rb.velocity -= n * vN;
            }
            return;
        }

        // PLAYER
        if (other == playersLayer && self == ballPlayerLayer)
        {
            inPlayerContact = true;
            lastPlayerContactTime = Time.time;
            HandlePlayerCollisionEnter(c);
            return;
        }
    }

    [ServerCallback]
    void OnCollisionStay2D(Collision2D c)
    {
        int other = c.collider.gameObject.layer;
        int self = c.otherCollider.gameObject.layer;

        if (other == wallsBallLayer && self == ballWallLayer)
        {
            var ct = c.GetContact(0);
            Vector2 n = ct.normal;

            float vN = Vector2.Dot(rb.velocity, n);
            if (Mathf.Abs(vN) > wallNormalDeadZone)
                rb.velocity -= n * vN;

            float sep = ct.separation;
            float need = wallTargetGap - sep;
            if (need > 0f)
            {
                float corr = Mathf.Min(need, maxGapCorrectionPerTick);
                rb.position += n * corr;
            }

            if (Time.time < noDecayUntil && preWallSpeed > 0f)
            {
                Vector2 v = rb.velocity;
                float s = v.magnitude;
                if (s > 1e-4f) rb.velocity = v * (preWallSpeed / s);
            }
        }

        if (other == playersLayer && self == ballPlayerLayer)
        {
            inPlayerContact = true;
            lastPlayerContactTime = Time.time;

            var ct = c.GetContact(0);
            Vector2 n = ct.normal; // player→ball
            float vN = Vector2.Dot(rb.velocity, n);
            if (vN < 0f) rb.velocity -= n * vN;
        }
    }

    [ServerCallback]
    void OnCollisionExit2D(Collision2D c)
    {
        int other = c.collider.gameObject.layer;
        int self = c.otherCollider.gameObject.layer;

        if (other == playersLayer && self == ballPlayerLayer)
        {
            inPlayerContact = false; // << lascia il muro “libero” di rimbalzare
        }
    }

    void HandlePlayerCollisionEnter(Collision2D c)
    {
        var ct = c.GetContact(0);
        Vector2 n = ct.normal; // player→ball
        float vRelN = Vector2.Dot(c.relativeVelocity, n);

        if (vRelN < -playerHardThreshold && playerRestitution > 0f)
        {
            Vector2 v = rb.velocity;
            float vN = Vector2.Dot(v, n);
            Vector2 vT = v - n * vN;
            float newVN = -vN * playerRestitution;
            rb.velocity = vT + n * newVN;
            rb.position += n * playerMinSeparation;
            return;
        }

        if (vRelN < -playerSoftThreshold)
        {
            float vN = Vector2.Dot(rb.velocity, n);
            float keep = Mathf.Clamp01(mediumKeepNormal);
            rb.velocity = rb.velocity - n * vN + n * (vN * keep);
            return;
        }

        if (vRelN < 0f)
        {
            float vN = Vector2.Dot(rb.velocity, n);
            if (vN < 0f) rb.velocity -= n * vN;
        }
    }
}
