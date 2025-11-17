using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayModeTests
{
    /// <summary>
    /// Tests specifici per il feeling di movimento del player,
    /// calibrati sul video di Haxball originale.
    /// </summary>
    public class HB_HaxballFeelingTests_Player
    {
        GameObject playerObj;
        Component playerNetwork;

        Type tPlayerNetwork;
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
            tPlayerNetwork = Find("PlayerNetwork");
            tNetworkIdentity = Find("Mirror.NetworkIdentity");
            tNetworkServer = Find("Mirror.NetworkServer");

            Assert.IsNotNull(tPlayerNetwork);

            playerObj = new GameObject("Player_Feeling");
            playerObj.AddComponent(tNetworkIdentity);
            playerNetwork = playerObj.AddComponent(tPlayerNetwork);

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

            // IMPORTANT: nei test disattiviamo la lettura input client
            SetField(playerNetwork, "disableClientInputForTests", true);
        }

        [TearDown]
        public void Teardown()
        {
            pActive?.SetValue(null, false, null);
            if (playerObj) UnityEngine.Object.DestroyImmediate(playerObj);
        }

        /// <summary>
        /// FEELING-2: da fermo a full speed e scivolamento.
        /// Vogliamo:
        /// - dopo tAccel, |v| ≈ targetSpeed (feeling accelerazione Haxball)
        /// - dopo aver mollato l'input, scivola per tGlide con una certa decelerazione.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator Player_AccelAndGlide_HaxballFeeling()
        {
            var rb = playerObj.GetComponent<Rigidbody2D>();
            Assert.IsNotNull(rb);

            float maxSpeed = GetField<float>(playerNetwork, "maxSpeed");

            // Parametri da tarare guardando il video:
            float tAccel = 0.8f;                  // tempo per arrivare ~al max speed
            float targetSpeed = maxSpeed * 0.9f;  // dopo tAccel siamo al 90% del max
            float tGlide = 0.7f;                  // quanto scivola dopo stop
            float glideFactor = 0.4f;             // dopo tGlide, speed ~40% di quella al momento dello stop

            // Simula input costante verso destra lato server: settiamo serverInput via reflection
            var fServerInput = tPlayerNetwork.GetField("serverInput", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(fServerInput, "serverInput field non trovato in PlayerNetwork");

            // Fase 1: accelera per tAccel
            int framesAccel = Mathf.CeilToInt(tAccel / Time.fixedDeltaTime);
            for (int i = 0; i < framesAccel; i++)
            {
                fServerInput.SetValue(playerNetwork, Vector2.right);
                yield return new WaitForFixedUpdate();
            }

            Vector2 vAfterAccel = rb.velocity;
            float speedAfterAccel = vAfterAccel.magnitude;

            Assert.Greater(speedAfterAccel, targetSpeed * 0.8f,
                $"Player troppo lento dopo accel: {speedAfterAccel:F2} vs target≈{targetSpeed:F2}");
            Assert.Less(speedAfterAccel, maxSpeed + 0.5f,
                $"Player supera troppo maxSpeed: {speedAfterAccel:F2} vs max={maxSpeed:F2}");

            // Fase 2: molliamo input e misuriamo lo scivolamento
            fServerInput.SetValue(playerNetwork, Vector2.zero);

            int framesGlide = Mathf.CeilToInt(tGlide / Time.fixedDeltaTime);
            for (int i = 0; i < framesGlide; i++)
                yield return new WaitForFixedUpdate();

            float speedAfterGlide = rb.velocity.magnitude;
            float targetGlideSpeed = speedAfterAccel * glideFactor;

            Assert.Less(Mathf.Abs(speedAfterGlide - targetGlideSpeed), targetGlideSpeed * 0.35f,
                $"Scivolamento non coerente col feeling: vGlide={speedAfterGlide:F2}, target≈{targetGlideSpeed:F2}");
        }
    }
}