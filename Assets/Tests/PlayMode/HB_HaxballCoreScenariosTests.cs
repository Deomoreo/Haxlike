// ============================================================================
// HAXBALL PHYSICS TEST PHILOSOPHY
// ---------------------------------------------------------------------------
// These PlayMode tests are NOT meant to be "gamed" just to turn green.
// They are a specification of the intended Haxball-like behaviour:
//
// - No magnetic attraction of the ball when player is near but not overlapping.
// - Dribbling: when player pushes the ball from behind, ball stays slightly
//   ahead and shares the motion, without jitter or suction.
// - Release: when player stops, ball detaches and slows down, not glued.
// - Wall push: when player pushes ball into a wall, it should stay pinned
//   (no big bounce back) while player is pushing from behind.
// - Kick: short, strong impulse in the correct direction, wall bounce with
//   reduced speed.
//
// When tests fail, the **default** is to adjust implementation (HB_Ball,
// HB_PlayerKick, etc.), not to relax tests.
//
// We only relax tests when they are:
///  - mathematically too strict compared to visually acceptable overlap, OR
///  - inconsistent with the actual intended Haxball behaviour.
//
// DO NOT "fix" tests just to pass them if it would allow obviously wrong
// behaviour (e.g. strong magnet suction, crazy bounces, etc.).
// ============================================================================

