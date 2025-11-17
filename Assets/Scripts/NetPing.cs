using Mirror;
using UnityEngine;

public class NetPing : NetworkBehaviour
{
    void Update()
    {
        if (!isLocalPlayer) return;
        if (Input.GetKeyDown(KeyCode.K)) CmdPing();
    }

    [Command]
    void CmdPing()
    {
        Debug.Log($"[Server] CmdPing OK from netId={netIdentity.netId}");
    }
}
