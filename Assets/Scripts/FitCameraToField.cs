using UnityEngine;

// Metti questo su Main Camera (Orthographic)
[RequireComponent(typeof(Camera))]
public class FitCameraToField : MonoBehaviour
{
    public SpriteRenderer fieldSprite;   // assegna lo sprite del campo
    [Range(0f, 0.5f)] public float paddingPercent = 0.06f; // bordo extra

    Camera cam;
    float lastAspect = -1f;

    void Awake() { cam = GetComponent<Camera>(); cam.orthographic = true; }

    void LateUpdate()
    {
        if (fieldSprite == null) return;

        float aspect = (float)Screen.width / Screen.height;
        if (Mathf.Abs(aspect - lastAspect) < 0.001f) return; // ricalcola solo quando cambia

        Bounds b = fieldSprite.bounds;
        float padX = b.size.x * paddingPercent;
        float padY = b.size.y * paddingPercent;
        float targetWidth = b.size.x + padX * 2f;
        float targetHeight = b.size.y + padY * 2f;

        // orthographicSize = metà dell’altezza visibile
        float sizeByHeight = targetHeight * 0.5f;
        float sizeByWidth = targetWidth / (2f * aspect);
        cam.orthographicSize = Mathf.Max(sizeByHeight, sizeByWidth);

        // centra
        cam.transform.position = new Vector3(b.center.x, b.center.y, cam.transform.position.z);

        lastAspect = aspect;
    }
}
