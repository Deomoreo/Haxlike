using Mirror;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(NetworkIdentity))]
public class PlayerBallCollisionDamping : NetworkBehaviour
{
    [Header("Layers")]
    public string ballPlayerLayerName = "Ball_Player";

    [Header("Damping")]
    [Range(0f, 1f)] public float recoilCancelFactor = 0.75f; // alza per meno rinculo
    public float maxCounterImpulse = 4.0f;

    Rigidbody2D rb;
    int ballPlayerLayer;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        ballPlayerLayer = LayerMask.NameToLayer(ballPlayerLayerName);
    }

    [ServerCallback] void OnCollisionEnter2D(Collision2D c) => TryDampen(c);
    [ServerCallback] void OnCollisionStay2D(Collision2D c) => TryDampen(c);

    void TryDampen(Collision2D c)
    {
        if (ballPlayerLayer < 0) return;
        if (c.collider.gameObject.layer != ballPlayerLayer) return;

        var ct = c.GetContact(0);
        Vector2 n = ct.normal; // dal collider palla→player
        float vRelN = Vector2.Dot(c.relativeVelocity, n);
        if (vRelN < -0.01f)
        {
            float desired = Mathf.Min(maxCounterImpulse, Mathf.Abs(vRelN) * recoilCancelFactor);
            rb.AddForce(-n * desired, ForceMode2D.Impulse);
        }
    }
}
