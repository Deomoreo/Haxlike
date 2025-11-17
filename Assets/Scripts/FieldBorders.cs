using UnityEngine;

public class FieldBorders : MonoBehaviour
{
    [Header("Field (Sprite con i bounds del campo visivo)")]
    public SpriteRenderer fieldSprite;

    [Header("Prefabs")]
    public GameObject wallPrefabBall;    // layer = WallsBall, materiale bouncy
    public GameObject wallPrefabPlayer;  // layer = WallsPlayer, materiale non bouncy

    [Header("Insets / Overshoot")]
    [Tooltip("Rientro per i muri della palla (inner box): più alto → campo palla più piccolo.")]
    public float insetBall = 0.60f;

    [Tooltip("Rientro per i muri del player (outer box): più basso → campo player più largo.")]
    public float insetPlayer = 0.30f;

    [Tooltip("Quanto i muri del player possono sforare fuori dal campo visivo.")]
    public float playerOvershootOut = 0.20f;

    [Tooltip("Spessore dei muri (in Unity units).")]
    public float wallThickness = 0.50f;

    [Header("Debug")]
    public bool autoRebuildOnPlay = false;

    // Per debug visuale
    private Rect _rectBall;
    private Rect _rectPlayer;
    private bool _rectsValid = false;

    void Start()
    {
        if (autoRebuildOnPlay)
        {
            BuildDualWalls();
        }
        else
        {
            // anche solo calcolo bounds per GIZMO
            ComputeRects();
        }
    }

    // Puoi richiamarlo da context menu nell'inspector
    [ContextMenu("Build Dual Walls NOW")]
    public void BuildDualWalls()
    {
        try
        {
            if (!fieldSprite)
            {
                Debug.LogError("[FieldBorders] fieldSprite non assegnato ❌");
                return;
            }
            if (!wallPrefabBall || !wallPrefabPlayer)
            {
                Debug.LogError("[FieldBorders] wallPrefabBall o wallPrefabPlayer non assegnati ❌");
                return;
            }

            ComputeRects();
            if (!_rectsValid)
                return;

            // Cancella vecchi muri in modo sicuro
            var toDelete = new System.Collections.Generic.List<GameObject>();
            foreach (Transform child in transform)
                toDelete.Add(child.gameObject);
            for (int i = 0; i < toDelete.Count; i++)
                DestroyImmediate(toDelete[i]);

            // Crea due root: uno per palla, uno per player
            var rootBall = new GameObject("Walls_Ball");
            rootBall.transform.SetParent(transform, false);
            var rootPlayer = new GameObject("Walls_Player");
            rootPlayer.transform.SetParent(transform, false);

            // Costruisci box
            BuildBox(rootBall, wallPrefabBall, _rectBall, wallThickness, "[BALL]");
            BuildBox(rootPlayer, wallPrefabPlayer, _rectPlayer, wallThickness, "[PLAYER]");

            Debug.Log("[FieldBorders] Costruiti muri. " +
                      $"RectBall={_rectBall}, RectPlayer={_rectPlayer} ✅");
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[FieldBorders] BuildDualWalls: eccezione gestita → {ex.Message}\n{ex.StackTrace}");
        }
    }

    // Calcola solo i due rettangoli in base allo sprite + parametri
    private void ComputeRects()
    {
        try
        {
            if (!fieldSprite || !fieldSprite.sprite)
            {
                _rectsValid = false;
                return;
            }

            Bounds b = fieldSprite.bounds;

            // Se lo sprite è minuscolo rispetto agli inset, normalizziamo garantendo spessore minimo
            const float epsilon = 1e-3f;

            // Rettangolo PLAYER (outer)
            float leftP = b.min.x + insetPlayer - playerOvershootOut;
            float rightP = b.max.x - insetPlayer + playerOvershootOut;
            float bottomP = b.min.y + insetPlayer - playerOvershootOut;
            float topP = b.max.y - insetPlayer + playerOvershootOut;

            if (rightP - leftP < epsilon)
            {
                float mid = (leftP + rightP) * 0.5f;
                leftP = mid - epsilon * 0.5f;
                rightP = mid + epsilon * 0.5f;
            }
            if (topP - bottomP < epsilon)
            {
                float mid = (topP + bottomP) * 0.5f;
                bottomP = mid - epsilon * 0.5f;
                topP = mid + epsilon * 0.5f;
            }

            _rectPlayer = Rect.MinMaxRect(Mathf.Min(leftP, rightP), Mathf.Min(bottomP, topP),
                                          Mathf.Max(leftP, rightP), Mathf.Max(bottomP, topP));

            // Rettangolo BALL (inner)
            float leftB = b.min.x + insetBall;
            float rightB = b.max.x - insetBall;
            float bottomB = b.min.y + insetBall;
            float topB = b.max.y - insetBall;

            if (rightB - leftB < epsilon)
            {
                float mid = (leftB + rightB) * 0.5f;
                leftB = mid - epsilon * 0.5f;
                rightB = mid + epsilon * 0.5f;
            }
            if (topB - bottomB < epsilon)
            {
                float mid = (topB + bottomB) * 0.5f;
                bottomB = mid - epsilon * 0.5f;
                topB = mid + epsilon * 0.5f;
            }

            _rectBall = Rect.MinMaxRect(Mathf.Min(leftB, rightB), Mathf.Min(bottomB, topB),
                                        Mathf.Max(leftB, rightB), Mathf.Max(bottomB, topB));

            _rectsValid = true;

            Debug.Log("[FieldBorders] ComputeRects → " +
                      $"RectBall={_rectBall}, RectPlayer={_rectPlayer}");
        }
        catch (System.Exception ex)
        {
            _rectsValid = false;
            Debug.LogWarning($"[FieldBorders] ComputeRects: eccezione gestita → {ex.Message}\n{ex.StackTrace}");
        }
    }