using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayModeTests
{
    /// <summary>
    /// Test "core" per verificare il feeling Haxball.
    /// Pochi scenari, ma significativi.
    /// </summary>
    public class HB_HaxballCoreScenariosTests
    {
        GameObject playerObj;
        GameObject ballObj;
        Component playerKick; // HB_PlayerKick
        Component ball;       // HB_Ball

        Type tPlayerKick;
        Type tBall;
        Type tNetworkIdentity;
        Type tNetworkServer;
        PropertyInfo pActive;

        // --- Helpers reflection ---

        Type Find(string name)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = a.GetType(name);
                if (t != null) return t;
                try
                {
                    var by = a.GetTypes().FirstOrDefault(x => x.Name == name);
                    if (by != null) return by;
                }
                catch { }
            }
            return null;
        }

        void SetField(object obj, string name, object value)
        {
            var f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null) { f.SetValue(obj, value); return; }
            var p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) { p.SetValue(obj, value, null); return; }
            throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");
        }

        T GetField<T>(object obj, string name)
        {
            var f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null) return (T)f.GetValue(obj);
            var p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) return (T)p.GetValue(obj, null);
            throw new Exception($"Field/Property '{name}' not found on {obj.GetType().Name}");
        }

        // --- Setup / Teardown base ---

        [SetUp]
        public void Setup()
        {
            tPlayerKick = Find("HB_PlayerKick");
            tBall = Find("HB_Ball");
            tNetworkIdentity = Find("Mirror.NetworkIdentity");
            tNetworkServer = Find("Mirror.NetworkServer");

            Assert.IsNotNull(tPlayerKick, "HB_PlayerKick non trovato");
            Assert.IsNotNull(tBall, "HB_Ball non trovato");
            Assert.IsNotNull(tNetworkIdentity, "Mirror.NetworkIdentity non trovato");

            playerObj = new GameObject("Player_Core");
            ballObj = new GameObject("Ball_Core");

            // NetworkIdentity richiesto da Mirror
            playerObj.AddComponent(tNetworkIdentity);
            ballObj.AddComponent(tNetworkIdentity);

            if (tNetworkServer != null)
            {
                // Inizializza i TimeSample usati da NetworkServer.NetworkEarlyUpdate/LateUpdate
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                var fEarly = tNetworkServer.GetField("earlyUpdateDuration", flags);
                var fLate = tNetworkServer.GetField("lateUpdateDuration", flags);
                var fFull = tNetworkServer.GetField("fullUpdateDuration", flags);

                var tTimeSample = Find("Mirror.TimeSample");
                if (tTimeSample != null && (fEarly != null || fLate != null || fFull != null))
                {
                    // costruttore TimeSample(int capacity)
                    object sample = null;
                    var ctor = tTimeSample.GetConstructor(new[] { typeof(int) });
                    if (ctor != null)
                        sample = ctor.Invoke(new object[] { 60 }); // 60 frame di history
                    else
                        sample = Activator.CreateInstance(tTimeSample);

                    if (fEarly != null) fEarly.SetValue(null, sample);
                    if (fLate != null) fLate.SetValue(null, sample);
                    if (fFull != null) fFull.SetValue(null, sample);
                }

                // attiva il "server" per far funzionare i component NetworkBehaviour
                pActive = tNetworkServer.GetProperty("active", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                pActive?.SetValue(null, true, null);
            }


            playerKick = playerObj.AddComponent(tPlayerKick);
            ball = ballObj.AddComponent(tBall);

            var rb = playerObj.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;

            // Valori base ball
            SetField(ball, "mass", 1f);
            SetField(ball, "radius", 0.24f);
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            // bounds larghi
            var setBounds = ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
            setBounds?.Invoke(ball, new object[] { new Rect(-10, -5, 20, 10) });

            // collegamenti player → ball
            SetField(playerKick, "ball", ball);
            SetField(playerKick, "playerRadius", 0.35f);
            SetField(playerKick, "useRateLimit", false);
        }

        [TearDown]
        public void Teardown()
        {
            pActive?.SetValue(null, false, null);
            if (playerObj) UnityEngine.Object.DestroyImmediate(playerObj);
            if (ballObj) UnityEngine.Object.DestroyImmediate(ballObj);
        }

        // ============= SCENARIO 1 =============
        // Idle vicino alla palla: NO calamita
        [UnityTest]
        public System.Collections.IEnumerator IdlePlayerNearBall_NoMagnetism()
        {
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;

            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            // Player quasi a contatto ma fermo
            float smallGap = 0.03f;
            Vector2 playerStart = new Vector2(-(sumR + smallGap), 0f);
            playerObj.transform.position = playerStart;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = Vector2.zero;

            Vector2 ballStart = GetField<Vector2>(ball, "pos");

            // Simula ~0.5s
            int steps = 30;
            for (int i = 0; i < steps; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            Vector2 ballEnd = GetField<Vector2>(ball, "pos");
            Vector2 ballVel = GetField<Vector2>(ball, "vel");
            float moved = (ballEnd - ballStart).magnitude;

            // La palla non deve essersi incollata e non deve essersi mossa in modo evidente
            Assert.LessOrEqual(moved, 0.02f, $"Ball moved too much while player idle: {moved:F3}");
            Assert.LessOrEqual(ballVel.magnitude, 0.05f, $"Ball gained velocity with idle player: |v|={ballVel.magnitude:F3}");
        }

        // ============= SCENARIO 2 =============
        // Dribbling in spinta: player dietro, palla davanti
        [UnityTest]
        public System.Collections.IEnumerator Dribble_ConstantPush_PlayerBehind_BallAhead()
        {
            // reset ball
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;

            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            float initialGap = 0.01f;

            // Player dietro, palla davanti sullo stesso asse X
            Vector2 playerPos = new Vector2(0f, 0f);
            playerObj.transform.position = playerPos;
            Vector2 ballPos = new Vector2(sumR + initialGap, 0f);
            SetField(ball, "pos", ballPos);
            ballObj.transform.position = ballPos;

            // Velocità costante in avanti
            Vector2 vPlayer = new Vector2(2f, 0f);
            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = Vector2.zero;

            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(mContact, "ContactFromPlayer non trovato su HB_Ball");

            int ticks = 30;
            float epsDist = 0.07f;
            float epsPen = 0.03f;

            for (int i = 0; i < ticks; i++)
            {
                float dt = Time.fixedDeltaTime;
                playerPos += vPlayer * dt;
                playerObj.transform.position = playerPos;

                Vector2 bposBefore = GetField<Vector2>(ball, "pos");
                float distNow = (bposBefore - playerPos).magnitude;

                // Se siamo entro una "fascia" di contatto, applichiamo ContactFromPlayer
                if (distNow <= sumR + 0.2f)
                {
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });
                }

                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 bvel = GetField<Vector2>(ball, "vel");
                float dist = (bpos - playerPos).magnitude;

                // Niente penetrazioni assurde
                Assert.GreaterOrEqual(dist, sumR - epsPen, $"Penetrazione durante dribbling tick {i}: dist={dist:F4}");

                if (i >= 2)
                {
                    // distanza circa di contatto
                    Assert.LessOrEqual(Mathf.Abs(dist - sumR), epsDist,
                        $"Ball non in distanza di contatto al tick {i}: dist={dist:F4}, sumR={sumR:F4}");
                    // la palla non deve andare indietro lungo X
                    Assert.Greater(bvel.x, -0.02f, $"Ball moving backwards during dribble tick {i}: vx={bvel.x:F3}");
                }
            }

            // Alla fine deve avere velocità positiva in X
            Vector2 vFinal = GetField<Vector2>(ball, "vel");
            Assert.Greater(vFinal.x, 0.1f, $"Final ball velocity too small/non-forward: vx={vFinal.x:F3}");
        }

        // ============= SCENARIO 3 =============
        // Rilascio dopo dribbling: la palla si stacca e rallenta
        [UnityTest]
        public System.Collections.IEnumerator Dribble_Then_Release_BallDetachesAndSlowsDown()
        {
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;

            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;
            float initialGap = 0.01f;

            Vector2 playerPos = new Vector2(0f, 0f);
            playerObj.transform.position = playerPos;
            Vector2 ballPos = new Vector2(sumR + initialGap, 0f);
            SetField(ball, "pos", ballPos);
            ballObj.transform.position = ballPos;

            Vector2 vPlayer = new Vector2(2f, 0f);
            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = Vector2.zero;

            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(mContact);

            float epsDist = 0.07f;
            float epsPen = 0.03f;

            // Fase 1: dribbling
            int n1 = 20;
            float distEndPhase1 = 0f;
            for (int i = 0; i < n1; i++)
            {
                float dt = Time.fixedDeltaTime;
                playerPos += vPlayer * dt;
                playerObj.transform.position = playerPos;

                Vector2 bposBefore = GetField<Vector2>(ball, "pos");
                float distNow = (bposBefore - playerPos).magnitude;
                if (distNow <= sumR + 0.2f)
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });

                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                float dist = (bpos - playerPos).magnitude;
                distEndPhase1 = dist;

                Assert.GreaterOrEqual(dist, sumR - epsPen, $"Penetrazione in fase1 tick {i}: dist={dist:F4}");
                if (i >= 2)
                    Assert.LessOrEqual(Mathf.Abs(dist - sumR), epsDist,
                        $"Non a contatto corretto in fase1 tick {i}: dist={dist:F4}, sumR={sumR:F4}");
            }

            Vector2 vEnd1 = GetField<Vector2>(ball, "vel");
            float speedEnd1 = vEnd1.magnitude;

            // Fase 2: player si ferma, la palla deve staccarsi e rallentare
            vPlayer = Vector2.zero;
            rb.velocity = Vector2.zero;

            int n2 = 30;
            float distEndPhase2 = 0f;
            for (int i = 0; i < n2; i++)
            {
                yield return new WaitForFixedUpdate();
                Vector2 bpos = GetField<Vector2>(ball, "pos");
                distEndPhase2 = (bpos - playerPos).magnitude;
            }

            float speedEnd2 = GetField<Vector2>(ball, "vel").magnitude;

            Assert.Greater(distEndPhase2, distEndPhase1 + 0.02f,
                $"Ball non si è staccata abbastanza dopo release: d2={distEndPhase2:F3} d1={distEndPhase1:F3}");
            Assert.Less(speedEnd2, speedEnd1 + 1e-3f,
                $"Ball speed non è diminuita dopo release: v2={speedEnd2:F3} v1={speedEnd1:F3}");
        }

        // ============= SCENARIO 4 =============
        // Spinta contro il muro destro: no rimbalzo, palla "pinnata"
        [UnityTest]
        public System.Collections.IEnumerator PushAgainstRightWall_NoBounce_StaysPinned()
        {
            float right = GetField<float>(ball, "right");
            float radius = GetField<float>(ball, "radius");
            float playerR = GetField<float>(playerKick, "playerRadius");
            float sumR = playerR + radius;

            // palla vicina al muro destro
            float wallX = right - radius;
            Vector2 ballStart = new Vector2(wallX - 0.05f, 0f);
            SetField(ball, "pos", ballStart);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = ballStart;

            // player dietro
            Vector2 playerPos = new Vector2(ballStart.x - (sumR + 0.03f), 0f);
            playerObj.transform.position = playerPos;
            Vector2 vPlayer = new Vector2(2f, 0f);
            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = Vector2.zero;

            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(mContact);

            float epsWallBackoff = 0.08f;
            float epsDist = 0.12f;
            float minBehind = 0.10f;

            int ticks = 60;
            float maxBackoff = 0f;

            for (int i = 0; i < ticks; i++)
            {
                float dt = Time.fixedDeltaTime;
                playerPos += vPlayer * dt;
                playerObj.transform.position = playerPos;

                Vector2 bposBefore = GetField<Vector2>(ball, "pos");
                float distNow = (bposBefore - playerPos).magnitude;
                if (distNow <= sumR + 0.3f)
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });

                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 bvel = GetField<Vector2>(ball, "vel");

                float backoff = Mathf.Max(0f, wallX - bpos.x);
                maxBackoff = Mathf.Max(maxBackoff, backoff);

                if (bpos.x > wallX - 0.02f)
                {
                    // Non deve rimbalzare via con velocità negativa forte
                    Assert.Greater(bvel.x, -0.08f, $"Ball bounced left with vx={bvel.x:F3} (tick {i})");

                    // Player deve restare dietro la palla
                    Assert.LessOrEqual(playerPos.x, bpos.x - minBehind + 1e-3f,
                        $"Player non è dietro alla ball (tick {i}). playerX={playerPos.x:F3} ballX={bpos.x:F3}");

                    // Distanza "ragionevole" tra player e ball: né completamente sovrapposti,
                    // né palla che scappa lontano mentre teoricamente la stiamo spingendo.
                    float distPlayer = (bpos - playerPos).magnitude;
                    if (i > 5)
                    {
                        // non deve collassare a quasi zero (player completamente dentro la ball)
                        Assert.Greater(distPlayer, playerR * 0.5f,
                            $"Troppa sovrapposizione near wall tick {i}: dist={distPlayer:F3}, playerR={playerR:F3}");

                        // non deve allontanarsi troppo: ball "volata via" dal player mentre continua a spingendo
                        Assert.Less(distPlayer, sumR + 0.35f,
                            $"Ball troppo lontana dal player near wall tick {i}: dist={distPlayer:F3}, sumR={sumR:F3}");
                    }
                }
            }

            Vector2 bfinal = GetField<Vector2>(ball, "pos");
            Assert.LessOrEqual(Mathf.Abs(wallX - bfinal.x), epsWallBackoff,
                $"Ball not near right wall at end: x={bfinal.x:F3} wallX={wallX:F3}");
            Assert.LessOrEqual(maxBackoff, epsWallBackoff,
                $"Ball has backed off too far from wall: maxBackoff={maxBackoff:F3}");
        }

        // ============= SCENARIO 5 =============
        // Kick da vicino, campo aperto
        [UnityTest]
        public System.Collections.IEnumerator Kick_Close_NoWall_LaunchesForward()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            // Player a sinistra, ball davanti
            Vector2 playerPos = Vector2.zero;
            Vector2 ballPos = new Vector2(sumR + 0.01f, 0f);
            playerObj.transform.position = playerPos;
            ballObj.transform.position = ballPos;
            SetField(ball, "pos", ballPos);
            SetField(ball, "vel", Vector2.zero);

            // Piccola velocità verso la ball
            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.right * 2f;

            var mTryKick = playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(mTryKick, "TryKickServer non trovato su HB_PlayerKick");

            mTryKick.Invoke(playerKick, null);
            yield return new WaitForFixedUpdate();

            Vector2 v = GetField<Vector2>(ball, "vel");
            float mass = GetField<float>(ball, "mass");
            float kickImp = GetField<float>(playerKick, "kickImpulse");
            float maxSpeed = GetField<float>(ball, "maxSpeed");
            float expected = Mathf.Min(maxSpeed, kickImp / Mathf.Max(mass, 0.0001f));

            Assert.Greater(v.magnitude, Mathf.Max(1.0f, expected * 0.5f), $"Kick troppo debole: |v|={v.magnitude:F2}, expected≈{expected:F2}");

            Vector2 n = (ballPos - playerPos).normalized;
            float cos = Vector2.Dot(v.normalized, n);
            Assert.Greater(cos, 0.85f, $"Direzione kick sbagliata: cos={cos:F3} v={v} n={n}");
        }

        // ============= SCENARIO 6 =============
        // Kick verso muro → rimbalzo indietro ridotto
        [UnityTest]
        public System.Collections.IEnumerator Kick_TowardRightWall_BouncesBackReduced()
        {
            float right = GetField<float>(ball, "right");
            float radius = GetField<float>(ball, "radius");
            float wallX = right - radius;

            float playerR = GetField<float>(playerKick, "playerRadius");
            float sumR = playerR + radius;

            // Ball a metà tra player e muro
            Vector2 ballStart = new Vector2(wallX - 1.0f, 0f);
            Vector2 playerStart = new Vector2(ballStart.x - (sumR + 0.02f), 0f);

            SetField(ball, "pos", ballStart);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = ballStart;
            playerObj.transform.position = playerStart;

            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.right * 3f;

            var mTryKick = playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(mTryKick);

            mTryKick.Invoke(playerKick, null);
            yield return new WaitForFixedUpdate();

            Vector2 v0 = GetField<Vector2>(ball, "vel");
            Assert.Greater(v0.x, 0f, $"Post-kick velocity non verso il muro: vx0={v0.x:F3}");

            float wallBounce = GetField<float>(ball, "wallBounce");
            float vxBefore = v0.x;
            bool hit = false;

            for (int i = 0; i < 200; i++)
            {
                yield return new WaitForFixedUpdate();
                Vector2 p = GetField<Vector2>(ball, "pos");
                Vector2 v = GetField<Vector2>(ball, "vel");

                // Quando raggiunge il muro, ci aspettiamo il rimbalzo
                if (p.x >= wallX - 1e-3f)
                {
                    hit = true;
                    Assert.Less(v.x, 0f, $"Velocity non invertita dopo contatto col muro: vx={v.x:F3}");
                    Assert.Less(Mathf.Abs(v.x), vxBefore + 1e-3f, $"|vx| after >= before (dovrebbe essere ridotto). before={vxBefore:F3} after={Mathf.Abs(v.x):F3}");
                    Assert.Less(Mathf.Abs(v.x), vxBefore * (wallBounce + 0.25f) + 0.02f);
                    break;
                }

                if (p.x < wallX - 0.05f && v.x > 0f)
                    vxBefore = Mathf.Max(vxBefore, v.x);
            }

            Assert.IsTrue(hit, "La ball non ha raggiunto il muro destro entro i frame attesi");
        }
    }
}
