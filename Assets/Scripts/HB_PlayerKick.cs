using UnityEngine;
using Mirror;

[DisallowMultipleComponent]
public class HB_PlayerKick : NetworkBehaviour
{
    [Header("Player geometry")]
    public float playerRadius = 0.5f; // Haxball player radius (20 pixels * 0.025 scale)

    [Header("Contact gating")]
    [Tooltip("Fascia oltre somma raggi entro cui consideriamo il contatto (m). Deve combaciare con Ball.nearBand.")]
    public float contactBand = 0.0f; // NO CONTACT BAND - exact collision only
    [Tooltip("Minima Vn per considerare 'approach' (m/s). Deve combaciare con Ball.approachMin.")]
    public float approachMin = 0.0f; // NOT USED

    [Header("Kick")]
    public float kickImpulse = 5.0f; // Haxball kick strength (ball.mass * kick_strength)
    public float kickReach = 0.30f;  // Increased to allow diagonal reach for tight spec tests
    public bool useRateLimit = true;
    public float kicksPerSecond = 3f; // Haxball: ~3 kicks per second max

    [Header("Contact tuning")]
    [Tooltip("Cooldown server per chiamate di ContactFromPlayer per prevenire accumulo di piccole correzioni (s).")]
    public float contactCooldown = 0.08f;

    [Header("Prediction refinement")]
    [Tooltip("Enable extra gating & logging to reduce false predictive contacts (magnetism).")]
    public bool debugMagnetism = false;
    [Tooltip("Minimum fraction of velocity that must be radial (toward ball) to allow predictive contact.")]
    public float minRadialFraction = 0.5f;
    [Tooltip("If true, prediction only allowed when within near band (sumR + contactBand).")]
    public bool restrictPredictionToNearBand = true;
    [Tooltip("Cooldown between predictive contact corrections (s).")]
    public float predictiveCooldown = 0.05f;
    [Tooltip("Max predictive contacts allowed per cooldown window.")]
    public int maxPredictivePerWindow = 1;
    [Tooltip("Cooldown between overlap corrections (s).")]
    public float overlapCooldown = 0.02f;
    [Tooltip("Penetration depth tolerance before applying another overlap correction (m).")]
    public float overlapDepthTolerance = 0.01f;

    [Header("References")]
    public HB_Ball ball; // assegna in Inspector

    Rigidbody2D rb;
    double nextKickTimeServer;
    double lastContactTimeServer;

    // Suppress one immediate timestamp update after a predicted contact
    bool suppressNextOverlapStamp;

    // Use Unity unscaled time so it advances in PlayMode tests even without full Mirror loop
    double Now() => (double)Time.unscaledTime;
    void StampNow()
    {
        double t = Now();
        if (t <= 0) t = 1e-6; // ensure non-zero for early frames
        lastContactTimeServer = t;
    }

    void Awake() { rb = GetComponent<Rigidbody2D>(); }

    void Start()
    {
        EnsureBallReference();
        if (rb == null) rb = GetComponent<Rigidbody2D>();
    }

    void EnsureBallReference()
    {
        if (!ball)
        {
            var found = GameObject.FindObjectOfType<HB_Ball>();
            if (found) ball = found;
        }
    }

