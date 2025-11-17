using Mirror;
using UnityEngine;
#if UNITY_EDITOR
using ParrelSync;
#endif

public class AutoNetStart : MonoBehaviour
{
    void Start()
    {
        var nm = NetworkManager.singleton;
        nm.networkAddress = "localhost";
#if UNITY_EDITOR
        if (ClonesManager.IsClone()) nm.StartClient();
        else nm.StartHost();
#else
        nm.StartClient(); // di default se lanci una build
#endif
    }
}
