using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayModeTests
{
    /// <summary>
    /// Test molto stretti contro il magnetismo:
    /// - Player che corre parallelo vicino alla palla non deve muoverla.
    /// - Player fermo a distanza quasi di contatto non deve muovere la palla.
    /// </summary>
    public class HB_HaxballFeelingTests_Magnetism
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

            Assert.IsNotNull(tPlayerKick, "HB_PlayerKick non trovato");
            Assert.IsNotNull(tBall, "HB_Ball non trovato");

            playerObj = new GameObject("Player_Magnetism");
            ballObj = new GameObject("Ball_Magnetism");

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

            var setBounds = tBall.GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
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
        /// MAG1: Player corre parallelo vicino alla palla, nessuna interazione.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator NoMagnetism_ParallelRun_Tight()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            // Ball ferma al centro
            Vector2 ballPos = Vector2.zero;
            SetField(ball, "pos", ballPos);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = ballPos;

            // Player a sinistra e sopra di un offset piccolo ma > sumR (no contatto)
            float gap = 0.12f; // distanza in più oltre sumR
            Vector2 playerPos = new Vector2(-2f, sumR + gap);
            playerObj.transform.position = playerPos;

            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = new Vector2(3.0f, 0f);

            Vector2 ballStart = GetField<Vector2>(ball, "pos");

            int frames = 50; // ~1s
            float minDistance = float.MaxValue;

            for (int i = 0; i < frames; i++)
            {
                playerPos += rb.velocity * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 bvel = GetField<Vector2>(ball, "vel");
                float dist = (bpos - playerPos).magnitude;
                minDistance = Mathf.Min(minDistance, dist);

                // palla non deve praticamente muoversi
                Assert.LessOrEqual(bvel.magnitude, 0.03f,
                    $"MAG1: ball ha acquisito velocità ({bvel.magnitude:F3}) solo perché il player corre parallelo vicino");
            }

            Vector2 ballEnd = GetField<Vector2>(ball, "pos");
            float moved = (ballEnd - ballStart).magnitude;

            Assert.LessOrEqual(moved, 0.05f,
                $"MAG1: ball si è spostata {moved:F3}m per il solo movimento parallelo del player (magnetismo)");

            // il player non deve mai scendere sotto sumR (nessun contatto)
            Assert.GreaterOrEqual(minDistance, sumR + 0.02f - 1e-3f,
                $"MAG1: distanza minima {minDistance:F3} troppo bassa, sembra esserci auto-contact (magnetismo)");
        }

        /// <summary>
        /// MAG2: Player fermo vicino alla ball ma non in contatto → ball non si muove.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator NoMagnetism_IdleNearBall_Tight()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            // Ball al centro
            Vector2 ballPos = Vector2.zero;
            SetField(ball, "pos", ballPos);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = ballPos;

            // Player quasi a contatto ma fermo
            float gap = 0.04f; // pochissimo, ma >0
            Vector2 playerPos = new Vector2(-(sumR + gap), 0f);
            playerObj.transform.position = playerPos;

            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = Vector2.zero;

            Vector2 ballStart = GetField<Vector2>(ball, "pos");

            int frames = 60; // ~1.2s

            for (int i = 0; i < frames; i++)
            {
                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 bvel = GetField<Vector2>(ball, "vel");
                float dist = (bpos - playerPos).magnitude;

                Assert.LessOrEqual(bvel.magnitude, 0.02f,
                    $"MAG2: ball ha acquisito velocità ({bvel.magnitude:F3}) con player fermo vicino");
                Assert.GreaterOrEqual(dist, sumR + 0.0f - 1e-3f,
                    $"MAG2: ball è stata 'risucchiata' verso il player (dist={dist:F3}, sumR={sumR:F3})");
            }

            Vector2 ballEnd = GetField<Vector2>(ball, "pos");
            float moved = (ballEnd - ballStart).magnitude;

            Assert.LessOrEqual(moved, 0.03f,
                $"MAG2: ball si è spostata {moved:F3}m con player fermo vicino (magnetismo)");
        }
    }
}