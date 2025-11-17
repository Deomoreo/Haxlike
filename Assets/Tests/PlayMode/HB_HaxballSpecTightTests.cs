// ============================================================================
// HAXBALL PHYSICS: TIGHT SPEC TESTS (Exactness-focused)
// ----------------------------------------------------------------------------
// These tests are deliberately strict to expose gaps vs real Haxball behaviour.
// If they fail, fix implementation, not the tests (unless a tolerance is
// demonstrably too strict compared to Haxball reference captures).
// ============================================================================

using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayModeTests
{
    public class HB_HaxballSpecTightTests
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

        // --- Reflection helpers (same style as other test files) ---
        Type Find(string name)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = a.GetType(name);
                if (t != null) return t;
                try { var by = a.GetTypes().FirstOrDefault(x => x.Name == name); if (by != null) return by; }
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
        }

        T GetField<T>(object obj, string name)
        {
            var f = obj.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null) return (T)f.GetValue(obj);
            var p = obj.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null) return (T)p.GetValue(obj, null);
            return default(T);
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

            playerObj = new GameObject("Player_SpecTight");
            ballObj = new GameObject("Ball_SpecTight");

            playerObj.AddComponent(tNetworkIdentity);
            ballObj.AddComponent(tNetworkIdentity);

            if (tNetworkServer != null)
            {
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                var tTimeSample = Find("Mirror.TimeSample");
                if (tTimeSample != null)
                {
                    object sample = null;
                    var ctor = tTimeSample.GetConstructor(new[] { typeof(int) });
                    if (ctor != null) sample = ctor.Invoke(new object[] { 60 });
                    else sample = Activator.CreateInstance(tTimeSample);

                    tNetworkServer.GetField("earlyUpdateDuration", flags)?.SetValue(null, sample);
                    tNetworkServer.GetField("lateUpdateDuration", flags)?.SetValue(null, sample);
                    tNetworkServer.GetField("fullUpdateDuration", flags)?.SetValue(null, sample);
                }

                pActive = tNetworkServer.GetProperty("active", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                pActive?.SetValue(null, true, null);
            }

            playerKick = playerObj.AddComponent(tPlayerKick);
            ball = ballObj.AddComponent(tBall);

            var rb = playerObj.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;

            // Base
            SetField(ball, "mass", 1f);
            SetField(ball, "radius", 0.24f);
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            var setBounds = ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
            setBounds?.Invoke(ball, new object[] { new Rect(-10, -5, 20, 10) });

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

        // ----------------------------------------------------------------------------
        // SPEC E-K1: Kick direction & magnitude should be exact (within tight tol)
        // ----------------------------------------------------------------------------
        [UnityTest]
        public System.Collections.IEnumerator Spec_Kick_DirectionAndMagnitude_Exact()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;
            float mass = GetField<float>(ball, "mass");
            float maxSpeed = GetField<float>(ball, "maxSpeed");
            float kickImp = GetField<float>(playerKick, "kickImpulse");

            Vector2 playerPos = Vector2.zero;
            Vector2 ballPos = new Vector2(sumR + 0.01f, sumR + 0.01f); // 45° offset

            playerObj.transform.position = playerPos;
            ballObj.transform.position = ballPos;
            SetField(ball, "pos", ballPos);
            SetField(ball, "vel", Vector2.zero);

            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = new Vector2(3f, 0f); // irrelevant for kick dir

            var mTryKick = playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(mTryKick, "TryKickServer not found on HB_PlayerKick");

            mTryKick.Invoke(playerKick, null);
            yield return new WaitForFixedUpdate();

            Vector2 v = GetField<Vector2>(ball, "vel");
            Vector2 expectedDir = (ballPos - playerPos).normalized;
            float expectedSpeed = Mathf.Min(maxSpeed, kickImp / Mathf.Max(1e-4f, mass));

            Assert.Greater(Vector2.Dot(v.normalized, expectedDir), 0.98f, $"Kick dir off: v={v} expectedDir={expectedDir}");
            Assert.Less(Mathf.Abs(v.magnitude - expectedSpeed), Mathf.Max(0.05f, expectedSpeed * 0.05f),
                $"Kick speed off: |v|={v.magnitude:F3} expected?{expectedSpeed:F3}");
        }

        // ----------------------------------------------------------------------------
        // SPEC B-D1: Dribble behind – stick distance tightly around sumR (±0.01)
        // ----------------------------------------------------------------------------
        [UnityTest]
        public System.Collections.IEnumerator Spec_Dribble_PlayerBehind_StickDistance_Tight()
        {
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;

            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            Vector2 playerPos = Vector2.zero;
            playerObj.transform.position = playerPos;
            Vector2 ballPos = new Vector2(sumR + 0.01f, 0f);
            SetField(ball, "pos", ballPos);
            ballObj.transform.position = ballPos;

            Vector2 vPlayer = new Vector2(2.2f, 0f);
            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);

            for (int i = 0; i < 30; i++)
            {
                playerPos += vPlayer * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - playerPos).magnitude <= sumR + 0.2f)
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });

                yield return new WaitForFixedUpdate();

                bpos = GetField<Vector2>(ball, "pos");
                float dist = (bpos - playerPos).magnitude;
                Assert.LessOrEqual(Mathf.Abs(dist - sumR), 0.01f, $"Distance not tight to contact: |dist-sumR|={Mathf.Abs(dist - sumR):F3}");
            }

            Vector2 bvel = GetField<Vector2>(ball, "vel");
            Assert.Greater(bvel.x, 0.2f, $"Ball not pushed forward enough: vx={bvel.x:F3}");
            Assert.Less(Mathf.Abs(bvel.y), 0.05f, $"Ball should remain on axis: vy={bvel.y:F3}");
        }

        // ----------------------------------------------------------------------------
        // SPEC B2 strict: No magnetism – virtually zero movement at safe distance
        // ----------------------------------------------------------------------------
        [UnityTest]
        public System.Collections.IEnumerator Spec_NoMagnetism_Parallel_Strict()
        {
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;

            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            float yOffset = sumR + 0.15f;
            Vector2 playerPos = new Vector2(-2f, yOffset);
            playerObj.transform.position = playerPos;
            playerObj.GetComponent<Rigidbody2D>().velocity = new Vector2(2.5f, 0f);

            Vector2 ballStart = GetField<Vector2>(ball, "pos");

            for (int i = 0; i < 40; i++)
            {
                playerPos += new Vector2(2.5f, 0f) * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;
                yield return new WaitForFixedUpdate();
            }

            Vector2 ballEnd = GetField<Vector2>(ball, "pos");
            Vector2 ballVel = GetField<Vector2>(ball, "vel");
            float moved = (ballEnd - ballStart).magnitude;

            Assert.LessOrEqual(moved, 0.005f, $"Ball moved too much: {moved:F4}");
            Assert.LessOrEqual(ballVel.magnitude, 0.01f, $"Ball gained velocity: |v|={ballVel.magnitude:F3}");
        }
    }
}