    // Crea i 4 muri attorno al rettangolo
    private void BuildBox(GameObject root, GameObject prefab, Rect rect, float thick, string debugTag)
    {
        // normalizza il rettangolo e garantisci dimensioni positive
        float L = Mathf.Min(rect.xMin, rect.xMax);
        float R = Mathf.Max(rect.xMin, rect.xMax);
        float B = Mathf.Min(rect.yMin, rect.yMax);
        float T = Mathf.Max(rect.yMin, rect.yMax);

        float width = Mathf.Max(R - L, 1e-3f);
        float height = Mathf.Max(T - B, 1e-3f);
        float halfT = thick * 0.5f;

        void Make(Vector2 pos, Vector2 size, string name)
        {
            var go = Instantiate(prefab, root.transform);
            go.name = $"{debugTag} {name}";
            go.transform.position = pos;

            // Ensure a collider exists and set its size in a safe way
            BoxCollider2D col = null;
            try { col = go.GetComponent<BoxCollider2D>(); } catch { col = null; }
            if (col == null)
            {
                try { col = go.AddComponent<BoxCollider2D>(); } catch (System.Exception addEx) { Debug.LogWarning($"[FieldBorders] Impossibile aggiungere BoxCollider2D a '{go.name}': {addEx.Message}"); }
            }
            if (col != null)
            {
                try { col.size = new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y)); }
                catch (System.Exception szEx) { Debug.LogWarning($"[FieldBorders] Collider size set fallito su '{go.name}': {szEx.Message}"); }
            }

            Debug.Log($"[FieldBorders] {debugTag} {name} → pos={pos}, size={(col!=null?col.size:size)}");
        }

        // TOP
        Make(new Vector2((L + R) * 0.5f, T + halfT), new Vector2(width, thick), "Top");
        // BOTTOM
        Make(new Vector2((L + R) * 0.5f, B - halfT), new Vector2(width, thick), "Bottom");
        // LEFT
        Make(new Vector2(L - halfT, (B + T) * 0.5f), new Vector2(thick, height), "Left");
        // RIGHT
        Make(new Vector2(R + halfT, (B + T) * 0.5f), new Vector2(thick, height), "Right");
    }

    // Debug visuale in Scene View
    private void OnDrawGizmos()
    {
        if (!fieldSprite) return;
        ComputeRects(); // ricomputa anche in editor

        if (!_rectsValid) return;

        // Player box (verde)
        Gizmos.color = Color.green;
        DrawRectGizmo(_rectPlayer);

        // Ball box (ciano)
        Gizmos.color = Color.cyan;
        DrawRectGizmo(_rectBall);
    }

    private void DrawRectGizmo(Rect r)
    {
        Vector3 p1 = new Vector3(r.xMin, r.yMin, 0f);
        Vector3 p2 = new Vector3(r.xMax, r.yMin, 0f);
        Vector3 p3 = new Vector3(r.xMax, r.yMax, 0f);
        Vector3 p4 = new Vector3(r.xMin, r.yMax, 0f);

        Gizmos.DrawLine(p1, p2);
        Gizmos.DrawLine(p2, p3);
        Gizmos.DrawLine(p3, p4);
        Gizmos.DrawLine(p4, p1);
    }
}
