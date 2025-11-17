using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayModeTests
{
    /// <summary>
    /// Tests specifici per avvicinare il feeling al video di Haxball:
    /// palla calciata forte in campo aperto.
    /// </summary>
    public class HB_HaxballFeelingTests_Ball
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

            ballObj = new GameObject("Ball_Feeling");
            ballObj.AddComponent(tNetworkIdentity);
            ball = ballObj.AddComponent(tBall);

            // Attiva NetworkServer per far girare i NetworkBehaviour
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

            // Parametri base
            SetField(ball, "mass", 1f);
            SetField(ball, "radius", 0.24f);
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            var setBounds = tBall.GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
            setBounds?.Invoke(ball, new object[] { new Rect(-15, -8, 30, 16) }); // campo più largo per questo test
        }

        [TearDown]
        public void Teardown()
        {
            pActive?.SetValue(null, false, null);
            if (ballObj) UnityEngine.Object.DestroyImmediate(ballObj);
        }

        /// <summary>
        /// FEELING-1: Palla calciata forte in campo aperto.
        /// Vogliamo:
        /// - Speed iniziale ≈ expectedKickSpeed
        /// - Dopo tHalfSecond, speed ≈ expectedKickSpeed * halfFactor (frizione)
        /// - Dopo tTravelSecond, distanza percorsa ≈ expectedDistance ± tolleranza.
        ///
        /// I valori andranno raffinati guardando il video di Haxball.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator Ball_StrongKick_OpenField_HaxballFeeling()
        {
            float maxSpeed = GetField<float>(ball, "maxSpeed");
            float mass = GetField<float>(ball, "mass");

            // Parametri iniziali (da rifinire sul video):
            float expectedKickSpeed = Mathf.Min(maxSpeed, 11.0f); // stima iniziale
            float tHalfSecond = 1.0f;                             // dopo 1 secondo
            float halfFactor = 0.5f;                              // la palla mantiene circa metà speed dopo 1s
            float tTravelSecond = 2.5f;                           // dopo 2.5 s
            float expectedDistance = 14f;                         // distanza più vicina al comportamento attuale


            // KICK
            var mApplyKick = tBall.GetMethod("ApplyKick", BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(mApplyKick);

            float impulse = expectedKickSpeed * mass;
            mApplyKick.Invoke(ball, new object[] { Vector2.right, impulse });

            yield return new WaitForFixedUpdate();

            Vector2 v0 = GetField<Vector2>(ball, "vel");
            float v0mag = v0.magnitude;

            // 1) Speed iniziale vicina a expectedKickSpeed
            Assert.Greater(v0mag, expectedKickSpeed * 0.8f, $"Kick iniziale troppo debole: {v0mag:F2} vs {expectedKickSpeed:F2}");
            Assert.Less(v0mag, maxSpeed + 0.2f, $"Kick iniziale supera troppo maxSpeed: {v0mag:F2} vs max={maxSpeed:F2}");

            // 2) Dopo tHalfSecond, controlliamo che la speed sia circa halfFactor * v0
            int framesHalf = Mathf.CeilToInt(tHalfSecond / Time.fixedDeltaTime);
            for (int i = 0; i < framesHalf; i++)
                yield return new WaitForFixedUpdate();

            Vector2 vHalf = GetField<Vector2>(ball, "vel");
            float vHalfMag = vHalf.magnitude;
            float targetHalf = v0mag * halfFactor;
            float diffHalf = Mathf.Abs(vHalfMag - targetHalf);

            Assert.Less(diffHalf, Mathf.Max(0.5f, targetHalf * 0.35f),
                $"Frenata non coerente: vHalf={vHalfMag:F2}, target={targetHalf:F2}");

            // 3) Dopo tTravelSecond totale, la palla deve aver percorso ~expectedDistance
            int framesTravel = Mathf.CeilToInt((tTravelSecond - tHalfSecond) / Time.fixedDeltaTime);
            for (int i = 0; i < framesTravel; i++)
                yield return new WaitForFixedUpdate();
            Vector2 pEnd = GetField<Vector2>(ball, "pos");
            float dist = (pEnd - Vector2.zero).magnitude;

            Assert.Less(
                Mathf.Abs(dist - expectedDistance),
                Mathf.Max(1.5f, expectedDistance * 0.2f),
                $"Distanza percorsa non coerente col feeling: dist={dist:F2}, atteso≈{expectedDistance:F2}");
        }
    }
}