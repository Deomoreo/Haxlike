using Mirror;
using UnityEngine;

/// <summary>
/// - Spawna palla al centro
/// - Tiene punteggio
/// - Al goal fa KICKOFF: teletrasporta TUTTI i player sugli spawn del proprio team
/// - F5 (server) per forzare kickoff
/// </summary>
public class SimpleGameManager : NetworkBehaviour
{
    [Header("Prefabs & Refs")]
    public GameObject ballPrefab;
    public Transform spawnBall;

    [Header("Kickoff spawn settings")]
    public float playerSpawnJitter = 0.35f;
    public float antiOverlapRadius = 0.7f;
    public int antiOverlapMaxTries = 6;

    [Header("Score")]
    [SyncVar] public int scoreTeam0;
    [SyncVar] public int scoreTeam1;

    GameObject liveBall;
    HaxlikeNetworkManager nm;

    public override void OnStartServer()
    {
        base.OnStartServer();
        nm = (HaxlikeNetworkManager)NetworkManager.singleton;

        if (!ballPrefab) { Debug.LogError("[GM] ballPrefab non assegnato!"); return; }
        if (!spawnBall) Debug.LogWarning("[GM] spawnBall non assegnato: uso Vector3.zero");

        ServerResetKickoff();
    }

    [ServerCallback]
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F5))
            ServerResetKickoff();
    }

    [Server]
    public void ServerOnGoal(int teamScored)
    {
        if (teamScored == 0) scoreTeam0++;
        else scoreTeam1++;
        ServerResetKickoff();
    }

    [Server]
    void ServerResetKickoff()
    {
        // respawn palla
        if (liveBall) NetworkServer.Destroy(liveBall);
        Vector3 ballPos = spawnBall ? spawnBall.position : Vector3.zero;
        liveBall = Instantiate(ballPrefab, ballPos, Quaternion.identity);
        NetworkServer.Spawn(liveBall);

        // riposiziona i player per team (teleport hard)
        var players = FindObjectsOfType<PlayerTeam>();
        int idx0 = 0, idx1 = 0;

        foreach (var pt in players)
        {
            if (!pt || !pt.transform) continue;

            var list = (pt.team == 0) ? nm.spawnPointsTeam0 : nm.spawnPointsTeam1;
            if (list == null || list.Count == 0)
            {
                Debug.LogWarning($"[GM] Nessuno spawn configurato per team {pt.team}");
                continue;
            }

            int idx = (pt.team == 0) ? (idx0++ % list.Count) : (idx1++ % list.Count);
            Vector2 basePos = list[idx].position;

            // jitter + anti-overlap
            Vector2 finalPos = basePos + Random.insideUnitCircle * playerSpawnJitter;
            int tries = 0;
            while (Physics2D.OverlapCircle(finalPos, antiOverlapRadius, ~0) && tries++ < antiOverlapMaxTries)
                finalPos = basePos + Random.insideUnitCircle * playerSpawnJitter;

            var pn = pt.GetComponent<PlayerNetwork>();
            if (pn) pn.ServerTeleportTo(finalPos);
            else pt.transform.position = finalPos;
        }
    }
}
