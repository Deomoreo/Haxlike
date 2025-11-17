#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using System.Linq;

public static class SetupHaxballProject
{
    // Nomi layer che il progetto deve avere
    static readonly string[] RequiredLayers =
    {
        "Players",
        "WallsPlayer",
        "WallsBall",
        "Ball_Player",
        "Ball_Wall"
    };

    // COPIA 1: crea layer
    [MenuItem("Haxball/1) Create Required Layers")]
    public static void CreateRequiredLayers()
    {
        foreach (var layer in RequiredLayers)
            EnsureLayer(layer);

        Debug.Log("<b>[Haxball]</b> Layer richiesti creati/già presenti ✅");
        ValidateSetup(); // subito una validazione
    }

    // COPIA 2: applica collision matrix
    [MenuItem("Haxball/2) Apply Layer Collision Matrix")]
    public static void ApplyLayerCollisionMatrix()
    {
        // Helper locale
        void Set(string a, string b, bool shouldCollide)
        {
            int la = LayerMask.NameToLayer(a);
            int lb = LayerMask.NameToLayer(b);

            if (la < 0 || lb < 0)
            {
                Debug.LogError($"<b>[Haxball]</b> Impossibile settare collisione {a} - {b}: layer mancante.");
                return;
            }

            Physics2D.IgnoreLayerCollision(la, lb, !shouldCollide);
        }

        // --- MATRIX ---

        // Player con la palla (collider Player)
        // In questa configurazione usiamo la logica manuale (HB_Ball.ContactFromPlayer),
        // quindi EVITIAMO collisioni fisiche dirette tra Players e Ball_Player per prevenire "magnetismo".
        Set("Players", "Ball_Player", false);

        // Player con la palla (collider muri) -> NO
        Set("Players", "Ball_Wall", false);

        // Player con i propri muri
        Set("Players", "WallsPlayer", true);

        // Player con i muri della palla -> NO
        Set("Players", "WallsBall", false);

        // Palla (collider muri) con muri bouncy
        Set("Ball_Wall", "WallsBall", true);

        // Palla (collider muri) con muri player -> NO
        Set("Ball_Wall", "WallsPlayer", false);

        // Palla (collider player) con muri bouncy -> NO
        Set("Ball_Player", "WallsBall", false);

        // Palla (collider player) con muri player -> normalmente NO,
        // perché usiamo solo i muri bouncy per la palla.
        Set("Ball_Player", "WallsPlayer", false);

        // I due collider della palla NON devono interagire tra loro
        Set("Ball_Player", "Ball_Wall", false);

        Debug.Log("<b>[Haxball]</b> Layer Collision Matrix applicata ✅");
        ValidateSetup(); // controlliamo subito lo stato
    }

    // COPIA 3: solo validazione/debug, non modifica nulla
    [MenuItem("Haxball/3) Validate & Debug Setup")]
    public static void ValidateSetupMenu()
    {
        ValidateSetup();
    }

    // ---------------- VALIDAZIONE ----------------

    static void ValidateSetup()
    {
        Debug.Log("──────────── <b>[Haxball] VALIDAZIONE LAYERS</b> ────────────");

        // 1) Verifica esistenza + index dei layer
        foreach (var name in RequiredLayers)
        {
            int index = LayerMask.NameToLayer(name);
            if (index < 0)
            {
                Debug.LogError($"<color=red>[Layer]</color> '{name}' <b>NON esiste</b> ❌");
            }
            else
            {
                Debug.Log($"<color=green>[Layer]</color> '{name}' esiste (index {index}) ✅");
            }
        }

        // 2) Verifica combinazioni di collisione importanti
        Debug.Log("──────────── <b>[Haxball] VALIDAZIONE COLLISIONI</b> ────────────");

        void Check(string a, string b, bool shouldCollide)
        {
            int la = LayerMask.NameToLayer(a);
            int lb = LayerMask.NameToLayer(b);
            if (la < 0 || lb < 0)
            {
                Debug.LogWarning($"[Collision] {a} - {b}: impossibile verificare (layer mancante).");
                return;
            }

            bool ignored = Physics2D.GetIgnoreLayerCollision(la, lb);
            bool collides = !ignored;

            string status = collides == shouldCollide ? "OK ✅" : "SBAGLIATO ❌";
            string color = collides == shouldCollide ? "green" : "red";

            Debug.Log($"<color={color}>[Collision]</color> {a} ↔ {b} → " +
                      $"atteso: {(shouldCollide ? "COLLIDE" : "NO")} / attuale: {(collides ? "COLLIDE" : "NO")} → {status}");
        }

        // Coppie critiche
        // In questa configurazione usiamo la logica manuale (HB_Ball.ContactFromPlayer)
        // quindi non vogliamo collisione fisica tra Players e Ball_Player.
        Check("Players", "Ball_Player", false);
        Check("Players", "Ball_Wall", false);
        Check("Players", "WallsPlayer", true);
        Check("Players", "WallsBall", false);

        Check("Ball_Wall", "WallsBall", true);
        Check("Ball_Wall", "WallsPlayer", false);

        Check("Ball_Player", "WallsBall", false);
        Check("Ball_Player", "WallsPlayer", false);

        Check("Ball_Player", "Ball_Wall", false);

        Debug.Log("──────────── <b>[Haxball] VALIDAZIONE COMPLETATA</b> ────────────");
    }

    // ---------------- CREAZIONE LAYER ----------------

    static void EnsureLayer(string layerName)
    {
        var tagManager = new SerializedObject(
            AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]
        );
        var layersProp = tagManager.FindProperty("layers");

        // esiste già?
        bool exists = Enumerable.Range(8, 24)
            .Any(i => layersProp.GetArrayElementAtIndex(i).stringValue == layerName);
        if (exists) return;

        // trova uno slot vuoto
        for (int i = 8; i < 32; i++)
        {
            var sp = layersProp.GetArrayElementAtIndex(i);
            if (string.IsNullOrEmpty(sp.stringValue))
            {
                sp.stringValue = layerName;
                tagManager.ApplyModifiedProperties();
                AssetDatabase.SaveAssets();
                Debug.Log($"<b>[Haxball]</b> Creato layer '{layerName}' (index {i}).");
                return;
            }
        }

        Debug.LogError($"<b>[Haxball]</b> Nessuno slot layer libero per '{layerName}' ❌");
    }
}
#endif
