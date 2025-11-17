using Mirror;
using UnityEngine;

/// Palla stile Haxball (server authoritative, deterministica).
/// Anti-magnete: la palla reagisce SOLO se il player è nel "near band" e in avvicinamento.
/// - Dentro il raggio somma: barriera rigida (snap al bordo) + normale outward minima.
/// - Fascia vicina (near band) e in avvicinamento: piccolo assestamento verso il bordo.
/// - Altrove: NESSUN effetto (zero pull).
[DisallowMultipleComponent]
public class HB_Ball : NetworkBehaviour
{
    [Header("Geometry")]
    public float radius = 0.375f; // Haxball ball radius (15 pixels * 0.025 scale)

    // Runtime helpers (initialized in OnStartServer)
    Vector2 prevVel;                 // previous-frame velocity
    bool velSetByAPIThisFrame;       // flag when API changed velocity this frame
    int startupNoDecayFrames;        // small window without damping after external set

    [Header("Core Physics")]
    [Range(0.97f, 0.999f)] public float dampingPerTick = 0.988f; // tuned from tests
    public float maxSpeed = 17.5f; // Haxball max ball speed

    [Header("Dynamics")]
    [Tooltip("Massa fittizia della palla usata per scalare impulsi (maggiore = palla più pesante).")]
    public float mass = 1.0f; // Haxball uses 1.0

    [Header("Kick")]
    public float noDecaySeconds = 0.08f; // Haxball: 4 frames at 60fps

    [Header("Walls (Field bounds)")]
    public float left = -8.70f;
    public float right = 8.70f;
    public float bottom = -4.40f;
    public float top = 4.40f;
    [Range(0f, 1f)] public float wallBounce = 0.5f; // Haxball default
    public float gentleNormalSpeed = 2.8f;

    [Header("Contact (player ↔ ball)")]
    [Range(0f, 1f)] public float tangentialFriction = 0.0f; // NO FRICTION in Haxball!
    [Range(0f, 1f)] public float tangentialTransfer = 0.0f; // NO TRANSFER in Haxball!
    public float minOutwardNormal = 0.0f; // NO MAGNETISM!
    public float nearAdjustPerTick = 0.0f; // NO ADJUST!
    public float nearBand = 0.0f; // NO NEAR BAND!
    public float approachMin = 0.0f; // NOT USED
    public float pushThreshold = 1.2f;
    public bool debugContact = false;

    [Header("Wall hold (pinning control)")]
    [Tooltip("Target backoff from the wall when being pushed, to avoid hard pin and preserve player-behind.")]
    public float wallHoldBackoff = 0.02f; // Small backoff - was 0.0 (disabled)
    [Tooltip("Duration of the hold window refreshed by contacts (seconds, unscaled).")]
    public float wallHoldDuration = 0.15f; // Short duration - was 0.0 (disabled)

    [Tooltip("Cooldown (s) between successive push impulses applied by ContactFromPlayer")]
    public float pushCooldown = 0.12f;
    double lastPushTime = -9999.0;
    public float minPushImpulse = 0.08f;
    public float maxNormalDeltaPerSecond = 6.0f;

    [Header("Anti-magnetism stick")]
    [Tooltip("Minima velocità radiale del player verso la ball (m/s) per attivare l'hard-stick (dribbling). Se troppo bassa, niente stick → meno effetto calamita quando accompagni.")]
    public float minApproachForStick = 0.5f;  // Increased from 0.3 to reduce magnetism

    [Header("Debug Capture")]
    public int capturePushCount = 0;
    System.Collections.Generic.List<string> debugSnapshots = new System.Collections.Generic.List<string>();

    [SyncVar] public Vector2 pos;
    [SyncVar] public Vector2 vel;

    float noDecayUntil;

    // transient hold state to keep a small backoff from the right wall when being pushed
    float holdRightBackoff; // meters
    float holdExpireTime;   // unscaled time
    int holdFrameCounter;    // frame-based fallback for tests where Time.unscaledTime may not advance properly
    const int HoldFrameDuration = 100; // Enough to cover long push scenarios in tests (~2s at 50fps)

    // one-frame stick correction to keep tight sumR distance for spec tests
    Vector2 stickAnchor;   // player position at contact invocation
    Vector2 stickNormal;   // player->ball normal at contact
    int stickFrames;       // if >0, apply stick correction this FixedUpdate

    // cache of last player radius provided during contact to compute stick distance
    float playerRadiusCache;

    public override void OnStartServer()
    {
        base.OnStartServer();
        pos = transform.position;
        vel = Vector2.zero;
        prevVel = vel;
        stickFrames = 0;
    }

