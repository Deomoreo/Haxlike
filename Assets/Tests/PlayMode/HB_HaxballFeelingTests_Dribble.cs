using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayModeTests
{
    /// <summary>
    /// Test "feeling" per il dribbling stile Haxball:
    /// - Player dietro, palla davanti, movimento costante.
    /// - Distanza stabile attorno a sumR.
    /// - Palla sempre leggermente davanti al player.
    /// - Rilascio: la palla si stacca e rallenta.
    /// </summary>
    public class HB_HaxballFeelingTests_Dribble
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
            Assert.IsNotNull(tNetworkIdentity, "Mirror.NetworkIdentity non trovato");

            playerObj = new GameObject("Player_DribbleFeeling");
            ballObj = new GameObject("Ball_DribbleFeeling");

            playerObj.AddComponent(tNetworkIdentity);
            ballObj.AddComponent(tNetworkIdentity);

            // Attiva il "server" Mirror per far girare i NetworkBehaviour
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

            // Ball base params
            SetField(ball, "mass", 1f);
            SetField(ball, "radius", 0.24f);
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            var setBounds = tBall.GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
            setBounds?.Invoke(ball, new object[] { new Rect(-15, -8, 30, 16) });

            // PlayerKick link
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
        /// FEELING-DR1: Dribbling dritto stile Haxball.
        /// - Player dietro, palla davanti sullo stesso asse X.
        /// - Movimento costante.
        /// - Distanza ball-player ~ sumR, palla sempre davanti.
        /// - Dopo che il player si ferma, la palla si stacca e rallenta.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator Dribble_Straight_HaxballFeeling()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            // Setup iniziale: player a sinistra, ball davanti lungo X
            Vector2 playerPos = Vector2.zero;
            playerObj.transform.position = playerPos;

            float initialGap = 0.02f; // leggermente più della distanza di contatto
            Vector2 ballPos = new Vector2(sumR + initialGap, 0f);
            SetField(ball, "pos", ballPos);
            SetField(ball, "vel", Vector2.zero);
            ballObj.transform.position = ballPos;

            // Parametri "feeling"
            Vector2 vPlayer = new Vector2(2.0f, 0f); // velocità di spinta
            int dribbleFrames = 40;                 // ~0.8 s a 50FPS
            float maxPenetration = 0.04f;           // quanto accettiamo che dist < sumR
            float maxDistDeviation = 0.10f;         // quanto dist può deviare da sumR
            float minForwardVx = 0.4f;              // velocità X media della ball in avanti

            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = Vector2.zero;

            var mContact = tBall.GetMethod("ContactFromPlayer", BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(mContact, "ContactFromPlayer non trovato su HB_Ball");

            float minDist = float.MaxValue;
            float maxDist = 0f;
            float accumulatedVx = 0f;
            int vxSamples = 0;

            // Fase 1: dribbling con spinta costante
            for (int i = 0; i < dribbleFrames; i++)
            {
                float dt = Time.fixedDeltaTime;
                playerPos += vPlayer * dt;
                playerObj.transform.position = playerPos;
                rb.velocity = vPlayer;

                Vector2 bposBefore = GetField<Vector2>(ball, "pos");
                float distNow = (bposBefore - playerPos).magnitude;

                // Applichiamo contact quando siamo vicini
                if (distNow <= sumR + 0.2f)
                {
                    mContact.Invoke(ball, new object[] { playerPos, vPlayer, playerR });
                }

                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 bvel = GetField<Vector2>(ball, "vel");
                float dist = (bpos - playerPos).magnitude;

                minDist = Mathf.Min(minDist, dist);
                maxDist = Mathf.Max(maxDist, dist);
                accumulatedVx += bvel.x;
                vxSamples++;

                // Palla deve stare davanti (sull'asse X)
                Assert.Greater(bpos.x, playerPos.x - 0.01f, $"Ball è finita dietro al player al tick {i}");

                // Nessuna penetrazione assurda
                Assert.GreaterOrEqual(dist, sumR - maxPenetration - 1e-3f,
                    $"Penetrazione eccessiva durante dribbling (tick {i}): dist={dist:F3}, sumR={sumR:F3}");
            }

            // Controllo distanza media
            float midDist = (minDist + maxDist) * 0.5f;
            Assert.LessOrEqual(Mathf.Abs(midDist - sumR), maxDistDeviation,
                $"Distanza media ball-player non Haxball-like: dist≈{midDist:F3}, sumR={sumR:F3}");

            // Controllo velocità media della ball lungo X
            float avgVx = accumulatedVx / Mathf.Max(1, vxSamples);
            Assert.Greater(avgVx, minForwardVx,
                $"Ball non avanza abbastanza durante dribbling: vx_avg={avgVx:F3}");

            // Fase 2: rilascio
            rb.velocity = Vector2.zero;
            vPlayer = Vector2.zero;

            int releaseFrames = 30; // ~0.6s
            Vector2 ballPosAtReleaseStart = GetField<Vector2>(ball, "pos");
            Vector2 playerPosRelease = playerObj.transform.position;

            for (int i = 0; i < releaseFrames; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            Vector2 ballPosEnd = GetField<Vector2>(ball, "pos");
            float distAtEnd = (ballPosEnd - playerPosRelease).magnitude;
            float distAtStart = (ballPosAtReleaseStart - playerPosRelease).magnitude;

            // La ball deve essersi staccata un po' in avanti dopo che il player ha smesso
            Assert.Greater(distAtEnd, distAtStart + 0.05f,
                $"Ball non si è staccata a sufficienza dopo il rilascio: distStart={distAtStart:F3}, distEnd={distAtEnd:F3}");

            // E non deve aver accelerato (!) dopo il rilascio
            Vector2 vEnd = GetField<Vector2>(ball, "vel");
            Assert.Less(vEnd.magnitude, avgVx + 0.1f,
                $"Ball sembra accelerare dopo il rilascio: vEnd={vEnd.magnitude:F3}, vDribble≈{avgVx:F3}");
        }
    }
}