using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlayModeTests
{
    /// <summary>
    /// Test "feeling" per il rimbalzo sul muro stile Haxball.
    /// Verifica che:
    /// - l'angolo di uscita sia circa speculare (per un angolo semplice),
    /// - la velocità si riduca ma non muoia.
    /// </summary>
    public class HB_HaxballFeelingTests_Bounce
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

            Assert.IsNotNull(tBall, "HB_Ball non trovato");
            Assert.IsNotNull(tNetworkIdentity, "NetworkIdentity non trovato");

            ballObj = new GameObject("Ball_BounceFeeling");
            ballObj.AddComponent(tNetworkIdentity);
            ball = ballObj.AddComponent(tBall);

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

            // Parametri base palla
            SetField(ball, "mass", 1f);
            SetField(ball, "radius", 0.24f);
            SetField(ball, "pos", Vector2.zero);
            SetField(ball, "vel", Vector2.zero);

            var setBounds = tBall.GetMethod("SetBoundsFromRects", BindingFlags.Public | BindingFlags.Instance);
            setBounds?.Invoke(ball, new object[] { new Rect(-15, -8, 30, 16) });
        }

        [TearDown]
        public void Teardown()
        {
            pActive?.SetValue(null, false, null);
            if (ballObj) UnityEngine.Object.DestroyImmediate(ballObj);
        }

        /// <summary>
        /// FEELING-B1: rimbalzo diagonale sul muro destro.
        /// - Velocità entrante con componente X > 0, Y > 0.
        /// - Dopo rimbalzo: X invertita, Y simile, speed ridotta.
        /// </summary>
        [UnityTest]
        public System.Collections.IEnumerator Bounce_RightWall_Diagonal_HaxballFeeling()
        {
            float right = GetField<float>(ball, "right");
            float radius = GetField<float>(ball, "radius");
            float wallX = right - radius;

            float dampingPerTick = GetField<float>(ball, "dampingPerTick");
            float wallBounce = GetField<float>(ball, "wallBounce");

            // Partiamo vicino al muro destro
            Vector2 startPos = new Vector2(wallX - 0.6f, -0.5f);
            Vector2 startVel = new Vector2(4.0f, 2.5f); // angolo in diagonale verso l'alto a destra

            SetField(ball, "pos", startPos);
            SetField(ball, "vel", startVel);
            ballObj.transform.position = startPos;

            float vInMag = startVel.magnitude;
            float angleIn = Mathf.Atan2(startVel.y, startVel.x) * Mathf.Rad2Deg;

            bool bounced = false;
            Vector2 vOut = Vector2.zero;

            for (int i = 0; i < 120; i++)
            {
                yield return new WaitForFixedUpdate();

                Vector2 p = GetField<Vector2>(ball, "pos");
                Vector2 v = GetField<Vector2>(ball, "vel");

                // Controlliamo quando ha chiaramente rimbalzato (X invertita e p vicino al muro)
                if (!bounced && p.x >= wallX - 0.02f && v.x < 0f)
                {
                    bounced = true;
                    vOut = v;
                    break;
                }
            }

            Assert.IsTrue(bounced, "La palla non ha mai rimbalzato sul muro destro");

            float vOutMag = vOut.magnitude;
            float angleOut = Mathf.Atan2(vOut.y, vOut.x) * Mathf.Rad2Deg;

            // 1) X deve essere invertita
            Assert.Less(vOut.x, 0f, $"Componente X non invertita dopo il bounce: vxOut={vOut.x:F3}");

            // 2) Y deve rimanere dello stesso segno e con magnitudine simile (Haxball-like)
            Assert.Greater(vOut.y, 0f, $"Componente Y ha cambiato verso in modo anomalo: vyOut={vOut.y:F3}");
            Assert.Less(Mathf.Abs(vOut.y - startVel.y), Mathf.Max(1.0f, Mathf.Abs(startVel.y) * 0.4f),
                $"Componente Y cambiata troppo dal bounce: vyIn={startVel.y:F3}, vyOut={vOut.y:F3}");

            // 3) Speed ridotta ma non morta
            Assert.Less(vOutMag, vInMag * (wallBounce + 0.4f) + 0.5f,
                $"Speed dopo il bounce troppo alta: |vOut|={vOutMag:F2}, |vIn|={vInMag:F2}");
            Assert.Greater(vOutMag, vInMag * 0.3f,
                $"Speed dopo il bounce troppo bassa / palla morta: |vOut|={vOutMag:F2}, |vIn|={vInMag:F2}");

            // 4) Angolo di uscita quasi speculare rispetto alla normale (asse X)
            // angolo in entrata vs asse X: angleIn
            // in teoria, Haxball preserva molto la componente tangenziale, quindi
            // il segno di Y è lo stesso e l'angolo vs X cambia principalmente per l'inversione di X
            float mirroredIn = 180f - angleIn; // speculare rispetto all'asse X

            float diffAngle = Mathf.Abs(Mathf.DeltaAngle(mirroredIn, angleOut));
            Assert.Less(diffAngle, 30f,
                $"Angolo di bounce poco Haxball-like: angleIn={angleIn:F1}°, angleOut={angleOut:F1}°, mirroredIn={mirroredIn:F1}°, diff={diffAngle:F1}°");
        }
    }
}