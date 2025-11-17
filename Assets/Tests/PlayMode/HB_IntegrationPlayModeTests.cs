
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayModeTests
{
    // PlayMode integration tests using reflection to avoid direct compile-time coupling.
    [Ignore("Using HB_HaxballCoreScenariosTests for now")]
    public partial class HB_IntegrationPlayModeTests
    {
        GameObject playerObj;
        GameObject ballObj;
        Component playerKick;
        Component ball;

        Type tPlayerKick;
        Type tBall;
        Type tNetworkIdentity;
        Type tNetworkServer;
        PropertyInfo pActive;

        Type Find(string name)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = a.GetType(name);
                if (t != null) return t;
                try { var by = a.GetTypes().FirstOrDefault(x => x.Name == name); if (by != null) return by; } catch { }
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

        [SetUp]
        public void Setup()
        {
            tPlayerKick = Find("HB_PlayerKick");
            tBall = Find("HB_Ball");
            tNetworkIdentity = Find("Mirror.NetworkIdentity");
            tNetworkServer = Find("Mirror.NetworkServer");
            Assert.IsNotNull(tPlayerKick);
            Assert.IsNotNull(tBall);
            Assert.IsNotNull(tNetworkIdentity);

            playerObj = new GameObject("Player_PM");
            ballObj = new GameObject("Ball_PM");

            playerObj.AddComponent(tNetworkIdentity);
            ballObj.AddComponent(tNetworkIdentity);

            if (tNetworkServer != null)
            {
                var fEarly = tNetworkServer.GetField("earlyUpdateDuration", BindingFlags.Public | BindingFlags.Static);
                var fLate = tNetworkServer.GetField("lateUpdateDuration", BindingFlags.Public | BindingFlags.Static);
                var fFull = tNetworkServer.GetField("fullUpdateDuration", BindingFlags.Public | BindingFlags.Static);
                var tTimeSample = Find("Mirror.TimeSample");
                if (tTimeSample != null && fEarly != null && fLate != null && fFull != null)
                {
                    object sample = Activator.CreateInstance(tTimeSample, new object[] { 60 });
                    fEarly.SetValue(null, sample);
                    fLate.SetValue(null, sample);
                    fFull.SetValue(null, sample);
                }

                pActive = tNetworkServer.GetProperty("active", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                pActive?.SetValue(null, true, null);
            }

            playerKick = playerObj.AddComponent(tPlayerKick);
            ball = ballObj.AddComponent(tBall);

            var rb = playerObj.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;

            SetField(ball, "mass", 1f);
            SetField(ball, "radius", 0.24f);
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            var setBounds = ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
            setBounds?.Invoke(ball, new object[] { new Rect(-10, -10, 20, 20) });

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

        // Restored existing tests
        [UnityTest]
        public IEnumerator PlayerApproach_NoEffectUntilOverlap_ThenContactResolves()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float ballR = GetField<float>(ball, "radius");
            float sumR = playerR + ballR;
            float contactBand = GetField<float>(playerKick, "contactBand");
            float approachMin = GetField<float>(playerKick, "approachMin");
            Vector2 ballStart = Vector2.zero;
            Vector2 playerStart = new Vector2(-(sumR + contactBand * 0.8f), 0f);
            ballObj.transform.position = ballStart;
            playerObj.transform.position = playerStart;
            SetField(ball, "pos", (Vector2)ballObj.transform.position);
            float speed = Mathf.Max(approachMin + 0.5f, 1.5f);
            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.right * speed;
            float margin = (ballStart - (Vector2)playerStart).magnitude - sumR;
            int framesToContact = Mathf.CeilToInt((margin / speed) / Time.fixedDeltaTime);
            Vector2 p0 = GetField<Vector2>(ball, "pos");
            Vector2 v0 = GetField<Vector2>(ball, "vel");
            for (int i = 0; i < Mathf.Max(1, framesToContact - 1); i++) yield return new WaitForFixedUpdate();
            Vector2 p1 = GetField<Vector2>(ball, "pos");
            Vector2 v1 = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(p0, p1);
            Assert.AreEqual(v0, v1);
            for (int i = 0; i < 3; i++) yield return new WaitForFixedUpdate();
            Vector2 p2 = GetField<Vector2>(ball, "pos");
            Vector2 v2 = GetField<Vector2>(ball, "vel");
            Assert.IsTrue(p2 != p0 || v2 != v0);
        }

        [UnityTest]
        public IEnumerator ArcPath_AroundBall_NoPull()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;
            float arcRad = sumR + 0.25f;
            SetField(ball, "pos", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            SetField(ball, "vel", Vector2.zero);
            Vector2 pBall0 = GetField<Vector2>(ball, "pos");
            Vector2 vBall0 = GetField<Vector2>(ball, "vel");
            var rb = playerObj.GetComponent<Rigidbody2D>();
            int steps = 40;
            for (int i = 0; i < steps; i++)
            {
                float ang = (i / (float)steps) * Mathf.PI * 0.9f;
                Vector2 pPos = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * arcRad;
                playerObj.transform.position = pPos;
                rb.velocity = Vector2.zero;
                yield return new WaitForFixedUpdate();
            }
            Vector2 pBall1 = GetField<Vector2>(ball, "pos");
            Vector2 vBall1 = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(pBall0, pBall1);
            Assert.AreEqual(vBall0, vBall1);
        }

        [UnityTest]
        public IEnumerator GrazingPass_CloseButNotPredicted_NoEffect()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            SetField(ball, "vel", Vector2.zero);
            Vector2 start = new Vector2(-2f, sumR + 0.25f);
            Vector2 end = new Vector2(2f, sumR + 0.25f);
            playerObj.transform.position = start;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = (end - start) / 0.5f;
            double tStart = Time.unscaledTime;
            Vector2 p0 = GetField<Vector2>(ball, "pos");
            Vector2 v0 = GetField<Vector2>(ball, "vel");
            while (Time.unscaledTime - tStart < 0.5f) yield return new WaitForFixedUpdate();
            rb.velocity = Vector2.zero;
            Vector2 p1 = GetField<Vector2>(ball, "pos");
            Vector2 v1 = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(p0, p1);
            Assert.AreEqual(v0, v1);
        }

        [UnityTest]
        public IEnumerator HighSpeed_TangentialSkim_NoEffect()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            SetField(ball, "vel", Vector2.zero);
            float contactBand = GetField<float>(playerKick, "contactBand");
            float y = sumR + contactBand + 0.12f;
            Vector2 start = new Vector2(-3f, y);
            Vector2 end = new Vector2(3f, y);
            playerObj.transform.position = start;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = (end - start).normalized * 15f;
            Vector2 p0 = GetField<Vector2>(ball, "pos");
            Vector2 v0 = GetField<Vector2>(ball, "vel");
            for (int i = 0; i < 30; i++) yield return new WaitForFixedUpdate();
            rb.velocity = Vector2.zero;
            Vector2 p1 = GetField<Vector2>(ball, "pos");
            Vector2 v1 = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(p0, p1);
            Assert.AreEqual(v0, v1);
        }

        [UnityTest]
        public IEnumerator ClosingSpeed_JustBelowThreshold_NoPrediction()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float approachMin = GetField<float>(playerKick, "approachMin");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            SetField(ball, "vel", Vector2.zero);
            Vector2 start = new Vector2(-1.2f, 0f);
            playerObj.transform.position = start;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            float speed = approachMin - 0.01f;
            rb.velocity = Vector2.right * speed;
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double t0 = (double)fLcts.GetValue(playerKick);
            yield return new WaitForFixedUpdate();
            double t1 = (double)fLcts.GetValue(playerKick);
            Assert.AreEqual(t0, t1);
        }

        [UnityTest]
        public IEnumerator ClosingSpeed_JustAboveThreshold_PredictsOnce()
        {
            SetField(playerKick, "restrictPredictionToNearBand", false);
            SetField(playerKick, "minRadialFraction", 0.2f);
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float approachMin = GetField<float>(playerKick, "approachMin");
            float contactBand = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            SetField(ball, "vel", Vector2.zero);
            Vector2 start = new Vector2(-(sumR + contactBand * 0.4f), 0f);
            playerObj.transform.position = start;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            float dt = Time.fixedDeltaTime;
            float need = Mathf.Max(0f, (Vector2.zero - start).magnitude - sumR) + 1e-3f;
            float speed = Mathf.Max(approachMin + 0.02f, need / Mathf.Max(dt, 1e-6f));
            rb.velocity = Vector2.right * speed;
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double t0 = (double)fLcts.GetValue(playerKick);
            yield return new WaitForFixedUpdate();
            double t1 = (double)fLcts.GetValue(playerKick);
            Assert.AreNotEqual(t0, t1, "Expected predictive stamp not triggered. Adjust gating parameters if this fails.");
            rb.velocity = Vector2.zero;
            yield return new WaitForFixedUpdate();
            double t2 = (double)fLcts.GetValue(playerKick);
            Assert.AreEqual(t1, t2);
        }

        [UnityTest]
        public IEnumerator TwoPlayers_Near_NoPullOnBall()
        {
            Type tPlayerKickLocal = tPlayerKick;
            GameObject player2 = new GameObject("Player2_PM");
            player2.AddComponent(tNetworkIdentity);
            var pk2 = player2.AddComponent(tPlayerKickLocal);
            var rb2 = player2.AddComponent<Rigidbody2D>();
            rb2.gravityScale = 0f;
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float contactBand = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            SetField(ball, "vel", Vector2.zero);
            playerObj.transform.position = Vector2.left * (sumR + contactBand + 0.2f);
            player2.transform.position = Vector2.right * (sumR + contactBand + 0.2f);
            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.up * 2f;
            rb2.velocity = Vector2.down * 2f;
            Vector2 p0 = GetField<Vector2>(ball, "pos");
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            Vector2 p1 = GetField<Vector2>(ball, "pos");
            Assert.AreEqual(p0, p1);
            UnityEngine.Object.DestroyImmediate(player2);
        }

        [UnityTest]
        public IEnumerator BallSlowDrift_PlayerNear_NoAmplification()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            SetField(ball, "vel", new Vector2(0.3f, 0f));
            Vector2 vInitial = GetField<Vector2>(ball, "vel");
            playerObj.transform.position = new Vector2(-1.2f, 0.4f);
            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = new Vector2(0.5f, -0.5f);
            for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
            Vector2 vFinal = GetField<Vector2>(ball, "vel");
            Assert.GreaterOrEqual(vFinal.x, vInitial.x - 0.05f);
            Assert.Less(Mathf.Abs(vFinal.y), 0.25f);
        }

        [UnityTest]
        public IEnumerator SpiralApproach_NoEarlyPull()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float contactBand = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            int steps = 60;
            float outer = sumR + contactBand + 0.30f;
            float inner = sumR + contactBand + 0.05f;
            Vector2 p0 = GetField<Vector2>(ball, "pos");
            Vector2 v0 = GetField<Vector2>(ball, "vel");
            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)(steps - 1);
                float rad = Mathf.Lerp(outer, inner, t);
                float ang = t * Mathf.PI * 3.0f;
                Vector2 desired = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rad;
                Vector2 prev = (Vector2)playerObj.transform.position;
                playerObj.transform.position = desired;
                rb.velocity = (desired - prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                yield return new WaitForFixedUpdate();
            }
            Vector2 p1 = GetField<Vector2>(ball, "pos");
            Vector2 v1 = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(p0, p1);
            Assert.AreEqual(v0, v1);
        }

        [UnityTest]
        public IEnumerator OscillatingDistance_SubThreshold_NoEffect()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float approachMin = GetField<float>(playerKick, "approachMin");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            Vector2 p0 = GetField<Vector2>(ball, "pos");
            for (int i = 0; i < 50; i++)
            {
                float phase = i * 0.3f;
                float dist = sumR + 0.15f + 0.03f * Mathf.Sin(phase);
                playerObj.transform.position = new Vector2(-dist, 0f);
                rb.velocity = Vector2.right * (approachMin - 0.02f) * Mathf.Max(0f, Mathf.Sin(phase));
                yield return new WaitForFixedUpdate();
            }
            Vector2 p1 = GetField<Vector2>(ball, "pos");
            Assert.AreEqual(p0, p1);
        }

        [UnityTest]
        public IEnumerator PlayerCirclesBallWhileBallDrifts_NoRadialAttraction()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float contactBand = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", new Vector2(0.2f, 0.05f));
            ballObj.transform.position = Vector2.zero;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            float circleRad = sumR + contactBand + 0.25f;
            Vector2 startBallPos = GetField<Vector2>(ball, "pos");
            for (int i = 0; i < 80; i++)
            {
                float ang = i * Mathf.PI * 2f / 80f;
                Vector2 pPos = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * circleRad;
                rb.velocity = (pPos - (Vector2)playerObj.transform.position) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                playerObj.transform.position = pPos;
                yield return new WaitForFixedUpdate();
            }
            Vector2 endBallPos = GetField<Vector2>(ball, "pos");
            float dtTotal = 80 * Time.fixedDeltaTime;
            Vector2 expected = startBallPos + new Vector2(0.2f, 0.05f) * dtTotal;
            Assert.LessOrEqual((endBallPos - expected).magnitude, 0.15f);
        }

        [UnityTest]
        public IEnumerator SequentialPlayers_OneAtATime_NoPull()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float contactBand = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            Vector2 initial = GetField<Vector2>(ball, "pos");
            float dist = sumR + contactBand + 0.25f;
            for (int k = 0; k < 3; k++)
            {
                GameObject pExtra = new GameObject("TempPlayer" + k);
                pExtra.AddComponent(tNetworkIdentity);
                pExtra.AddComponent(tPlayerKick);
                var rb = pExtra.AddComponent<Rigidbody2D>();
                rb.gravityScale = 0f;
                float ang = k * Mathf.PI * 2f / 3f;
                Vector2 pos = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
                pExtra.transform.position = pos;
                rb.velocity = Vector2.zero;
                for (int i = 0; i < 15; i++) yield return new WaitForFixedUpdate();
                UnityEngine.Object.DestroyImmediate(pExtra);
            }
            Vector2 after = GetField<Vector2>(ball, "pos");
            Assert.AreEqual(initial, after);
        }

        [UnityTest]
        public IEnumerator RandomWalkOutsideOverlap_BallStable()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float contactBand = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            Vector2 startBall = GetField<Vector2>(ball, "pos");
            System.Random rng = new System.Random(12345);
            for (int i = 0; i < 100; i++)
            {
                float ang = (float)(rng.NextDouble() * Math.PI * 2);
                float r = sumR + contactBand + 0.15f + (float)rng.NextDouble() * 0.6f;
                Vector2 target = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                Vector2 prev = (Vector2)playerObj.transform.position;
                playerObj.transform.position = target;
                rb.velocity = (target - prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                yield return new WaitForFixedUpdate();
            }
            Vector2 endBall = GetField<Vector2>(ball, "pos");
            Assert.LessOrEqual((endBall - startBall).magnitude, 0.02f);
        }

        [UnityTest]
        public IEnumerator HighTangentialLowNormal_NoEffectUntilThreshold()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float approachMin = GetField<float>(playerKick, "approachMin");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            float dist = sumR + 0.25f;
            int steps = 50;
            for (int i = 0; i < steps; i++)
            {
                float ang = i * Mathf.PI * 2f / steps;
                Vector2 pPos = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
                Vector2 prev = (Vector2)playerObj.transform.position;
                playerObj.transform.position = pPos;
                Vector2 tangVel = (pPos - prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                Vector2 n = pPos.normalized;
                Vector2 tangOnly = tangVel - n * Vector2.Dot(tangVel, n);
                rb.velocity = tangOnly;
                yield return new WaitForFixedUpdate();
            }
            Vector2 pBall = GetField<Vector2>(ball, "pos");
            Assert.AreEqual(Vector2.zero, pBall);
        }

        [UnityTest]
        public IEnumerator DecelerateBeforeOverlap_NoPrediction()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float approachMin = GetField<float>(playerKick, "approachMin");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            Vector2 start = new Vector2(-1.2f, 0f);
            playerObj.transform.position = start;
            float peakSpeed = approachMin + 0.25f;
            for (int i = 0; i < 30; i++)
            {
                float t = i / 29f;
                float speed = peakSpeed * (1f - t);
                rb.velocity = Vector2.right * speed;
                yield return new WaitForFixedUpdate();
            }
            float distNow = ((Vector2)playerObj.transform.position).magnitude;
            Assert.Greater(distNow, sumR + 0.01f);
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double stamp = (double)fLcts.GetValue(playerKick);
            Assert.AreEqual(0d, stamp);
        }

        [UnityTest]
        public IEnumerator BallApproachesPlayerRetreats_NoContact()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;
            SetField(ball, "pos", new Vector2(2f, 0f));
            SetField(ball, "vel", new Vector2(-1.0f, 0f));
            ballObj.transform.position = GetField<Vector2>(ball, "pos");
            var rb = playerObj.GetComponent<Rigidbody2D>();
            playerObj.transform.position = Vector2.zero;
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double before = (double)fLcts.GetValue(playerKick);
            for (int i = 0; i < 40; i++)
            {
                Vector2 bpos = GetField<Vector2>(ball, "pos");
                float dist = bpos.magnitude;
                if (dist < sumR + 0.2f)
                {
                    playerObj.transform.position = (Vector2)playerObj.transform.position - Vector2.right * 0.05f;
                }
                rb.velocity = Vector2.left * 0.2f;
                yield return new WaitForFixedUpdate();
            }
            double after = (double)fLcts.GetValue(playerKick);
            Assert.AreEqual(before, after);
        }

        [UnityTest]
        public IEnumerator CircleNearEdge_JustOutsideNearBand_NoStamp_NoPull()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float contactBand = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            float r = sumR + contactBand + 0.015f;
            int steps = 120;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double t0 = (double)fLcts.GetValue(playerKick);
            Vector2 pos0 = GetField<Vector2>(ball, "pos");
            Vector2 vel0 = GetField<Vector2>(ball, "vel");
            playerObj.transform.position = new Vector2(r, 0f);
            for (int i = 1; i <= steps; i++)
            {
                float angPrev = (i - 1) * Mathf.PI * 2f / steps;
                float ang = i * Mathf.PI * 2f / steps;
                Vector2 prev = new Vector2(Mathf.Cos(angPrev), Mathf.Sin(angPrev)) * r;
                Vector2 curr = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                playerObj.transform.position = curr;
                rb.velocity = (curr - prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                yield return new WaitForFixedUpdate();
            }
            double t1 = (double)fLcts.GetValue(playerKick);
            Vector2 pos1 = GetField<Vector2>(ball, "pos");
            Vector2 vel1 = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(t0, t1);
            Assert.AreEqual(pos0, pos1);
            Assert.AreEqual(vel0, vel1);
        }

        [UnityTest]
        public IEnumerator CircleWithinNearBand_TangentialOnly_NoStamp_NoPull()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float contactBand = GetField<float>(playerKick, "contactBand");
            float approachMin = GetField<float>(playerKick, "approachMin");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            float r = sumR + contactBand * 0.85f;
            int steps = 180;
            float periodSeconds = 3.0f;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double t0 = (double)fLcts.GetValue(playerKick);
            Vector2 pos0 = GetField<Vector2>(ball, "pos");
            Vector2 vel0 = GetField<Vector2>(ball, "vel");
            playerObj.transform.position = new Vector2(r, 0f);
            for (int i = 1; i <= steps; i++)
            {
                float angPrev = (i - 1) * Mathf.PI * 2f / steps;
                float ang = i * Mathf.PI * 2f / steps;
                Vector2 prev = new Vector2(Mathf.Cos(angPrev), Mathf.Sin(angPrev)) * r;
                Vector2 curr = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                playerObj.transform.position = curr;
                float dt = periodSeconds / steps;
                Vector2 vt = (curr - prev) / Mathf.Max(dt, 1e-4f);
                rb.velocity = vt;
                yield return new WaitForFixedUpdate();
            }
            double t1 = (double)fLcts.GetValue(playerKick);
            Vector2 pos1 = GetField<Vector2>(ball, "pos");
            Vector2 vel1 = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(t0, t1);
            Assert.AreEqual(pos0, pos1);
            Assert.AreEqual(vel0, vel1);
        }

        [UnityTest]
        public IEnumerator DualCircling_OppositeDirections_NoPull()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float contactBand = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            float r = sumR + contactBand + 0.02f;
            GameObject player2 = new GameObject("Player2_Circle");
            player2.AddComponent(tNetworkIdentity);
            player2.AddComponent(tPlayerKick);
            var rb2 = player2.AddComponent<Rigidbody2D>();
            rb2.gravityScale = 0f;
            var rb1 = playerObj.GetComponent<Rigidbody2D>();
            var fLcts1 = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            var fLcts2 = player2.GetComponent(tPlayerKick).GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double t10 = (double)fLcts1.GetValue(playerKick);
            double t20 = (double)fLcts2.GetValue(player2.GetComponent(tPlayerKick));
            Vector2 p0 = GetField<Vector2>(ball, "pos");
            Vector2 v0 = GetField<Vector2>(ball, "vel");
            int steps = 120;
            playerObj.transform.position = new Vector2(r, 0f);
            player2.transform.position = new Vector2(-r, 0f);
            for (int i = 1; i <= steps; i++)
            {
                float a1prev = (i - 1) * Mathf.PI * 2f / steps;
                float a1 = i * Mathf.PI * 2f / steps;
                float a2prev = -(i - 1) * Mathf.PI * 2f / steps;
                float a2 = -i * Mathf.PI * 2f / steps;
                Vector2 p1prev = new Vector2(Mathf.Cos(a1prev), Mathf.Sin(a1prev)) * r;
                Vector2 p1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r;
                Vector2 p2prev = new Vector2(Mathf.Cos(a2prev), Mathf.Sin(a2prev)) * r;
                Vector2 p2 = new Vector2(Mathf.Cos(a2), Mathf.Sin(a2)) * r;
                playerObj.transform.position = p1;
                player2.transform.position = p2;
                rb1.velocity = (p1 - p1prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                rb2.velocity = (p2 - p2prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                yield return new WaitForFixedUpdate();
            }
            double t11 = (double)fLcts1.GetValue(playerKick);
            double t21 = (double)fLcts2.GetValue(player2.GetComponent(tPlayerKick));
            Vector2 p1final = GetField<Vector2>(ball, "pos");
            Vector2 v1final = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(t10, t11);
            Assert.AreEqual(t20, t21);
            Assert.AreEqual(p0, p1final);
            Assert.AreEqual(v0, v1final);
            UnityEngine.Object.DestroyImmediate(player2);
        }

        [UnityTest]
        public IEnumerator CircleVaryingSpeed_Edge_NoPull()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float band = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            float r = sumR + band + 0.01f;
            int steps = 180;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double t0 = (double)fLcts.GetValue(playerKick);
            Vector2 p0 = GetField<Vector2>(ball, "pos");
            Vector2 v0 = GetField<Vector2>(ball, "vel");
            playerObj.transform.position = new Vector2(r, 0f);
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float angPrev = (i - 1) * Mathf.PI * 2f / steps;
                float ang = i * Mathf.PI * 2f / steps;
                Vector2 prev = new Vector2(Mathf.Cos(angPrev), Mathf.Sin(angPrev)) * r;
                Vector2 curr = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                float speedScale = 0.5f + 0.5f * Mathf.Sin(t * Mathf.PI * 2f);
                playerObj.transform.position = curr;
                rb.velocity = (curr - prev).normalized * (curr - prev).magnitude / Mathf.Max(Time.fixedDeltaTime, 1e-4f) * speedScale;
                yield return new WaitForFixedUpdate();
            }
            double t1 = (double)fLcts.GetValue(playerKick);
            Vector2 p1 = GetField<Vector2>(ball, "pos");
            Vector2 v1 = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(t0, t1);
            Assert.AreEqual(p0, p1);
            Assert.AreEqual(v0, v1);
        }

        [UnityTest]
        public IEnumerator Circle_WithJitter_OutsideBand_NoPull()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float band = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;

            float rBase = sumR + band + 0.03f;
            int steps = 300;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double t0 = (double)fLcts.GetValue(playerKick);
            Vector2 p0 = GetField<Vector2>(ball, "pos");
            Vector2 v0 = GetField<Vector2>(ball, "vel");

            System.Random rng = new System.Random(42);
            playerObj.transform.position = new Vector2(rBase, 0f);
            for (int i = 1; i <= steps; i++)
            {
                float angPrev = (i - 1) * Mathf.PI * 2f / steps;
                float ang = i * Mathf.PI * 2f / steps;
                float jitter = ((float)rng.NextDouble() - 0.5f) * 0.02f;
                float r = rBase + jitter;
                Vector2 prev = new Vector2(Mathf.Cos(angPrev), Mathf.Sin(angPrev)) * rBase;
                Vector2 curr = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                Vector2 vel = (curr - prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                playerObj.transform.position = curr;
                rb.velocity = vel;
                yield return new WaitForFixedUpdate();
            }

            double t1 = (double)fLcts.GetValue(playerKick);
            Vector2 p1 = GetField<Vector2>(ball, "pos");
            Vector2 v1 = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(t0, t1);
            Assert.AreEqual(p0, p1);
            Assert.AreEqual(v0, v1);
        }

        [UnityTest]
        public IEnumerator Tangential_WithSmallRadialJitter_SubThreshold_NoStamp()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float band = GetField<float>(playerKick, "contactBand");
            float appMin = GetField<float>(playerKick, "approachMin");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double last = (double)fLcts.GetValue(playerKick);
            float r = sumR + band * 0.9f;
            playerObj.transform.position = new Vector2(r, 0f);
            int steps = 200;
            for (int i = 1; i <= steps; i++)
            {
                float angPrev = (i - 1) * Mathf.PI * 2f / steps;
                float ang = i * Mathf.PI * 2f / steps;
                Vector2 prev = new Vector2(Mathf.Cos(angPrev), Mathf.Sin(angPrev)) * r;
                Vector2 curr = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
                Vector2 tangVel = (curr - prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                Vector2 n = curr.normalized;
                Vector2 vel = tangVel + n * (appMin * 0.05f);
                rb.velocity = vel;
                playerObj.transform.position = curr;
                yield return new WaitForFixedUpdate();
            }
            double now = (double)fLcts.GetValue(playerKick);
            Assert.AreEqual(last, now);
        }

        [UnityTest]
        public IEnumerator RadiusSweep_AroundBand_Tangential_NoStamp()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float band = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double t0 = (double)fLcts.GetValue(playerKick);
            Vector2 p0 = GetField<Vector2>(ball, "pos");
            Vector2 v0 = GetField<Vector2>(ball, "vel");
            float[] radii = new float[] { sumR + band * 0.95f, sumR + band + 0.005f, sumR + band + 0.03f };
            foreach (float r in radii)
            {
                playerObj.transform.position = new Vector2(r, 0f);
                for (int i = 1; i <= 60; i++)
                {
                    float a0 = (i - 1) * Mathf.PI * 2f / 60f;
                    float a1 = i * Mathf.PI * 2f / 60f;
                    Vector2 prev = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r;
                    Vector2 curr = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r;
                    playerObj.transform.position = curr;
                    rb.velocity = (curr - prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                    yield return new WaitForFixedUpdate();
                }
            }
            double t1 = (double)fLcts.GetValue(playerKick);
            Vector2 p1 = GetField<Vector2>(ball, "pos");
            Vector2 v1 = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(t0, t1);
            Assert.AreEqual(p0, p1);
            Assert.AreEqual(v0, v1);
        }

        [UnityTest]
        public IEnumerator FixedDeltaTimeVariation_Circle_NoPull()
        {
            float original = Time.fixedDeltaTime;
            Time.fixedDeltaTime = 1f / 30f;
            try
            {
                float playerR = GetField<float>(playerKick, "playerRadius");
                float radius = GetField<float>(ball, "radius");
                float band = GetField<float>(playerKick, "contactBand");
                float sumR = playerR + radius;
                SetField(ball, "pos", Vector2.zero);
                SetField(ball, "vel", Vector2.zero);
                ballObj.transform.position = Vector2.zero;
                float r = sumR + band + 0.02f;
                var rb = playerObj.GetComponent<Rigidbody2D>();
                var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
                double t0 = (double)fLcts.GetValue(playerKick);
                Vector2 p0 = GetField<Vector2>(ball, "pos");
                Vector2 v0 = GetField<Vector2>(ball, "vel");
                playerObj.transform.position = new Vector2(r, 0f);
                for (int i = 1; i <= 90; i++)
                {
                    float a0 = (i - 1) * Mathf.PI * 2f / 90f;
                    float a1 = i * Mathf.PI * 2f / 90f;
                    Vector2 prev = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * r;
                    Vector2 curr = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * r;
                    playerObj.transform.position = curr;
                    rb.velocity = (curr - prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                    yield return new WaitForFixedUpdate();
                }
                double t1 = (double)fLcts.GetValue(playerKick);
                Vector2 p1 = GetField<Vector2>(ball, "pos");
                Vector2 v1 = GetField<Vector2>(ball, "vel");
                Assert.AreEqual(t0, t1);
                Assert.AreEqual(p0, p1);
                Assert.AreEqual(v0, v1);
            }
            finally
            {
                Time.fixedDeltaTime = original;
            }
        }

        [UnityTest]
        public IEnumerator Monitor_NoUnexpectedStamp_WhenNotPredicted()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float band = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);

            float r = sumR + band + 0.02f;
            playerObj.transform.position = new Vector2(r, 0f);
            double lastStamp = (double)fLcts.GetValue(playerKick);
            for (int i = 1; i <= 180; i++)
            {
                float a0 = (i - 1) * Mathf.PI * 2f / 180f;
                float a1 = i * Mathf.PI * 2f / 180f;
                Vector2 radial0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0));
                Vector2 radial1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1));
                float blip = (i % 30 == 0) ? -0.01f : 0f;
                Vector2 prev = radial0 * r;
                Vector2 curr = radial1 * (r + blip);
                playerObj.transform.position = curr;
                Vector2 ppos = curr;
                Vector2 pvel = (curr - prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                rb.velocity = pvel;
                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 bvel = GetField<Vector2>(ball, "vel");
                Vector2 toBall = bpos - ppos;
                float dist = toBall.magnitude;
                Vector2 n = dist > 1e-6f ? toBall / dist : Vector2.right;
                float pN = Vector2.Dot(pvel, n);
                float bN = Vector2.Dot(bvel, n);
                float closing = pN - bN;
                float dt = Time.fixedDeltaTime;
                float futureDist = (bpos + bvel * dt - (ppos + pvel * dt)).magnitude;
                bool predicted = closing > GetField<float>(playerKick, "approachMin") && futureDist <= sumR + 1e-3f;
                yield return new WaitForFixedUpdate();
                double stamp = (double)fLcts.GetValue(playerKick);
                if (stamp != lastStamp)
                {
                    Assert.IsTrue(dist < sumR + 1e-3f || predicted, $"Unexpected stamp at frame {i}: dist={dist:F3} closing={closing:F3} futureDist={futureDist:F3}");
                    lastStamp = stamp;
                }
            }
        }

        [UnityTest]
        public IEnumerator DirectionChange_AfterCircling_OutsideNearBand_NoPull()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float band = GetField<float>(playerKick, "contactBand");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            var fLcts = playerKick.GetType().GetField("lastContactTimeServer", BindingFlags.NonPublic | BindingFlags.Instance);
            double t0 = (double)fLcts.GetValue(playerKick);
            Vector2 p0 = GetField<Vector2>(ball, "pos");
            Vector2 v0 = GetField<Vector2>(ball, "vel");

            float r = sumR + band + 0.02f;
            playerObj.transform.position = new Vector2(r, 0f);
            for (int i = 1; i <= 90; i++)
            {
                float aPrev = (i - 1) * Mathf.PI * 2f / 90f;
                float a = i * Mathf.PI * 2f / 90f;
                Vector2 prev = new Vector2(Mathf.Cos(aPrev), Mathf.Sin(aPrev)) * r;
                Vector2 curr = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                rb.velocity = (curr - prev) / Mathf.Max(Time.fixedDeltaTime, 1e-4f);
                playerObj.transform.position = curr;
                yield return new WaitForFixedUpdate();
            }
            Vector2 from = (Vector2)playerObj.transform.position;
            Vector2 awayDir = (from.magnitude > 1e-6f) ? from.normalized : Vector2.right;
            rb.velocity = awayDir * 3f;
            for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            double t1 = (double)fLcts.GetValue(playerKick);
            Vector2 p1 = GetField<Vector2>(ball, "pos");
            Vector2 v1 = GetField<Vector2>(ball, "vel");
            Assert.AreEqual(t0, t1);
            Assert.LessOrEqual((p1 - p0).magnitude, 0.02f);
            Assert.GreaterOrEqual(Vector2.Dot(v1, awayDir), -0.05f);
        }

        // Scenario Haxball #1 – NO calamita da fermo
        [UnityTest]
        public IEnumerator IdlePlayerNearBall_NoMagnetism()
        {
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;

            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;
            float smallGap = 0.025f;

            Vector2 playerStart = new Vector2(-(sumR + smallGap), 0f);
            playerObj.transform.position = playerStart;
            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = Vector2.zero;

            for (int i = 0; i < 20; i++)
            {
                yield return new WaitForFixedUpdate();
                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 ppos = playerObj.transform.position;
                float dist = (ppos - bpos).magnitude;
                Assert.GreaterOrEqual(dist, sumR - 1e-3f, $"Distance dipped below sumR at step {i}: dist={dist:F4} sumR={sumR:F4}");
            }

            Vector2 finalBallPos = GetField<Vector2>(ball, "pos");
            Vector2 finalBallVel = GetField<Vector2>(ball, "vel");
            Vector2 finalPlayerPos = playerObj.transform.position;
            Vector2 dirBallToPlayer = (finalPlayerPos - finalBallPos);
            float dirMag = dirBallToPlayer.magnitude;
            Vector2 n = dirMag > 1e-6f ? dirBallToPlayer / dirMag : Vector2.right;
            float normalSpeedTowardPlayer = Vector2.Dot(finalBallVel, n);
            Assert.LessOrEqual(normalSpeedTowardPlayer, 0.01f, $"Ball acquired velocity toward player: vn={normalSpeedTowardPlayer:F4}");
        }

        // Scenario Haxball #2 – Dribbling in spinta costante
        [UnityTest]
        public IEnumerator Dribble_ConstantPush_PlayerBehind_BallAhead()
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
            Assert.IsNotNull(mContact, "ContactFromPlayer not found on HB_Ball");

            float epsGap = 0.06f;
            float epsPen = 0.03f;
            int ticks = 30;
            for (int i = 0; i < ticks; i++)
            {
                float dt = Time.fixedDeltaTime;
                playerPos += vPlayer * dt;
                playerObj.transform.position = playerPos;

                Vector2 bposBefore = GetField<Vector2>(ball, "pos");
                float distNow = (bposBefore - playerPos).magnitude;
                if (distNow <= sumR + 0.2f)
                {
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });
                }

                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 bvel = GetField<Vector2>(ball, "vel");
                float dist = (bpos - playerPos).magnitude;

                Assert.GreaterOrEqual(dist, sumR - epsPen, $"Penetration at tick {i}: dist={dist:F4} < sumR-epsPen");
                if (i >= 2)
                {
                    Assert.LessOrEqual(Mathf.Abs(dist - sumR), epsGap, $"Ball not at contact distance at tick {i}: dist={dist:F4}, sumR={sumR:F4}");
                    Assert.Greater(bvel.x, -0.02f, $"Ball moving backward along X at tick {i}: vx={bvel.x:F3}");
                }
            }

            Vector2 vFinal = GetField<Vector2>(ball, "vel");
            Assert.Greater(vFinal.x, 0.10f, $"Final ball velocity too small/non-forward: vx={vFinal.x:F3}");
        }

        // Scenario Haxball #3 – Rilascio dopo dribbling
        [UnityTest]
        public IEnumerator Dribble_Then_Release_BallDetachesAndSlowsDown()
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

            float epsGap = 0.06f;
            float epsPen = 0.03f;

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
                {
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });
                }

                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                float dist = (bpos - playerPos).magnitude;

                Assert.GreaterOrEqual(dist, sumR - epsPen, $"Penetration during phase1 at tick {i}: dist={dist:F4}");
                if (i >= 2)
                    Assert.LessOrEqual(Mathf.Abs(dist - sumR), epsGap, $"Not at contact distance during phase1 (tick {i}). dist={dist:F4} sumR={sumR:F4}");

                distEndPhase1 = dist;
            }

            Vector2 vEnd1 = GetField<Vector2>(ball, "vel");
            float speedEnd1 = vEnd1.magnitude;

            vPlayer = Vector2.zero;
            rb.velocity = Vector2.zero;

            int n2 = 30;
            float distEndPhase2 = 0f;
            for (int i = 0; i < n2; i++)
            {
                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 bvel = GetField<Vector2>(ball, "vel");
                float dist = (bpos - playerPos).magnitude;
                distEndPhase2 = dist;
            }

            Assert.Greater(distEndPhase2, distEndPhase1 + 0.02f, $"Ball did not detach enough after release: d2={distEndPhase2:F3} d1={distEndPhase1:F3}");
            float speedEnd2 = GetField<Vector2>(ball, "vel").magnitude;
            Assert.Less(speedEnd2, speedEnd1 + 1e-3f, $"Ball speed did not decrease after release: v2={speedEnd2:F3} v1={speedEnd1:F3}");
        }

        // Scenario Haxball #4 – Spinta contro il muro senza rimbalzo
        [UnityTest]
        public IEnumerator PushAgainstRightWall_NoBounce_StaysPinned()
        {
            // Arrange: setup ball and player aligned on X toward the right wall
            float right = GetField<float>(ball, "right");
            float radius = GetField<float>(ball, "radius");
            float playerR = GetField<float>(playerKick, "playerRadius");
            float sumR = playerR + radius;

            // place ball near the right wall, slightly inside
            Vector2 ballStart = new Vector2(right - radius - 0.10f, 0f);
            SetField(ball, "pos", ballStart);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = ballStart;

            // player behind the ball, to the left
            Vector2 playerPos = new Vector2(ballStart.x - (sumR + 0.02f), 0f);
            playerObj.transform.position = playerPos;
            Vector2 vPlayer = new Vector2(2.0f, 0f);
            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.zero; // manual movement

            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(mContact, "ContactFromPlayer not found on HB_Ball");

            float wallX = right - radius;
            float epsWallBackoff = 0.08f; // stricter backoff tolerance
            float epsDist = 0.12f;        // tolerance for maintaining contact distance with player
            float minBehind = 0.12f;      // ensure player remains clearly behind ball near wall
            float epsOrder = 1e-3f;       // numeric tolerance

            int ticks = 60;
            float maxBackoff = 0f; // how far the ball ever moves away from wall while pushing
            for (int i = 0; i < ticks; i++)
            {
                float dt = Time.fixedDeltaTime;
                // move player forward constantly to keep pushing
                playerPos += vPlayer * dt;
                playerObj.transform.position = playerPos;

                // invoke contact when within reasonable distance (game-like gating)
                Vector2 bposBefore = GetField<Vector2>(ball, "pos");
                float distNow = (bposBefore - playerPos).magnitude;
                if (distNow <= sumR + 0.3f)
                {
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });
                }

                // advance physics
                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 bvel = GetField<Vector2>(ball, "vel");

                // Track backoff from wall (0 when exactly touching wall)
                float backoff = Mathf.Max(0f, wallX - bpos.x);
                maxBackoff = Mathf.Max(maxBackoff, backoff);

                // When near the wall, ball should not bounce away significantly: no strong negative X velocity
                if (bpos.x > wallX - 0.02f)
                {
                    Assert.Greater(bvel.x, -0.08f, $"Ball bounced left with vx={bvel.x:F3} at tick {i}");

                    // Ball should remain between player and wall: player must be to the left of the ball by some margin
                    Assert.LessOrEqual(playerPos.x, bpos.x - minBehind + epsOrder, $"Player not sufficiently behind ball at tick {i}: playerX={playerPos.x:F3} ballX={bpos.x:F3}");

                    // When pinned at wall, the distance to player should remain around sumR
                    float distPlayer = (bpos - playerPos).magnitude;
                    if (i > 5)
                    {
                        Assert.LessOrEqual(Mathf.Abs(distPlayer - sumR), epsDist, $"Ball not pinned to player near wall at tick {i}: dist={distPlayer:F3} sumR={sumR:F3}");
                    }
                }
            }

            // Assert final: ball is at the wall and hasn't backed off more than tolerance
            Vector2 bfinal = GetField<Vector2>(ball, "pos");
            Assert.LessOrEqual(Mathf.Abs((right - radius) - bfinal.x), epsWallBackoff, $"Ball not near right wall at end: x={bfinal.x:F3} wallX={wallX:F3}");
            Assert.LessOrEqual(maxBackoff, epsWallBackoff, $"Ball backed off too far from wall while pushing: maxBackoff={maxBackoff:F3}");
        }

        // Scenario Haxball #5 – Kick da vicino (senza muro)
        [UnityTest]
        public IEnumerator Kick_Close_NoWall_LaunchesForward()
        {
            // Arrange: player at origin, ball just ahead at touching distance + small epsilon
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            Vector2 playerPos = Vector2.zero;
            Vector2 ballPos = new Vector2(sumR + 0.01f, 0f);
            playerObj.transform.position = playerPos;
            ballObj.transform.position = ballPos;
            SetField(ball, "pos", ballPos);

            // small approach velocity toward ball
            float approachMin = GetField<float>(playerKick, "approachMin");
            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.right * (approachMin + 0.2f);

            // Act: invoke TryKickServer (via reflection)
            var mTryKick = playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(mTryKick, "TryKickServer not found on HB_PlayerKick");
            mTryKick.Invoke(playerKick, null);

            // Assert: ball has significant forward speed, aligned with player?ball
            Vector2 v = GetField<Vector2>(ball, "vel");
            float kickImpulse = GetField<float>(playerKick, "kickImpulse");
            float mass = GetField<float>(ball, "mass");
            float maxSpeed = GetField<float>(ball, "maxSpeed");
            float expected = Mathf.Min(maxSpeed, kickImpulse / Mathf.Max(0.0001f, mass));
            Assert.Greater(v.magnitude, Mathf.Max(1.0f, expected * 0.5f), $"Kick too weak: |v|={v.magnitude:F2}, expected?{expected:F2}");

            Vector2 n = (ballPos - playerPos).normalized;
            float cos = Vector2.Dot(v.normalized, n);
            Assert.Greater(cos, 0.85f, $"Kick direction off: cos={cos:F3} v={v} n={n}");
            yield break;
        }

        // Scenario Haxball #5 – Kick verso il muro (con rimbalzo)
        [UnityTest]
        public IEnumerator Kick_TowardRightWall_BouncesBackReduced()
        {
            // Arrange
            float right = GetField<float>(ball, "right");
            float radius = GetField<float>(ball, "radius");
            float wallX = right - radius;
            float playerR = GetField<float>(playerKick, "playerRadius");
            float sumR = playerR + radius;

            // place ball some distance from the right wall; player behind
            Vector2 ballStart = new Vector2(wallX - 1.2f, 0f);
            Vector2 playerPos = new Vector2(ballStart.x - (sumR + 0.01f), 0f);
            SetField(ball, "pos", ballStart);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = ballStart;
            playerObj.transform.position = playerPos;

            // give small approach velocity
            float approachMin = GetField<float>(playerKick, "approachMin");
            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.right * (approachMin + 0.2f);

            // Kick
            var mTryKick = playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(mTryKick);
            mTryKick.Invoke(playerKick, null);

            // Immediately after kick, velocity should be toward +X
            Vector2 v0 = GetField<Vector2>(ball, "vel");
            Assert.Greater(v0.x, 0f, $"Post-kick velocity is not toward wall: vx0={v0.x:F3}");

            float lastPosVX = v0.x;
            float wallBounce = GetField<float>(ball, "wallBounce");
            bool hit = false;
            float vxBefore = v0.x;
            // Simulate until we touch the wall and bounce
            for (int i = 0; i < 200; i++)
            {
                yield return new WaitForFixedUpdate();
                Vector2 p = GetField<Vector2>(ball, "pos");
                Vector2 v = GetField<Vector2>(ball, "vel");
                // Track last positive vx before reaching near the wall
                if (p.x < wallX - 0.03f && v.x > 0f)
                    vxBefore = Mathf.Max(vxBefore, v.x);
                if (p.x >= wallX - 1e-3f)
                {
                    // assume wall contact has occurred
                    hit = true;
                    // After bounce, vx must be negative and reduced in magnitude
                    Assert.Less(v.x, 0f, $"Velocity did not invert after wall contact: vx={v.x:F3}");
                    Assert.Less(Mathf.Abs(v.x), vxBefore + 1e-3f, $"|vx| after >= before (expected reduced). before={vxBefore:F3} after={Mathf.Abs(v.x):F3}");
                    // also check reduction roughly in line with wall bounce (allow slack)
                    Assert.Less(Mathf.Abs(v.x), vxBefore * (wallBounce + 0.25f) + 0.01f);
                    break;
                }
                lastPosVX = v.x;
            }
            Assert.IsTrue(hit, "Ball did not reach the right wall within the expected frames");
        }
    }
}