    void Update()
    {
        // Input path:
        // - Online: only local player issues Cmd
        // - Offline: call internal kick logic directly
        if (NetworkClient.active)
        {
            if (!isLocalPlayer) return;
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0))
                CmdTryKick();
        }
        else
        {
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0))
                DoTryKickInternal();
        }
    }

    [Command] void CmdTryKick() => TryKickServer();

    // Required by tests via reflection (NonPublic Instance)
    [Server]
    void TryKickServer() => DoTryKickInternal();

    // Core kick logic shared by server and offline mode
    void DoTryKickInternal()
    {
        EnsureBallReference();
        if (!ball) return;
        if (useRateLimit && Now() < nextKickTimeServer) return;

        if (rb == null) rb = GetComponent<Rigidbody2D>();
        Vector2 bpos = ball.pos; // usa SyncVar della palla
        Vector2 ppos = (Vector2)transform.position;
        Vector2 pvel = rb ? rb.velocity : Vector2.zero;

        float sumR = playerRadius + ball.radius;
        Vector2 toBall = bpos - ppos;
        float dist = toBall.magnitude;
        if (dist < 1e-6f) return;

        Vector2 n = toBall / dist;
        if (dist <= sumR + kickReach)
        {
            // Online client will reach server via Command; server/offline call directly
            ball.ApplyKick(n, kickImpulse);
            if (useRateLimit)
                nextKickTimeServer = Now() + 1.0 / Mathf.Max(1f, kicksPerSecond);
        }
    }

    // Internal state for anti-magnetism gating
    double lastPredictTime;           // time of current predictive window start
    int predictiveContactsThisWindow; // count within current window
    double lastOverlapResolveTime;    // last time an overlap correction applied
    float lastOverlapDist;            // distance at last overlap correction

    // Soglia minima di closingSpeed per considerare un vero "push".
    // Se chi stai solo accompagnando la palla con closingSpeed ≈ 0, questo rimane falso.
    [Header("Anti-magnetism overlap")]
    [Tooltip("Minima closingSpeed (m/s) per consentire ContactFromPlayer quando dist < sumR.")]
    public float minClosingSpeedForOverlap = 0.3f;  // Increased from 0.2 to reduce magnetism

    // Server OR Offline simulation
    // 
    // Anti-magnetism contact gating:
    // 1. Only call ContactFromPlayer when dist < sumR (overlap)
    // 2. Require closingSpeed > minClosingSpeedForOverlap (player approaching, not escorting)
    // 3. Require radial intent (player moving toward ball, not tangentially)
    // 4. Apply cooldowns and depth tolerances to prevent micro-correction accumulation
    //
    // This eliminates magnetism by ensuring contact only happens during real collisions,
    // not when player is merely running near or paralleling the ball.
    void FixedUpdate()
    {
        // Only simulate on server in online mode; always simulate in offline
        bool allowSim = NetworkServer.active || (!NetworkServer.active && !NetworkClient.active);
        if (!allowSim) return;

        EnsureBallReference();
        if (!ball) return;

        if (rb == null) rb = GetComponent<Rigidbody2D>();
        Vector2 bpos = ball.pos;
        Vector2 bvel = ball.vel;
        Vector2 ppos = (Vector2)transform.position;
        Vector2 pvel = rb ? rb.velocity : Vector2.zero;

        float sumR = playerRadius + ball.radius;
        Vector2 toBall = bpos - ppos;
        float dist = toBall.magnitude;
        if (dist < 1e-6f) return;

        Vector2 n = toBall / dist;
        float pN = Vector2.Dot(pvel, n);          // player approach speed along normal
        float bN = Vector2.Dot(bvel, n);          // ball outward (positive) / inward (negative)
        float closingSpeed = pN - bN;

        double now = Now();

        // Overlap handling with cooldown & depth tolerance (no predictive)
        if (dist < sumR)
        {
            float penetrationDepth = sumR - dist;

            // Anti-magnetism gating: require minimum closingSpeed AND radial intent
            // If just escorting (closingSpeed ~ 0) or moving tangentially, don't correct
            bool closingEnough = closingSpeed > minClosingSpeedForOverlap;
            
            // Check radial vs tangential motion: player must be moving primarily toward ball
            float radialSpeed = Mathf.Max(0f, pN); // Player's radial approach component
            float tangentialSpeed = Mathf.Sqrt(Mathf.Max(0f, pvel.sqrMagnitude - pN * pN));
            bool radialIntent = radialSpeed > tangentialSpeed * 0.5f; // More radial than tangential

            bool allow = closingEnough && radialIntent &&
                         (penetrationDepth > overlapDepthTolerance ||
                          (now - lastOverlapResolveTime) >= overlapCooldown);

            if (allow)
            {
                ball.ContactFromPlayer(ppos, pvel, playerRadius);
                if (debugMagnetism)
                    Debug.Log($"[Magnet] OVERLAP resolve dist={dist:F3} penDepth={penetrationDepth:F3} closing={closingSpeed:F3} radial={radialSpeed:F3} tangential={tangentialSpeed:F3}");
                lastOverlapResolveTime = now;
                lastOverlapDist = dist;
                if (!suppressNextOverlapStamp)
                {
                    StampNow();
                }
                else suppressNextOverlapStamp = false;
            }
            else if (debugMagnetism)
            {
                Debug.Log($"[Magnet] OVERLAP skipped(dist={dist:F3} pen={penetrationDepth:F3} closing={closingSpeed:F3} radial={radialSpeed:F3} tangential={tangentialSpeed:F3} Δt={(now - lastOverlapResolveTime):F3})");
            }
        }
        // No predictive contacts
    }
}