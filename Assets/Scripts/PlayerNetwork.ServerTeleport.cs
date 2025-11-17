using System.Reflection;
using Mirror;
using UnityEngine;

public partial class PlayerNetwork : NetworkBehaviour
{
    /// <summary>
    /// Teletrasporta server-side:
    /// - tenta NetworkTransform.ServerTeleport se disponibile
    /// - altrimenti setta posizione e azzera le velocità (NetworkTransform poi sincronizza)
    /// </summary>
    [Server]
    public void ServerTeleportTo(Vector2 pos)
    {
        if (!NetworkServer.active) return;

        var rb = GetComponent<Rigidbody2D>();
        if (rb)
        {
            rb.velocity = Vector2.zero;
            rb.angularVelocity = 0f;
        }

        var nt = GetComponent<NetworkTransformUnreliable>();
        if (TryServerTeleport(nt, (Vector3)pos))
            return;

        // Fallback: posizione diretta; NT la manderà ai client al prossimo tick
        transform.position = pos;
    }

    static bool TryServerTeleport(NetworkTransformUnreliable nt, Vector3 pos)
    {
        if (!nt) return false;

        // Alcune versioni di Mirror espongono ServerTeleport (public o non-public)
        var mi = nt.GetType().GetMethod("ServerTeleport",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (mi != null)
        {
            mi.Invoke(nt, new object[] { pos, Quaternion.identity });
            return true;
        }
        return false;
    }
}
