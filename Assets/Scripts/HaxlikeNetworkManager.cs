using System.Collections.Generic;
using Mirror;
using UnityEngine;

public class HaxlikeNetworkManager : NetworkManager
{
    [Header("Spawn points per team")]
    public List<Transform> spawnPointsTeam0 = new(); // sinistra
    public List<Transform> spawnPointsTeam1 = new(); // destra

    int count0, count1;

    public override void OnServerAddPlayer(NetworkConnectionToClient conn)
    {
        int team = (numPlayers % 2 == 0) ? 0 : 1;

        var list = (team == 0) ? spawnPointsTeam0 : spawnPointsTeam1;
        Transform sp = list != null && list.Count > 0
            ? list[(team == 0 ? count0++ : count1++) % Mathf.Max(1, list.Count)]
            : null;

        Vector2 pos = sp ? (Vector2)sp.position : Vector2.zero;

        // anti-overlap
        const float r = 0.7f;
        const int maxTries = 6;
        int tries = 0;
        while (Physics2D.OverlapCircle(pos, r, ~0) && tries++ < maxTries)
            pos += Random.insideUnitCircle * 0.8f;

        var player = Instantiate(playerPrefab, pos, Quaternion.identity);
        var pt = player.GetComponent<PlayerTeam>();
        if (pt) pt.team = team;

        NetworkServer.AddPlayerForConnection(conn, player);
    }
}
