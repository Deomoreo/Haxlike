using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayModeTests
{
    /// <summary>
    /// Test anti-calamita in scenari simili al gameplay reale:
    /// - MAG-CHASE-1: player cammina vicino alla palla quasi ferma -> la palla non deve muoversi in modo evidente.
    /// - MAG-CHASE-2: palla lenta, player dietro che la rincorre restando fuori contatto -> niente "aggancio" o boost.
    /// 
    /// NOTA: questi test girano in modalità OFFLINE (NetworkServer inactive) per evitare problemi con il loop Mirror.
    /// </summary>
    public class HB_HaxballFeelingTests_MagnetismChase
    {
        GameObject playerObj;
        GameObject ballObj;
        Component playerKick; // HB_PlayerKick
        Component ball;       // HB_Ball

        Type tPlayerKick;
        Type tBall;
        Type tNetworkIdentity;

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

            Assert.IsNotNull(tPlayerKick, "HB_PlayerKick non trovato");
            Assert.IsNotNull(tBall, "HB_Ball non trovato");
            Assert.IsNotNull(tNetworkIdentity, "NetworkIdentity non trovato");

            playerObj = new GameObject("Player_MagnetismChase");
            ballObj = new GameObject("Ball_MagnetismChase");

            // Aggiungiamo NetworkIdentity per soddisfare i NetworkBehaviour,
            // ma NON attiviamo NetworkServer: i componenti funzionano in modalità offline.
            playerObj.AddComponent(tNetworkIdentity);
            ballObj.AddComponent(tNetworkIdentity);

            playerKick = playerObj.AddComponent(tPlayerKick);
            ball = ballObj.AddComponent(tBall);

            var rb = playerObj.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;

            // Parametri base palla
            SetField(ball, "mass", 1f);
            SetField(ball, "radius", 0.24f);
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            var setBounds = tBall.GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
            setBounds?.Invoke(ball, new object[] { new Rect(-10, -5, 20, 10) });

            // Link HB_PlayerKick -> HB_Ball
            SetField(playerKick, "ball", ball);
            SetField(playerKick, "playerRadius", 0.35f);
            SetField(playerKick, "useRateLimit", false);
        }

        [TearDown]
        public void Teardown()
        {
            if (playerObj) UnityEngine.Object.DestroyImmediate(playerObj);
            if (ballObj) UnityEngine.Object.DestroyImmediate(ballObj);
        }

        /// <summary>
        /// MAG-CHASE-1: player cammina vicino alla palla quasi ferma senza toccarla -> palla non deve muoversi in modo evidente.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator Magnetism_WalkNearSlowBall_NoPull()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            // Palla quasi ferma
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", new Vector2(0.5f, 0f)); // velocità molto bassa
            ballObj.transform.position = Vector2.zero;

            // Player parte dietro e leggermente sopra: traccia una linea quasi parallela
            float gap = 0.06f; // gap oltre sumR
            Vector2 playerPos = new Vector2(-1.0f, sumR + gap);
            playerObj.transform.position = playerPos;

            var rb = playerObj.GetComponent<Rigidbody2D>();
            rb.velocity = new Vector2(2.0f, 0f); // camminata "di fianco"

            Vector2 ballStart = GetField<Vector2>(ball, "pos");
            int frames = 60; // ~1.2s

            float maxBallSpeed = 0f;
            float maxBallMove = 0f;

            for (int i = 0; i < frames; i++)
            {
                playerPos += rb.velocity * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 bvel = GetField<Vector2>(ball, "vel");
                float dist = (bpos - playerPos).magnitude;

                maxBallSpeed = Mathf.Max(maxBallSpeed, bvel.magnitude);
                maxBallMove = Mathf.Max(maxBallMove, (bpos - ballStart).magnitude);

                // Player non deve entrare in contatto (dist sempre > sumR)
                Assert.GreaterOrEqual(dist, sumR + 0.0f - 1e-3f,
                    $"MAG-CHASE-1: player ha toccato la ball (dist={dist:F3}, sumR={sumR:F3})");
            }

            Assert.LessOrEqual(maxBallSpeed, 0.2f,
                $"MAG-CHASE-1: ball ha accelerato troppo solo per il passaggio vicino del player: |v|max={maxBallSpeed:F3}");
            Assert.LessOrEqual(maxBallMove, 0.3f,
                $"MAG-CHASE-1: ball si è spostata troppo per il passaggio vicino del player: move={maxBallMove:F3}");
        }

        /// <summary>
        /// MAG-CHASE-2: palla lenta, player dietro che la rincorre restando leggermente più lontano di sumR+gap.
        /// Vogliamo evitare che la ball venga "agganciata" se rimani fuori contatto.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator Magnetism_SlowChase_NoSnap()
        {
            float playerR = GetField<float>(playerKick, "playerRadius");
            float radius = GetField<float>(ball, "radius");
            float sumR = playerR + radius;

            // Palla che viaggia lenta
            Vector2 ballStart = new Vector2(-2f, 0f);
            Vector2 ballVelStart = new Vector2(1.5f, 0f);
            SetField(ball, "pos", ballStart);
            SetField(ball, "vel", ballVelStart);
            ballObj.transform.position = ballStart;

            float gap = 0.06f;
            Vector2 playerPos = ballStart - new Vector2(sumR + gap, 0f);
            playerObj.transform.position = playerPos;

            var rb = playerObj.GetComponent<Rigidbody2D>();
            Vector2 playerVel = new Vector2(1.4f, 0f);
            rb.velocity = playerVel;

            int frames = 60;
            float minDist = float.MaxValue;
            float maxBallSpeedInc = 0f;

            Vector2 prevBallVel = ballVelStart;

            for (int i = 0; i < frames; i++)
            {
                playerPos += playerVel * Time.fixedDeltaTime;
                playerObj.transform.position = playerPos;

                yield return new WaitForFixedUpdate();

                Vector2 bpos = GetField<Vector2>(ball, "pos");
                Vector2 bvel = GetField<Vector2>(ball, "vel");

                float dist = (bpos - playerPos).magnitude;
                minDist = Mathf.Min(minDist, dist);

                float speedInc = bvel.magnitude - prevBallVel.magnitude;
                if (speedInc > maxBallSpeedInc) maxBallSpeedInc = speedInc;
                prevBallVel = bvel;
            }

            // Il player deve essere rimasto fuori contatto (≥ sumR)
            Assert.GreaterOrEqual(minDist, sumR - 1e-3f,
                $"MAG-CHASE-2: player è arrivato a contatto con la ball (dist={minDist:F3}, sumR={sumR:F3})");

            // La ball non deve subire "snap" di velocità verso l'alto solo perché sei dietro
            Assert.LessOrEqual(maxBallSpeedInc, 0.2f,
                $"MAG-CHASE-2: ball ha ricevuto un boost di velocità ({maxBallSpeedInc:F3}) solo perché il player la insegue da dietro");
        }
    }
}