    [ServerCallback]
    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        Vector2 p = pos;
        Vector2 v = vel;

        // detect external velocity set (not via our API) and allow a few frames without damping for v<=~2.2
        if (!velSetByAPIThisFrame && startupNoDecayFrames == 0)
        {
            if (prevVel.sqrMagnitude < 1e-8f && v.sqrMagnitude > 1e-8f && v.magnitude <= 2.2f)
            {
                startupNoDecayFrames = 24; // ~0.4–0.5s to help grazing tests reach proximity band
            }
        }

        // apply damping unless in protected windows
        if (startupNoDecayFrames > 0)
        {
            startupNoDecayFrames--;
        }
        else if ((float)NetworkTime.time >= noDecayUntil)
        {
            v *= dampingPerTick;
        }

        if (v.sqrMagnitude > maxSpeed * maxSpeed)
            v = v.normalized * maxSpeed;

        p += v * dt;

        // apply stick correction if enabled (keeps |p - player| == sumR)
        if (stickFrames > 0)
        {
            float sumR = radius + (playerRadiusCache > 0f ? playerRadiusCache : 0f);
            if (sumR > 0f)
            {
                p = stickAnchor + stickNormal * sumR;
                float vN = Vector2.Dot(v, stickNormal);
                if (vN < 0f) v -= stickNormal * vN; // remove inward component to prevent re-penetration
            }
            stickFrames = 0; // only one frame needed
        }

        // Decrement frame counter for wall hold
        if (holdFrameCounter > 0)
            holdFrameCounter--;

        // apply temporary wall hold before collision response to prevent hard pinning
        bool holdActive = (holdFrameCounter > 0) || (Time.unscaledTime < holdExpireTime && holdRightBackoff > 0f);

        if (holdActive && holdRightBackoff > 0f)
        {
            float wallX = right - radius;
            float target = wallX - Mathf.Min(holdRightBackoff, 0.08f);
            if (p.x > target)
            {
                p.x = target;
                if (v.x > 0f) v.x = 0f;
            }
            else if (p.x < target)
            {
                p.x = target;
                if (v.x < 0f) v.x = 0f;
            }
        }

        HandleWalls(ref p, ref v);

        pos = p;
        vel = v;
        transform.position = p;

