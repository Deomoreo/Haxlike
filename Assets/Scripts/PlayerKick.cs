using UnityEngine;
using Mirror;

[RequireComponent(typeof(NetworkIdentity))]
[DisallowMultipleComponent]
public class PlayerKick : NetworkBehaviour
{
    [Header("Contact")]
    [SerializeField] private float contactRadius = 0.52f;
    [SerializeField] private float playerRadius = 0.30f;
    [SerializeField] private float ballRadius = 0.24f;
    [SerializeField] private float separationEpsilon = 0.002f;

    [Header("Kick")]
    [SerializeField] private float kickImpulse = 18f;
    [SerializeField] private bool useRateLimit = true;
    [SerializeField] private float kicksPerSecond = 10f;
    [SerializeField] private float depthBoost = 0.20f; // impulso extra se la palla è “profonda”

    [Header("Optional")]
    [SerializeField] private float playerStabilizeImpulse = 0f; // micro impulso opposto per stabilizzare
    [SerializeField] private Transform kickRing;                 // assegnalo in inspector (cerchio/mesh)

    private Rigidbody2D rb;
    private LayerMask ballMask;
    private double nextKickTimeServer;

    // hold solo per eventuale slow/UX, NON auto-kick
    private bool isHolding;
    private bool requireHoldReleaseServer;

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        int lp = LayerMask.NameToLayer("Ball_Player");
        ballMask = 1 << lp;
    }

    void Update()
    {
        if (!isLocalPlayer) return;

        // hold (opzionale, non spara kick)
        bool hold = Input.GetKey(KeyCode.Space) || Input.GetMouseButton(0);
        if (hold != isHolding)
        {
            isHolding = hold;
            CmdSetHold(isHolding);
        }

        // kick SOLO su press → niente sensazione “charge”
        if (Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0))
            CmdTryKick();
    }

    [Command]
    void CmdSetHold(bool hold)
    {
        if (requireHoldReleaseServer && hold) return;
        isHolding = hold;
    }

    [Command]
    void CmdTryKick()
    {
        TryKickServerLogic();
    }

    // niente auto-kick in FixedUpdate: togliamo la sensazione di carica
    // [ServerCallback] void FixedUpdate() {}

    [Server]
    void TryKickServerLogic()
    {
        if (useRateLimit && NetworkTime.time < nextKickTimeServer) return;

        var hit = Physics2D.OverlapCircle(transform.position, contactRadius, ballMask);
        if (!hit) return;

        var ball = hit.GetComponentInParent<BallServer>();
        if (!ball) return;

        Vector2 toBall = (Vector2)hit.transform.position - (Vector2)transform.position;
        float dist = toBall.magnitude;
        if (dist < 1e-6f) return;

        Vector2 dir = toBall / dist;

        // impulso dinamico (leggero)
        float inner = Mathf.Clamp01(Mathf.InverseLerp(contactRadius, playerRadius + ballRadius, dist));
        float impulse = kickImpulse * (1f + depthBoost * inner);

        ball.KickContact(dir, impulse, netIdentity);

        float sumR = Mathf.Max(0f, playerRadius) + Mathf.Max(0f, ballRadius);
        ball.ServerProjectOutSoft((Vector2)transform.position, dir, sumR, separationEpsilon);

        if (playerStabilizeImpulse > 0f && rb)
            rb.AddForce(-dir * playerStabilizeImpulse, ForceMode2D.Impulse);

        // effetto visivo
        RpcPulseRing();

        // UX hold: per riattivare l’hold devi rilasciare
        if (isHolding)
        {
            isHolding = false;
            requireHoldReleaseServer = true;
            TargetClientRequireHoldRelease(connectionToClient);
        }

        if (useRateLimit)
            nextKickTimeServer = NetworkTime.time + (1f / Mathf.Max(1f, kicksPerSecond));
    }

    [TargetRpc]
    void TargetClientRequireHoldRelease(NetworkConnectionToClient target)
    {
        requireHoldReleaseServer = true;
    }

    void LateUpdate()
    {
        if (!isLocalPlayer) return;
        if (requireHoldReleaseServer && !(Input.GetKey(KeyCode.Space) || Input.GetMouseButton(0)))
            CmdClearHoldLock();
    }

    [Command] void CmdClearHoldLock() { requireHoldReleaseServer = false; }

    [ClientRpc]
    void RpcPulseRing()
    {
        if (!kickRing) return;
        StopAllCoroutines();
        StartCoroutine(PulseRoutine());
    }

    System.Collections.IEnumerator PulseRoutine()
    {
        if (!kickRing) yield break;
        var t = 0f;
        var start = Vector3.one * 0.6f;
        var end = Vector3.one * 1.6f;
        kickRing.localScale = start;
        kickRing.gameObject.SetActive(true);

        while (t < 0.18f)
        {
            t += Time.deltaTime;
            float k = t / 0.18f;
            kickRing.localScale = Vector3.Lerp(start, end, k);
            yield return null;
        }
        kickRing.gameObject.SetActive(false);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, contactRadius);
    }
}
