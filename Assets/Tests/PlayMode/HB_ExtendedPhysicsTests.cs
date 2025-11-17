// ============================================================================
// EXTENDED HAXBALL PHYSICS TESTS
// ---------------------------------------------------------------------------
// Additional realistic gameplay scenarios testing anti-magnetism, 
// diagonal dribbling, wall interactions, and edge cases.
//
// These tests complement HB_HaxballCoreScenariosTests with more specific
// scenarios that could reveal subtle physics bugs.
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
    /// Extended physics tests for HB_Ball and HB_PlayerKick.
    /// Focus: anti-magnetism, diagonal movement, wall sliding, edge cases.
    /// </summary>
    public class HB_ExtendedPhysicsTests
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

            playerObj = new GameObject("Player_Ext");
            ballObj = new GameObject("Ball_Ext");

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

        /// <summary>
        /// Scenario: Player runs parallel to ball at safe distance.
        /// Expected: Ball should NOT move (no magnetism).
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator ParallelMovement_NoMagnetism()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = Vector2.zero;

            float safeGap = 0.12f;
            playerObj.transform.position = new Vector2(-(sumR + safeGap), 0f);
            Vector2 ballStart = GetField<Vector2>(ball, "pos");

            for (int i = 0; i < 30; i++)
            {
                Vector2 pp = (Vector2)playerObj.transform.position + Vector2.up * 0.05f;
                playerObj.transform.position = pp;
                yield return new WaitForFixedUpdate();
            }

            Vector2 ballEnd = GetField<Vector2>(ball, "pos");
            float moved = (ballEnd - ballStart).magnitude;
            Assert.LessOrEqual(moved, 0.02f, $"Ball moved {moved:F3}m (magnetism!)");
        }

        /// <summary>
        /// Scenario: Player dribbles diagonally.
        /// Expected: Ball maintains diagonal direction.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator DiagonalDribble_KeepsDirection()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            Vector2 diagonal = new Vector2(1f, 1f).normalized;
            playerObj.transform.position = -diagonal * (sumR + 0.01f);

            Vector2 vPlayer = diagonal * 2.5f;
            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);

            for (int i = 0; i < 25; i++)
            {
                Vector2 pp = (Vector2)playerObj.transform.position + vPlayer * Time.fixedDeltaTime;
                playerObj.transform.position = pp;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - pp).magnitude <= sumR + 0.2f)
                    mContact.Invoke(ball, new object[] { pp, vPlayer, playerR });

                yield return new WaitForFixedUpdate();
            }

            Vector2 bfinal = GetField<Vector2>(ball, "pos");
            float angleDeg = Vector2.SignedAngle(Vector2.right, bfinal);
            Assert.Less(Mathf.Abs(angleDeg - 45f), 20f, $"Not diagonal: angle={angleDeg:F1}°");
        }

        /// <summary>
        /// Scenario: Ball slides along bottom wall while being pushed.
        /// Expected: Ball moves horizontally, stays near wall.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator WallSlide_MovesParallel()
        {
            float bottom = GetField<float>(ball, "bottom");
            float radius = GetField<float>(ball, "radius");
            float playerR = GetField<float>(playerKick, "playerRadius");
            float sumR = playerR + radius;
            float wallY = bottom + radius;

            Vector2 ballStart = new Vector2(0f, wallY + 0.03f);
            SetField(ball, "pos", ballStart);
            SetField(ball, "vel", Vector2.zero);

            Vector2 playerPos = new Vector2(ballStart.x - (sumR + 0.02f), ballStart.y);
            playerObj.transform.position = playerPos;

            Vector2 vPlayer = new Vector2(2f, 0.3f);
            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);

            for (int i = 0; i < 35; i++)
            {
                playerPos += vPlayer * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - playerPos).magnitude <= sumR + 0.3f)
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });

                yield return new WaitForFixedUpdate();
            }

            Vector2 bfinal = GetField<Vector2>(ball, "pos");
            Assert.Greater(bfinal.x - ballStart.x, 0.8f, $"Didn't slide: ?x={bfinal.x - ballStart.x:F3}");
            Assert.Less(Mathf.Abs(bfinal.y - wallY), 0.15f, $"Drifted from wall: y={bfinal.y:F3}");
        }

        /// <summary>
        /// Scenario: Ball kicked at high speed hits wall.
        /// Expected: Bounces back with reduced speed.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator FastBallHitsWall_BounceReduced()
        {
            float left = GetField<float>(ball, "left");
            float radius = GetField<float>(ball, "radius");
            float wallBounce = GetField<float>(ball, "wallBounce");

            // Start VERY close to wall
            SetField(ball, "pos", new Vector2(-0.5f, 0f));
            SetField(ball, "vel", Vector2.zero);
            
            var mApplyKick = ball.GetType().GetMethod("ApplyKick", BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(mApplyKick, "ApplyKick not found");
            
            float mass = GetField<float>(ball, "mass");
            float desiredSpeed = 12f; // Very strong kick
            float impulse = desiredSpeed * mass;
            
            mApplyKick.Invoke(ball, new object[] { Vector2.left, impulse });

            float speedBefore = GetField<Vector2>(ball, "vel").magnitude;
            bool bounced = false;

            for (int i = 0; i < 100; i++)
            {
                yield return new WaitForFixedUpdate();
                Vector2 p = GetField<Vector2>(ball, "pos");
                Vector2 v = GetField<Vector2>(ball, "vel");

                if (p.x <= left + radius + 0.02f && v.x > 0f)
                {
                    bounced = true;
                    Assert.Greater(v.x, 0f, "Not reversed");
                    Assert.Less(v.x, speedBefore * (wallBounce + 0.3f), "Not reduced");
                    break;
                }
            }

            Assert.IsTrue(bounced, "Never bounced");
        }

        /// <summary>
        /// Scenario: Player and ball at same position (degenerate case).
        /// Expected: System handles gracefully, no NaN.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator SamePosition_NoNaN()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");

            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);
            playerObj.transform.position = Vector2.zero;

            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = new Vector2(1f, 0f);

            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);

            for (int i = 0; i < 8; i++)
            {
                Vector2 pp = playerObj.transform.position;
                mContact.Invoke(ball, new object[] { pp, rb.velocity, playerR });
                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Assert.IsFalse(float.IsNaN(bpos.x), "NaN!");
            }

            Vector2 bfinal = GetField<Vector2>(ball, "pos");
            Assert.Greater(bfinal.magnitude, 0.05f, "Didn't separate");
        }

        /// <summary>
        /// Scenario: Ball velocity exceeds maxSpeed.
        /// Expected: Clamped to maxSpeed.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator ExcessiveSpeed_Clamped()
        {
            float maxSpeed = GetField<float>(ball, "maxSpeed");

            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", new Vector2(maxSpeed * 3f, 0f));

            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            Vector2 v = GetField<Vector2>(ball, "vel");
            Assert.LessOrEqual(v.magnitude, maxSpeed + 0.1f, $"|v|={v.magnitude:F2} > max={maxSpeed:F2}");
        }

        /// <summary>
        /// Scenario: Rapid zig-zag dribbling.
        /// Expected: Ball maintains forward progress.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator ZigZagDribble_Progresses()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            Vector2 playerPos = new Vector2(-(sumR + 0.01f), 0f);
            playerObj.transform.position = playerPos;

            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
            Vector2 vPlayer = new Vector2(2f, 0.8f);

            for (int i = 0; i < 36; i++)
            {
                if (i % 6 == 0 && i > 0) vPlayer.y = -vPlayer.y;

                playerPos += vPlayer * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - playerPos).magnitude <= sumR + 0.2f)
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });

                yield return new WaitForFixedUpdate();
            }

            Vector2 bfinal = GetField<Vector2>(ball, "pos");
            Assert.Greater(bfinal.x, 0.6f, $"No progress: x={bfinal.x:F3}");
        }

        /// <summary>
        /// Scenario: Ball in corner, player pushes.
        /// Expected: Ball stays in bounds.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator CornerPush_StaysInBounds()
        {
            float right = GetField<float>(ball, "right");
            float top = GetField<float>(ball, "top");
            float radius = GetField<float>(ball, "radius");
            float playerR = GetField<float>(playerKick, "playerRadius");
            float sumR = playerR + radius;

            float wallX = right - radius;
            float wallY = top - radius;

            Vector2 ballStart = new Vector2(wallX - 0.05f, wallY - 0.05f);
            SetField(ball, "pos", ballStart);
            SetField(ball, "vel", Vector2.zero);

            Vector2 playerPos = ballStart - new Vector2(sumR + 0.03f, sumR + 0.03f);
            playerObj.transform.position = playerPos;

            Vector2 vPlayer = new Vector2(1.2f, 1.2f);
            var mContact = ball.GetType().GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);

            for (int i = 0; i < 25; i++)
            {
                playerPos += vPlayer * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                if ((bpos - playerPos).magnitude <= sumR + 0.3f)
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });

                yield return new WaitForFixedUpdate();

                bpos = GetField<Vector2>(ball, "pos");
                Assert.LessOrEqual(bpos.x, wallX + 0.01f, $"Escaped right wall tick {i}");
                Assert.LessOrEqual(bpos.y, wallY + 0.01f, $"Escaped top wall tick {i}");
            }
        }
    }
}