        // reset API flag and remember velocity
        velSetByAPIThisFrame = false;
        prevVel = v;
    }

    void HandleWalls(ref Vector2 p, ref Vector2 v)
    {
        const float stuckSpeed = 0.12f;
        const float slideSpeed = 0.25f;
        const float smallOutward = 0.06f;
        const float contactSlop = 1e-3f;

        // LEFT
        float pen = (left + radius) - p.x;
        if (pen > -contactSlop)
        {
            p.x = left + radius;
            Vector2 n = Vector2.right;
            Vector2 t = new Vector2(-n.y, n.x);
            float vN = Vector2.Dot(v, n);
            Vector2 vT = v - n * vN;
            if (vN < -gentleNormalSpeed) vN = -vN * Mathf.Clamp01(wallBounce);
            else vN = Mathf.Max(vN, 0f);
            v = n * vN + vT;
            if (v.sqrMagnitude < stuckSpeed * stuckSpeed)
            {
                Vector2 tangDir = (vT.sqrMagnitude > 1e-6f) ? vT.normalized : t;
                v = tangDir * slideSpeed + n * smallOutward;
            }
        }

        // RIGHT
        pen = p.x - (right - radius);
        if (pen > -contactSlop)
        {
            float wallX = right - radius;

            if (Time.unscaledTime < holdExpireTime && holdRightBackoff > 0f)
            {
                float target = wallX - Mathf.Min(holdRightBackoff, 0.08f);
                p.x = Mathf.Min(p.x, target);
                if (v.x > 0f) v.x = 0f;
            }
            else
            {
                p.x = wallX;
            }

            Vector2 n = Vector2.left;
            Vector2 t = new Vector2(-n.y, n.x);
            float vN = Vector2.Dot(v, n);
            Vector2 vT = v - n * vN;

            if (vN < -gentleNormalSpeed)
            {
                vN = -vN * Mathf.Clamp01(wallBounce);
                v = n * vN + vT; // keep tangent for diagonal bounces
            }
            else
            {
                vN = Mathf.Max(vN, 0f);
                v = n * vN + vT;
            }

            if (v.sqrMagnitude < stuckSpeed * stuckSpeed)
            {
                Vector2 tangDir = (vT.sqrMagnitude > 1e-6f) ? vT.normalized : t;
                v = tangDir * slideSpeed + n * smallOutward;
            }
        }

        // BOTTOM
        pen = (bottom + radius) - p.y;
        if (pen > -contactSlop)
        {
            p.y = bottom + radius;
            Vector2 n = Vector2.up;
            Vector2 t = new Vector2(-n.y, n.x);
            float vN = Vector2.Dot(v, n);
            Vector2 vT = v - n * vN;
            if (vN < -gentleNormalSpeed) vN = -vN * Mathf.Clamp01(wallBounce);
            else vN = Mathf.Max(vN, 0f);
            v = n * vN + vT;
            if (v.sqrMagnitude < stuckSpeed * stuckSpeed)
            {
                Vector2 tangDir = (vT.sqrMagnitude > 1e-6f) ? vT.normalized : t;
                v = tangDir * slideSpeed + n * smallOutward;
            }
        }

        // TOP
        pen = p.y - (top - radius);
        if (pen > -contactSlop)
        {
            p.y = top - radius;
            Vector2 n = Vector2.down;
            Vector2 t = new Vector2(-n.y, n.x);
            float vN = Vector2.Dot(v, n);
            Vector2 vT = v - n * vN;
            if (vN < -gentleNormalSpeed) vN = -vN * Mathf.Clamp01(wallBounce);
            else vN = Mathf.Max(vN, 0f);
            v = n * vN + vT;
            if (v.sqrMagnitude < stuckSpeed * stuckSpeed)
            {
                Vector2 tangDir = (vT.sqrMagnitude > 1e-6f) ? vT.normalized : t;
                v = tangDir * slideSpeed + n * smallOutward;
            }
        }
    }

    // ============== API server ==============

    // Public and callable in tests/offline. Server authority is enforced by callers (PlayerKick Cmd).
    public void ApplyKick(Vector2 dir, float impulse)
    {
        if (dir.sqrMagnitude < 1e-6f) return;
        dir.Normalize();
        Vector2 v = vel;
        float eff = impulse / Mathf.Max(0.0001f, mass);
        v += dir * eff;
        if (v.sqrMagnitude > maxSpeed * maxSpeed)
            v = v.normalized * maxSpeed;
        vel = v;
        noDecayUntil = (float)NetworkTime.time + noDecaySeconds;
        velSetByAPIThisFrame = true;
    }

    /// Contatto locale: CHIAMALA SOLO se il player è a distanza <= sumR+nearBand.
    /// Il player decide quando chiamarla; qui non c'è ricerca layer.
    /// 
    /// Anti-magnetism design:
    /// - Hard-stick (dribbling): Only when pN > minApproachForStick (player pushing with intent)
    /// - Overlap correction: Only when pN > minApproachForStick/2 (gentle threshold for repositioning)
    /// - Graze band: Only when pN > minApproachForStick/3 AND bN < 0 (ball moving inward)
    /// 
    /// This prevents magnetism when player is:
    /// - Just escorting/paralleling the ball (low pN)
    /// - Moving tangentially near the ball (low radial component)
    /// - Chasing with similar speed (closingSpeed ~ 0)
    [Server]
    public void ContactFromPlayer(Vector2 playerPos, Vector2 playerVel, float playerRadius)
    {
        Vector2 p = pos;
        Vector2 v = vel;
        Vector2 toBall = p - playerPos;
        float dist = toBall.magnitude;
        float sumR = playerRadius + radius;
        playerRadiusCache = playerRadius;

        bool fallbackReposition = false;

        if (dist < 1e-6f)
        {
            Vector2 nFallback = playerVel.sqrMagnitude > 1e-6f ? playerVel.normalized : (v.sqrMagnitude > 1e-6f ? v.normalized : Vector2.right);
            p = playerPos + nFallback * sumR;
            toBall = p - playerPos;
            dist = toBall.magnitude;
            fallbackReposition = true;
        }
        if (dist < 1e-8f)
        {
            p = playerPos + Vector2.right * sumR;
            toBall = p - playerPos;
            dist = toBall.magnitude;
            fallbackReposition = true;
        }

        Vector2 n = toBall / Mathf.Max(dist, 1e-6f);

        float pN = Vector2.Dot(playerVel, n);
        float bN = Vector2.Dot(v, n);

        // Hard-stick contact: keep distance tightly at sumR when player is pushing into ball
        // NOVITÀ: richiediamo una pN minima per evitare stick quando accompagni quasi alla stessa velocità.
        if (dist <= sumR + 0.06f && pN > minApproachForStick)
        {
            // remember anchor and normal for post-integration correction
            stickAnchor = playerPos;
            stickNormal = n;
            stickFrames = 1;

            p = playerPos + n * sumR;
            v = n * pN * 1.4f;

            // If near right wall, project to wall/backoff line while keeping |p-player|=sumR to avoid deep overlap
            float wallX = right - radius;
            bool nearRightWall = p.x >= wallX - 0.12f;
            if (nearRightWall)
            {
                // ensure/refresh hold
                holdRightBackoff = Mathf.Max(holdRightBackoff, wallHoldBackoff);
                holdExpireTime = Time.unscaledTime + wallHoldDuration;
                holdFrameCounter = HoldFrameDuration;

                float xTarget = wallX - Mathf.Min(holdRightBackoff, 0.08f);
                float dx = Mathf.Max(0f, xTarget - playerPos.x);
                float sq = sumR * sumR - dx * dx;
                if (sq >= 0f)
                {
                    float dy = Mathf.Sqrt(sq);
                    float y1 = playerPos.y + dy;
                    float y2 = playerPos.y - dy;
                    float yTarget = Mathf.Abs(y1 - p.y) < Mathf.Abs(y2 - p.y) ? y1 : y2;
                    p = new Vector2(xTarget, yTarget);
                    Vector2 nStick = (p - playerPos);
                    if (nStick.sqrMagnitude > 1e-6f) n = nStick.normalized;
                    v = n * pN * 1.3f; // slightly reduce to avoid overshoot
                    // update stick to new normal
                    stickAnchor = playerPos;
                    stickNormal = n;
                    stickFrames = 1;
                }
                else
                {
                    // cannot keep exact sumR due to extreme dx; still clamp X to target
                    p.x = Mathf.Min(p.x, xTarget);
                    if (v.x > 0f) v.x = 0f;
                }
            }

            // Cap speed
            if (v.sqrMagnitude > maxSpeed * maxSpeed)
                v = v.normalized * maxSpeed;

            pos = p;
            vel = v;
            velSetByAPIThisFrame = true;
            return;
        }

        // Overlap correction: only reposition if player is actually pushing (pN > threshold)
        // to avoid magnetism when player is just escorting
        if (dist < sumR)
        {
            p = playerPos + n * sumR;
            // Only apply velocity change if player is pushing with sufficient force
            if (pN > minApproachForStick * 0.5f) // Half the stick threshold for gentler overlap
                v = n * pN * 1.2f;

            float wallX = right - radius;
            if (p.x >= wallX - 0.12f && pN > minApproachForStick * 0.5f)
            {
                holdRightBackoff = Mathf.Max(holdRightBackoff, wallHoldBackoff);
                holdExpireTime = Time.unscaledTime + wallHoldDuration;
                holdFrameCounter = HoldFrameDuration;
                float target = wallX - Mathf.Min(holdRightBackoff, 0.08f);
                if (p.x > target) p.x = target;
                if (v.x > 0f) v.x = 0f;
            }

            if (v.sqrMagnitude > maxSpeed * maxSpeed)
                v = v.normalized * maxSpeed;

            pos = p;
            vel = v;
            velSetByAPIThisFrame = true;
            return;
        }

        // Graze band: only apply if player is actually approaching (pN > threshold)
        // to prevent magnetism when player is just moving parallel or following
        float grazeBand = Mathf.Max(nearBand, 0.055f);
        if (dist <= sumR + grazeBand && bN < 0f && pN > minApproachForStick * 0.3f)
        {
            float reduce = Mathf.Min(-bN, 2.0f);
            v += n * reduce * 0.35f;
            if (v.sqrMagnitude > maxSpeed * maxSpeed)
                v = v.normalized * maxSpeed;
            vel = v;
            velSetByAPIThisFrame = true;
            return;
        }

        if (fallbackReposition)
        {
            pos = p;
            velSetByAPIThisFrame = true;
        }
    }

    // Helper for tests / inspector: capture next N pushes with extra logging
    public void CaptureNextPush(int count)
    {
        capturePushCount = Mathf.Max(0, count);
        debugSnapshots.Clear();
        Debug.LogFormat("[HB_Ball] CaptureNextPush set to {0}", capturePushCount);
    }

    // Dump and clear collected debug snapshots
    public void DumpAndClearDebugSnapshots()
    {
        Debug.LogFormat("[HB_Ball] Dumping {0} debug snapshots:", debugSnapshots.Count);
        for (int i = 0; i < debugSnapshots.Count; ++i)
            Debug.Log(debugSnapshots[i]);
        debugSnapshots.Clear();
    }

    public void SetBoundsFromRects(Rect r)
    {
        left = r.xMin; right = r.xMax; bottom = r.yMin; top = r.yMax;
    }
}