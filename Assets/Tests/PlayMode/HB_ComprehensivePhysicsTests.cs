// ============================================================================
// COMPREHENSIVE HAXBALL PHYSICS SCENARIO TESTS
// ---------------------------------------------------------------------------
// This file implements the scenarios defined in SCENARIO_MATRIX.md
// covering all major gameplay situations for HB_Ball and HB_PlayerKick.
//
// Categories:
// - A: Ball Alone (friction, max speed, wall bounces)
// - B: Player + Ball (dribbling, magnetism checks, contact)
// - C: Player + Ball + Wall (pinning, sliding, corner cases)
// - D: Multi-Player (multiple players near ball)
// - E: Kicks (various kick scenarios)
// - F: Edge Cases (high speed, degenerate cases, stress tests)
//
// NOTE: This file will show compilation errors until you restart Visual Studio.
// This is normal - Unity needs to regenerate the .csproj files to include
// the test assembly references (NUnit, UnityTest).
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
    /// Comprehensive Haxball-like physics tests covering realistic gameplay scenarios.
    /// These tests encode the INTENDED behavior, not just passing conditions.
    /// DO NOT weaken these tests to make them pass - fix the implementation instead.
    /// </summary>
    public class HB_ComprehensivePhysicsTests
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

            playerObj = new GameObject("Player_Comp");
            ballObj = new GameObject("Ball_Comp");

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

        // ============================================================================
        // CATEGORY A: BALL ALONE (NO PLAYERS)
        // ============================================================================

        /// <summary>
        /// Scenario A1: Ball kicked once, left alone ? speed decreases smoothly.
        /// Expected: Monotonic speed decrease, no sudden changes.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator BallAlone_Friction_SpeedDecreases()
        {
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", new Vector2(3f, 0f));

            float prevSpeed = GetField<Vector2>(ball, "vel").magnitude;

            for (int i = 0; i < 40; i++)
            {
                yield return new WaitForFixedUpdate();
                float speed = GetField<Vector2>(ball, "vel").magnitude;
                Assert.LessOrEqual(speed, prevSpeed + 1e-4f, $"Speed increased at frame {i}");
                prevSpeed = speed;
            }

            float finalSpeed = GetField<Vector2>(ball, "vel").magnitude;
            Assert.Less(finalSpeed, 3f * 0.5f, "Ball didn't slow down enough");
        }

        /// <summary>
        /// Scenario A2: Multiple strong impulses ? maxSpeed enforced.
        /// Expected: Velocity magnitude never exceeds maxSpeed.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator BallAlone_MaxSpeed_Enforced()
        {
            float maxSpeed = GetField<float>(ball, "maxSpeed");
            SetField(ball, "pos", Vector2.zero);

            var mApplyKick = ball.GetType().GetMethod("ApplyKick", BindingFlags.Public | BindingFlags.Instance);
            float mass = GetField<float>(ball, "mass");

            // Apply 3 strong kicks in sequence
            for (int k = 0; k < 3; k++)
            {
                mApplyKick.Invoke(ball, new object[] { Vector2.right, maxSpeed * mass * 2f });
                yield return new WaitForFixedUpdate();

                float speed = GetField<Vector2>(ball, "vel").magnitude;
                Assert.LessOrEqual(speed, maxSpeed + 0.1f, $"Speed exceeded maxSpeed after kick {k}: {speed:F2}");
            }
        }

        /// <summary>
        /// Scenario A3: Ball hits wall perpendicularly ? bounces back reduced.
        /// Expected: Velocity inverted on normal, magnitude reduced.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator BallAlone_WallBounce_Perpendicular()
        {
            float right = GetField<float>(ball, "right");
            float radius = GetField<float>(ball, "radius");
            float wallBounce = GetField<float>(ball, "wallBounce");

            SetField(ball, "pos", new Vector2(right - radius - 1f, 0f));
            SetField(ball, "vel", new Vector2(4f, 0f));

            float vxBefore = 4f;
            bool bounced = false;

            for (int i = 0; i < 100; i++)
            {
                yield return new WaitForFixedUpdate();
                Vector2 p = GetField<Vector2>(ball, "pos");
                Vector2 v = GetField<Vector2>(ball, "vel");

                if (p.x >= right - radius - 0.01f && v.x < 0f)
                {
                    bounced = true;
                    Assert.Less(v.x, 0f, "Velocity not inverted");
                    Assert.Less(Mathf.Abs(v.x), vxBefore * (wallBounce + 0.3f), "Bounce not reduced");
                    break;
                }
            }

            Assert.IsTrue(bounced, "Ball never bounced");
        }

        /// <summary>
        /// Scenario A4: Ball hits wall diagonally ? normal inverted, tangent preserved.
        /// Expected: Only perpendicular component bounces.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator BallAlone_WallBounce_Diagonal()
        {
            float right = GetField<float>(ball, "right");
            float radius = GetField<float>(ball, "radius");

            // Start close enough to reach wall with realistic friction (dampingPerTick=0.98)
            // This test focuses on bounce behavior, not travel distance
            SetField(ball, "pos", new Vector2(right - radius - 0.35f, 0f));
            SetField(ball, "vel", new Vector2(3.5f, 2f));

            float vyBefore = 2f;
            bool bounced = false;

            for (int i = 0; i < 80; i++)
            {
                yield return new WaitForFixedUpdate();
                Vector2 p = GetField<Vector2>(ball, "pos");
                Vector2 v = GetField<Vector2>(ball, "vel");

                if (p.x >= right - radius - 0.01f && v.x < 0f)
                {
                    bounced = true;
                    Assert.Less(v.x, 0f, "X velocity not inverted");
                    Assert.Greater(v.y, 0f, "Y velocity sign changed (shouldn't)");
                    Assert.Less(Mathf.Abs(v.y - vyBefore), 1f, "Y velocity changed too much");
                    break;
                }
            }

            Assert.IsTrue(bounced, "Ball never bounced");
        }

        /// <summary>
        /// Scenario A5: Ball hits corner ? both components bounce, no explosion.
        /// Expected: Bounded velocity, ball escapes corner.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator BallAlone_CornerBounce_Stable()
        {
            float right = GetField<float>(ball, "right");
            float top = GetField<float>(ball, "top");
            float radius = GetField<float>(ball, "radius");
            float maxSpeed = GetField<float>(ball, "maxSpeed");

            SetField(ball, "pos", new Vector2(right - radius - 0.3f, top - radius - 0.3f));
            SetField(ball, "vel", new Vector2(2f, 2f));

            bool escaped = false;

            for (int i = 0; i < 60; i++)
            {
                yield return new WaitForFixedUpdate();
                Vector2 p = GetField<Vector2>(ball, "pos");
                Vector2 v = GetField<Vector2>(ball, "vel");

                Assert.LessOrEqual(v.magnitude, maxSpeed + 0.2f, $"Velocity exploded at frame {i}");

                if (p.x < right - radius - 0.2f || p.y < top - radius - 0.2f)
                {
                    escaped = true;
                    break;
                }
            }

            Assert.IsTrue(escaped, "Ball stuck in corner");
        }

        // ============================================================================
        // CATEGORY C: PLAYER + BALL + WALL (WALL INTERACTIONS)
        // ============================================================================

        /// <summary>
        /// Scenario C2: Ball pushed along bottom wall (parallel sliding).
        /// Expected: Ball moves parallel to wall, stays near wall.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator WallSliding_Bottom_ParallelMotion()
        {
            float bottom = GetField<float>(ball, "bottom");
            float radius = GetField<float>(ball, "radius");
            float playerR = GetField<float>(playerKick, "playerRadius");
            float sumR = playerR + radius;
            float wallY = bottom + radius;

            Vector2 ballStart = new Vector2(-2f, wallY + 0.03f);
            SetField(ball, "pos", ballStart);
            SetField(ball, "vel", Vector2.zero);

            Vector2 playerPos = new Vector2(ballStart.x - (sumR + 0.02f), ballStart.y);
            playerObj.transform.position = playerPos;

            Vector2 vPlayer = new Vector2(2.5f, 0.2f);
            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);

            for (int i = 0; i < 40; i++)
            {
                playerPos += vPlayer * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - playerPos).magnitude <= sumR + 0.3f)
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });

                yield return new WaitForFixedUpdate();
            }

            Vector2 bfinal = GetField<Vector2>(ball, "pos");
            Assert.Greater(bfinal.x - ballStart.x, 1f, $"Didn't slide enough: ?x={bfinal.x - ballStart.x:F3}");
            Assert.Less(Mathf.Abs(bfinal.y - wallY), 0.15f, $"Drifted from wall: y={bfinal.y:F3}");
        }

        // ============================================================================
        // CATEGORY D: MULTI-PLAYER SCENARIOS
        // ============================================================================

        /// <summary>
        /// Scenario D1: Two players near ball, neither touching ? ball doesn't move.
        /// Expected: No magnetism from either player.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator MultiPlayer_TwoNearBall_NoMagnetism()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            GameObject player2 = new GameObject("Player2_Multi");
            player2.AddComponent(tNetworkIdentity);
            var pk2 = player2.AddComponent(tPlayerKick);
            var rb2 = player2.AddComponent<Rigidbody2D>();
            rb2.gravityScale = 0f;
            SetField(pk2, "ball", ball);
            SetField(pk2, "playerRadius", playerR);

            playerObj.transform.position = new Vector2(-(sumR + 0.15f), 0f);
            player2.transform.position = new Vector2(sumR + 0.15f, 0f);

            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.zero;
            rb2.velocity = Vector2.zero;

            Vector2 ballStart = GetField<Vector2>(ball, "pos");

            for (int i = 0; i < 25; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            Vector2 ballEnd = GetField<Vector2>(ball, "pos");
            float moved = (ballEnd - ballStart).magnitude;

            Assert.LessOrEqual(moved, 0.02f, $"Ball moved {moved:F3}m with two idle players nearby");

            UnityEngine.Object.DestroyImmediate(player2);
        }

        /// <summary>
        /// Scenario D3: Sequential contacts - Player A dribbles, releases, Player B takes over.
        /// Expected: Smooth transition, no velocity teleport.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator MultiPlayer_SequentialDribbling_SmoothTransition()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            GameObject player2 = new GameObject("Player2_Seq");
            player2.AddComponent(tNetworkIdentity);
            var pk2 = player2.AddComponent(tPlayerKick);
            var rb2 = player2.AddComponent<Rigidbody2D>();
            rb2.gravityScale = 0f;
            SetField(pk2, "ball", ball);
            SetField(pk2, "playerRadius", playerR);

            // Player 1 dribbles for 20 frames
            Vector2 p1pos = new Vector2(-(sumR + 0.01f), 0f);
            playerObj.transform.position = p1pos;
            Vector2 vP1 = new Vector2(2f, 0f);

            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);

            for (int i = 0; i < 20; i++)
            {
                p1pos += vP1 * Time.fixedDeltaTime;
                playerObj.transform.position = p1pos;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - p1pos).magnitude <= sumR + 0.2f)
                    mContact.Invoke(ball, new object[] { p1pos, vP1, playerR });

                yield return new WaitForFixedUpdate();
            }

            Vector2 vAfterP1 = GetField<Vector2>(ball, "vel");

            // Player 1 stops, Player 2 takes over from ahead
            vP1 = Vector2.zero;
            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.zero;

            Vector2 ballAfterP1 = GetField<Vector2>(ball, "pos");
            Vector2 p2pos = ballAfterP1 + new Vector2(sumR + 0.01f, 0.2f);
            player2.transform.position = p2pos;
            Vector2 vP2 = new Vector2(-1.5f, 0f);

            for (int i = 0; i < 15; i++)
            {
                p2pos += vP2 * Time.fixedDeltaTime;
                player2.transform.position = p2pos;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - p2pos).magnitude <= sumR + 0.2f)
                    mContact.Invoke(ball, new object[] { p2pos, vP2, playerR });

                yield return new WaitForFixedUpdate();
            }

            Vector2 vAfterP2 = GetField<Vector2>(ball, "vel");

            // Assert: no crazy velocity jump (within 3x of previous)
            Assert.Less(vAfterP2.magnitude, vAfterP1.magnitude * 3f + 2f, "Velocity jumped unrealistically during handoff");

            UnityEngine.Object.DestroyImmediate(player2);
        }

        // ============================================================================
        // CATEGORY E: KICKS
        // ============================================================================

        /// <summary>
        /// Scenario E2: Kick at angle (ball offset from player center).
        /// Expected: Kick direction = player?ball vector, not player velocity.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator Kick_AtAngle_DirectionCorrect()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            Vector2 playerPos = Vector2.zero;
            Vector2 ballPos = new Vector2(sumR * 0.7f, sumR * 0.7f); // 45° offset

            playerObj.transform.position = playerPos;
            ballObj.transform.position = ballPos;
            SetField(ball, "pos", ballPos);
            SetField(ball, "vel", Vector2.zero);

            // Player moving in different direction than ball offset
            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.right * 3f;

            var mTryKick = playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(mTryKick);

            mTryKick.Invoke(playerKick, null);
            yield return new WaitForFixedUpdate();

            Vector2 v = GetField<Vector2>(ball, "vel");
            Vector2 expectedDir = (ballPos - playerPos).normalized;
            float cosAngle = Vector2.Dot(v.normalized, expectedDir);

            Assert.Greater(cosAngle, 0.85f, $"Kick not aligned with player?ball: cos={cosAngle:F3}");
        }

        /// <summary>
        /// Scenario E4: Rapid kick spam with rate limiting.
        /// Expected: Only one kick per cooldown period.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator Kick_RateLimiting_OnePerCooldown()
        {
            SetField(playerKick, "useRateLimit", true);
            SetField(playerKick, "kicksPerSecond", 5f);

            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            playerObj.transform.position = Vector2.zero;
            ballObj.transform.position = new Vector2(sumR + 0.01f, 0f);
            SetField(ball, "pos", new Vector2(sumR + 0.01f, 0f));
            SetField(ball, "vel", Vector2.zero);

            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.right * 2f;

            var mTryKick = playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic | BindingFlags.Instance);

            // First kick should work
            mTryKick.Invoke(playerKick, null);
            yield return new WaitForFixedUpdate();
            Vector2 v1 = GetField<Vector2>(ball, "vel");
            Assert.Greater(v1.magnitude, 0.5f, "First kick failed");

            // Reset ball
            SetField(ball, "vel", Vector2.zero);

            // Immediate second kick should be blocked
            mTryKick.Invoke(playerKick, null);
            yield return new WaitForFixedUpdate();
            Vector2 v2 = GetField<Vector2>(ball, "vel");
            Assert.Less(v2.magnitude, 0.1f, "Second kick not rate-limited");

            // Wait for cooldown (1/kicksPerSecond = 0.2s)
            float cooldown = 1f / 5f;
            int frames = Mathf.CeilToInt(cooldown / Time.fixedDeltaTime) + 2;
            for (int i = 0; i < frames; i++)
                yield return new WaitForFixedUpdate();

            // Third kick after cooldown should work
            mTryKick.Invoke(playerKick, null);
            yield return new WaitForFixedUpdate();
            Vector2 v3 = GetField<Vector2>(ball, "vel");
            Assert.Greater(v3.magnitude, 0.5f, "Third kick after cooldown failed");
        }

        /// <summary>
        /// Scenario E5: Kick out of range ? no effect.
        /// Expected: Ball doesn't move.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator Kick_OutOfRange_NoEffect()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;
            float kickReach = GetField<float>(playerKick, "kickReach");

            playerObj.transform.position = Vector2.zero;
            float farDist = sumR + kickReach + 0.2f;
            ballObj.transform.position = new Vector2(farDist, 0f);
            SetField(ball, "pos", new Vector2(farDist, 0f));
            SetField(ball, "vel", Vector2.zero);

            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.right * 2f;

            var mTryKick = playerKick.GetType().GetMethod("TryKickServer", BindingFlags.NonPublic | BindingFlags.Instance);

            mTryKick.Invoke(playerKick, null);
            yield return new WaitForFixedUpdate();

            Vector2 v = GetField<Vector2>(ball, "vel");
            Assert.LessOrEqual(v.magnitude, 0.05f, $"Ball moved despite being out of range: |v|={v.magnitude:F3}");
        }

        // ============================================================================
        // CATEGORY F: EDGE CASES & STRESS TESTS
        // ============================================================================

        /// <summary>
        /// Scenario F1: Ball moving at near-maxSpeed ? physics remains stable.
        /// Expected: Speed clamped, wall bounces work.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator EdgeCase_HighSpeedBall_Stable()
        {
            float maxSpeed = GetField<float>(ball, "maxSpeed");
            float right = GetField<float>(ball, "right");
            float radius = GetField<float>(ball, "radius");

            SetField(ball, "pos", new Vector2(-3f, 0f));
            SetField(ball, "vel", new Vector2(maxSpeed * 0.95f, 0f));

            for (int i = 0; i < 100; i++)
            {
                yield return new WaitForFixedUpdate();
                Vector2 v = GetField<Vector2>(ball, "vel");
                Vector2 p = GetField<Vector2>(ball, "pos");

                Assert.LessOrEqual(v.magnitude, maxSpeed + 0.1f, $"Speed exceeded max at frame {i}");
                Assert.LessOrEqual(p.x, right - radius + 0.01f, $"Ball escaped through wall at frame {i}");
                Assert.IsFalse(float.IsNaN(v.x) || float.IsNaN(v.y), "NaN detected");
            }
        }

        /// <summary>
        /// Scenario F2: Diagonal dribbling near wall.
        /// Expected: Ball slides along wall after contact, doesn't escape.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator EdgeCase_DiagonalDribblingNearWall_Stable()
        {
            float right = GetField<float>(ball, "right");
            float radius = GetField<float>(ball, "radius");
            float playerR = GetField<float>(playerKick, "playerRadius");
            float sumR = playerR + radius;

            float wallX = right - radius;
            Vector2 ballStart = new Vector2(wallX - 0.5f, -1f);
            SetField(ball, "pos", ballStart);
            SetField(ball, "vel", Vector2.zero);

            Vector2 playerPos = ballStart - new Vector2(sumR + 0.02f, sumR + 0.02f);
            playerObj.transform.position = playerPos;

            Vector2 vPlayer = new Vector2(1.5f, 1.5f).normalized * 2.5f;
            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);

            for (int i = 0; i < 40; i++)
            {
                playerPos += vPlayer * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - playerPos).magnitude <= sumR + 0.3f)
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });

                yield return new WaitForFixedUpdate();

                bpos = GetField<Vector2>(ball, "pos");
                Assert.LessOrEqual(bpos.x, wallX + 0.01f, $"Ball escaped through wall at frame {i}");
            }

            Vector2 bfinal = GetField<Vector2>(ball, "pos");
            Assert.Greater(bfinal.y - ballStart.y, 0.5f, "Ball didn't move upward along wall");
        }

        /// <summary>
        /// Scenario F3: Rapid zig-zag dribbling ? ball maintains forward progress.
        /// Expected: Ball follows player roughly, makes net forward movement.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator EdgeCase_ZigZagDribbling_ForwardProgress()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            Vector2 playerPos = new Vector2(-(sumR + 0.01f), 0f);
            playerObj.transform.position = playerPos;

            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
            Vector2 vPlayer = new Vector2(2f, 1f);

            for (int i = 0; i < 40; i++)
            {
                if (i % 8 == 0 && i > 0) vPlayer.y = -vPlayer.y; // Zig-zag

                playerPos += vPlayer * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - playerPos).magnitude <= sumR + 0.2f)
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });

                yield return new WaitForFixedUpdate();
            }

            Vector2 bfinal = GetField<Vector2>(ball, "pos");
            Assert.Greater(bfinal.x, 1f, $"Insufficient forward progress: x={bfinal.x:F3}");
        }

        /// <summary>
        /// Scenario F4: Zero velocity states ? no spontaneous movement.
        /// Expected: Ball and player at rest remain at rest.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator EdgeCase_ZeroVelocity_NoMovement()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            playerObj.transform.position = new Vector2(sumR + 0.1f, 0f);
            playerObj.GetComponent<Rigidbody2D>().velocity = Vector2.zero;

            Vector2 ballStart = GetField<Vector2>(ball, "pos");

            for (int i = 0; i < 25; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            Vector2 ballEnd = GetField<Vector2>(ball, "pos");
            Vector2 ballVel = GetField<Vector2>(ball, "vel");

            Assert.LessOrEqual((ballEnd - ballStart).magnitude, 0.02f, "Ball moved spontaneously");
            Assert.LessOrEqual(ballVel.magnitude, 0.05f, "Ball gained velocity spontaneously");
        }

        /// <summary>
        /// Scenario F5: Excessive impulse beyond maxSpeed ? clamped.
        /// Expected: Direction preserved, magnitude clamped to maxSpeed.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator EdgeCase_ExcessiveImpulse_Clamped()
        {
            float maxSpeed = GetField<float>(ball, "maxSpeed");
            float mass = GetField<float>(ball, "mass");

            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            var mApplyKick = ball.GetType().GetMethod("ApplyKick", BindingFlags.Public | BindingFlags.Instance);
            Vector2 dir = new Vector2(1f, 1f).normalized;

            mApplyKick.Invoke(ball, new object[] { dir, maxSpeed * mass * 5f });

            yield return new WaitForFixedUpdate();

            Vector2 v = GetField<Vector2>(ball, "vel");
            Assert.LessOrEqual(v.magnitude, maxSpeed + 0.1f, $"Speed not clamped: {v.magnitude:F2}");
            Assert.Greater(Vector2.Dot(v.normalized, dir), 0.95f, "Direction not preserved after clamping");
        }

        /// <summary>
        /// Scenario F7: Corner dribbling ? ball stays in bounds.
        /// Expected: Both wall constraints active, no escape through walls.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator EdgeCase_CornerDribbling_StaysInBounds()
        {
            float right = GetField<float>(ball, "right");
            float top = GetField<float>(ball, "top");
            float radius = GetField<float>(ball, "radius");
            float playerR = GetField<float>(playerKick, "playerRadius");
            float sumR = playerR + radius;

            float wallX = right - radius;
            float wallY = top - radius;

            SetField(ball, "pos", new Vector2(wallX - 0.15f, wallY - 0.15f));
            SetField(ball, "vel", Vector2.zero);

            Vector2 playerPos = new Vector2(wallX - 0.2f - sumR, wallY - 0.2f - sumR);
            playerObj.transform.position = playerPos;

            Vector2 vPlayer = new Vector2(1.2f, 1.2f);
            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);

            for (int i = 0; i < 30; i++)
            {
                playerPos += vPlayer * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - playerPos).magnitude <= sumR + 0.3f)
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });

                yield return new WaitForFixedUpdate();

                bpos = GetField<Vector2>(ball, "pos");
                Assert.LessOrEqual(bpos.x, wallX + 0.01f, $"Escaped right wall at frame {i}");
                Assert.LessOrEqual(bpos.y, wallY + 0.01f, $"Escaped top wall at frame {i}");
            }
        }

        /// <summary>
        /// Scenario F8: Wall bounce at grazing angle ? tangent dominant.
        /// Expected: Small normal bounce, mostly tangent motion preserved.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator EdgeCase_GrazingWallBounce_TangentDominant()
        {
            float right = GetField<float>(ball, "right");
            float radius = GetField<float>(ball, "radius");

            // Start VERY close - ball must reach wall
            SetField(ball, "pos", new Vector2(right - radius - 0.1f, -1.5f));
            SetField(ball, "vel", new Vector2(4f, 4f)); // Strong push

            bool bounced = false;

            for (int i = 0; i < 100; i++)
            {
                yield return new WaitForFixedUpdate();
                Vector2 p = GetField<Vector2>(ball, "pos");
                Vector2 v = GetField<Vector2>(ball, "vel");

                if (p.x >= right - radius - 0.01f && v.x < 0f)
                {
                    bounced = true;
                    Assert.Greater(Mathf.Abs(v.y), Mathf.Abs(v.x), "Tangent component not dominant after grazing bounce");
                    break;
                }
            }

            Assert.IsTrue(bounced, "Ball never hit wall");
        }
    }
}
