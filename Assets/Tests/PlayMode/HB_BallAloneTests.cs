// ============================================================================
// HAXBALL PHYSICS: BALL ALONE TESTS (Category A)
// ---------------------------------------------------------------------------
// Tests for ball behavior without player interaction:
// - Friction/damping
// - Max speed enforcement
// - Wall bounces (perpendicular, diagonal, corner, grazing)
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
    /// Category A: Ball Alone - Tests ball physics without player interaction.
    /// </summary>
    public class HB_BallAloneTests
    {
        GameObject ballObj;
        Component ball;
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
            tBall = Find("HB_Ball");
            tNetworkIdentity = Find("Mirror.NetworkIdentity");
            tNetworkServer = Find("Mirror.NetworkServer");
            Assert.IsNotNull(tBall);

            ballObj = new GameObject("Ball_Alone");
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

            ball = ballObj.AddComponent(tBall);

            SetField(ball, "mass", 1f);
            SetField(ball, "radius", 0.24f);
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            var setBounds = ball.GetType().GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
            setBounds?.Invoke(ball, new object[] { new Rect(-10, -5, 20, 10) });
        }

        [TearDown]
        public void Teardown()
        {
            pActive?.SetValue(null, false, null);
            if (ballObj) UnityEngine.Object.DestroyImmediate(ballObj);
        }

        /// <summary>
        /// Scenario A1: Ball with initial velocity slows down due to friction.
        /// Expected: Speed decreases monotonically, no sudden increases.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator Friction_MonotonicDecrease()
        {
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", new Vector2(3f, 0f));

            float prevSpeed = GetField<Vector2>(ball, "vel").magnitude;

            for (int i = 0; i < 40; i++)
            {
                yield return new WaitForFixedUpdate();
                float speed = GetField<Vector2>(ball, "vel").magnitude;
                Assert.LessOrEqual(speed, prevSpeed + 1e-4f, $"Speed increased at tick {i}");
                prevSpeed = speed;
            }

            float finalSpeed = GetField<Vector2>(ball, "vel").magnitude;
            Assert.Less(finalSpeed, 3f * 0.5f, "Ball didn't slow down enough");
        }

        /// <summary>
        /// Scenario A2: Apply multiple strong impulses ? maxSpeed enforced.
        /// Expected: Velocity magnitude never exceeds maxSpeed + small tolerance.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator MaxSpeed_MultipleKicks_Clamped()
        {
            float maxSpeed = GetField<float>(ball, "maxSpeed");
            SetField(ball, "pos", Vector2.zero);

            var mApplyKick = ball.GetType().GetMethod("ApplyKick", BindingFlags.Public | BindingFlags.Instance);
            float mass = GetField<float>(ball, "mass");

            for (int k = 0; k < 3; k++)
            {
                mApplyKick.Invoke(ball, new object[] { Vector2.right, maxSpeed * mass * 2f });
                yield return new WaitForFixedUpdate();

                float speed = GetField<Vector2>(ball, "vel").magnitude;
                Assert.LessOrEqual(speed, maxSpeed + 0.1f, $"Speed exceeded maxSpeed: {speed:F2} > {maxSpeed:F2}");
            }
        }

        /// <summary>
        /// Scenario A3: Ball hits right wall perpendicularly ? bounces back with reduced speed.
        /// Expected: Velocity X-component inverted and reduced according to wallBounce factor.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator WallBounce_RightWall_Perpendicular()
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
                    Assert.Less(v.x, 0f, "Velocity not inverted after wall hit");
                    Assert.Less(Mathf.Abs(v.x), vxBefore * (wallBounce + 0.3f), "Bounce not reduced");
                    break;
                }
            }

            Assert.IsTrue(bounced, "Ball never bounced off wall");
        }

        /// <summary>
        /// Scenario A4: Ball hits wall at diagonal angle ? normal component bounces, tangent preserved.
        /// Expected: X-component inverted, Y-component roughly preserved.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator WallBounce_RightWall_Diagonal()
        {
            float right = GetField<float>(ball, "right");
            float radius = GetField<float>(ball, "radius");

            // Start closer to wall with increased friction
            SetField(ball, "pos", new Vector2(right - radius - 0.35f, 0f));
            SetField(ball, "vel", new Vector2(3.5f, 2f)); // Slightly faster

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
                    Assert.Less(v.x, 0f, "X-component not inverted");
                    Assert.Greater(v.y, 0f, "Y-component sign changed unexpectedly");
                    Assert.Less(Mathf.Abs(v.y - vyBefore), 1f, "Y-component changed too much");
                    break;
                }
            }

            Assert.IsTrue(bounced, "Ball never bounced");
        }

        /// <summary>
        /// Scenario A5: Ball hits corner (top-right) ? both components bounce, velocity remains bounded.
        /// Expected: Ball escapes corner within reasonable frames, no velocity explosion.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator CornerBounce_TopRight_Stable()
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

                Assert.LessOrEqual(v.magnitude, maxSpeed + 0.2f, $"Velocity exploded: {v.magnitude:F2}");

                if (p.x < right - radius - 0.2f || p.y < top - radius - 0.2f)
                {
                    escaped = true;
                    break;
                }
            }

            Assert.IsTrue(escaped, "Ball stuck in corner");
        }
    }
}
