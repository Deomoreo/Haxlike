#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
// ============================================================================
// HAXBALL PHYSICS: ADVANCED DRIBBLING / CONTACT TESTS (Category B)
// ----------------------------------------------------------------------------
// Scenarios:
//  - B2: No magnetism with parallel movement near the ball
//  - B4: Dribbling at diagonal push angles (direction preserved)
//  - B6: Close control vs non-control (grazing/clip contact)
//  - B7: Overlapping contact resolution (degenerate same-position)
// ============================================================================

using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayModeTests
{
    public class HB_HaxballAdvancedDribblingTests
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

            Assert.IsNotNull(tPlayerKick, "HB_PlayerKick not found");
            Assert.IsNotNull(tBall, "HB_Ball not found");

            playerObj = new GameObject("Player_AdvDribble");
            ballObj = new GameObject("Ball_AdvDribble");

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

            // Base params
            SetField(ball, "mass", 1f);
            SetField(ball, "radius", 0.24f);
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            var setBounds = ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
            setBounds?.Invoke(ball, new object[] { new Rect(-10, -5, 20, 10) });

            // Link player -> ball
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

        // --------------------------------------------------------------------
        // Scenario B2: No Magnetism - Player moves parallel to ball at safe distance
        // Expectation: Ball remains unaffected (no attraction), distance stays >= sumR
        // --------------------------------------------------------------------
        [UnityTest]
        public System.Collections.IEnumerator NoMagnetism_ParallelMovement_SafeDistance()
        {
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;

            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            // Player above the ball, moving parallel along +X at safe distance
            float yOffset = sumR + 0.15f;
            Vector2 playerPos = new Vector2(-2f, yOffset);
            playerObj.transform.position = playerPos;

            Vector2 vPlayer = new Vector2(2.5f, 0f);
            playerObj.GetComponent<Rigidbody2D>().velocity = vPlayer;

            Vector2 ballStart = GetField<Vector2>(ball, "pos");
            float minDist = float.MaxValue;

            for (int i = 0; i < 40; i++)
            {
                playerPos += vPlayer * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                float d = (bpos - playerPos).magnitude;
                if (d < minDist) minDist = d;
            }

            Vector2 ballEnd = GetField<Vector2>(ball, "pos");
            Vector2 ballVel = GetField<Vector2>(ball, "vel");
            float moved = (ballEnd - ballStart).magnitude;

            Assert.GreaterOrEqual(minDist, sumR + 0.05f - 1e-3f, $"Distance dipped too low: {minDist:F3} < sumR+0.05");
            Assert.LessOrEqual(moved, 0.03f, $"Ball moved too much due to parallel player: {moved:F3}");
            Assert.LessOrEqual(ballVel.magnitude, 0.06f, $"Ball gained speed due to parallel player: |v|={ballVel.magnitude:F3}");
        }

        // --------------------------------------------------------------------
        // Scenario B4: Dribbling - Diagonal push at ~45°
        // Expectation: Ball direction roughly aligned with push, no axis lock
        // --------------------------------------------------------------------
        [UnityTest]
        public System.Collections.IEnumerator Dribble_DiagonalPush_DirectionPreserved()
        {
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;

            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            Vector2 pushDir = new Vector2(1f, 1f).normalized; // 45°
            float speed = 2.2f;

            Vector2 playerPos = new Vector2(0f, 0f);
            playerObj.transform.position = playerPos;
            Vector2 ballPos = playerPos + pushDir * (sumR + 0.01f);
            SetField(ball, "pos", ballPos);
            ballObj.transform.position = ballPos;

            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);

            for (int i = 0; i < 30; i++)
            {
                Vector2 vPlayer = pushDir * speed;
                playerPos += vPlayer * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - playerPos).magnitude <= sumR + 0.2f)
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });

                yield return new WaitForFixedUpdate();

                Vector2 bvel = GetField<Vector2>(ball, "vel");
                if (i > 5 && bvel.sqrMagnitude > 1e-4f)
                {
                    float cos = Vector2.Dot(bvel.normalized, pushDir);
                    Assert.Greater(cos, 0.8f, $"Ball direction deviates too much at tick {i}: cos={cos:F3}");
                    // Not purely axis-aligned
                    Assert.Greater(Mathf.Abs(bvel.x), 0.05f);
                    Assert.Greater(Mathf.Abs(bvel.y), 0.05f);
                }
            }
        }

        // --------------------------------------------------------------------
        // Scenario B6: Close control vs non-control (grazing contact)
        // Ball arrives from side and barely clips the player.
        // Expectation: Small deflection; no auto-align to player's front.
        // --------------------------------------------------------------------
        [UnityTest]
        public System.Collections.IEnumerator GrazingContact_SmallDeflection_NoAutoAlign()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            Vector2 playerPos = Vector2.zero;
            playerObj.transform.position = playerPos;
            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.zero;

            Vector2 ballStart = new Vector2(2.0f, 0.2f); // slightly above center line
            Vector2 vBefore = new Vector2(-2.0f, 0f);     // moving left
            SetField(ball, "pos", ballStart);
            SetField(ball, "vel", vBefore);
            ballObj.transform.position = ballStart;

            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);

            bool contacted = false;
            Vector2 vAfter = vBefore;

            for (int i = 0; i < 60; i++)
            {
                // Manually invoke contact when within grazing proximity
                Vector2 bposNow = GetField<Vector2>(ball, "pos");
                float d = (bposNow - playerPos).magnitude;
                if (d <= sumR + 0.05f)
                {
                    mContact.Invoke(ball, new object[] { playerPos, Vector2.zero, playerR });
                    contacted = true;
                }

                yield return new WaitForFixedUpdate();

                if (contacted)
                {
                    vAfter = GetField<Vector2>(ball, "vel");
                    break;
                }
            }

            Assert.IsTrue(contacted, "Grazing contact never occurred");

            // Deflection angle should be moderate (< 45°)
            float cos = Vector2.Dot(vBefore.normalized, vAfter.normalized);
            float angle = Mathf.Acos(Mathf.Clamp(cos, -1f, 1f)) * Mathf.Rad2Deg;
            Assert.Less(angle, 45f, $"Deflection too large: {angle:F1}°");

            // Not auto-aligned to player->ball vector
            Vector2 nPB = (GetField<Vector2>(ball, "pos") - playerPos).normalized;
            float align = Vector2.Dot(vAfter.normalized, nPB);
            Assert.Less(align, 0.9f, $"Ball auto-aligned to player front: dot={align:F3}");
        }

        // --------------------------------------------------------------------
        // Scenario B7: Overlapping contact resolution (same position)
        // Expectation: Separation to >= sumR within a couple frames; no NaN
        // --------------------------------------------------------------------
        [UnityTest]
        public System.Collections.IEnumerator OverlapResolution_SamePosition_SeparatesCleanly()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            Vector2 playerPos = Vector2.zero;
            playerObj.transform.position = playerPos;
            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.zero;

            SetField(ball, "pos", playerPos); // exact overlap
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = playerPos;

            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
            mContact.Invoke(ball, new object[] { playerPos, Vector2.zero, playerR });

            // Allow a couple frames
            for (int i = 0; i < 5; i++)
                yield return new WaitForFixedUpdate();

            Vector2 bpos = GetField<Vector2>(ball, "pos");
            float dist = (bpos - playerPos).magnitude;
            Assert.GreaterOrEqual(dist, sumR - 0.01f, $"Insufficient separation after overlap: dist={dist:F3}, sumR={sumR:F3}");

            Vector2 v = GetField<Vector2>(ball, "vel");
            Assert.IsFalse(float.IsNaN(bpos.x) || float.IsNaN(bpos.y) || float.IsNaN(v.x) || float.IsNaN(v.y), "NaN detected after overlap");
        }
    }
}
#endif
