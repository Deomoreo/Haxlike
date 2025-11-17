using Mirror;
using UnityEngine;

public class QuickStartHUD : MonoBehaviour
{
    public string address = "localhost";

    void OnGUI()
    {
        GUILayout.BeginArea(new Rect(10, 10, 220, 150), GUI.skin.box);

        if (!NetworkClient.isConnected && !NetworkServer.active)
        {
            GUILayout.Label("Address: " + address);

            if (GUILayout.Button("Host (Server + Client)"))
            {
                var nm = NetworkManager.singleton;
                nm.networkAddress = address;
                nm.StartHost();
            }

            if (GUILayout.Button("Client"))
            {
                var nm = NetworkManager.singleton;
                nm.networkAddress = address;
                nm.StartClient();
            }

            if (GUILayout.Button("Server Only"))
            {
                NetworkManager.singleton.StartServer();
            }
        }
        else
        {
            if (NetworkServer.active) GUILayout.Label("Server active");
            if (NetworkClient.isConnected) GUILayout.Label("Client connected");

            if (GUILayout.Button("Stop"))
            {
                if (NetworkServer.active && NetworkClient.isConnected) NetworkManager.singleton.StopHost();
                else if (NetworkServer.active) NetworkManager.singleton.StopServer();
                else if (NetworkClient.isConnected) NetworkManager.singleton.StopClient();
            }
        }

        GUILayout.EndArea();
    }
}
