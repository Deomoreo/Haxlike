using Mirror;
using UnityEngine;

public class GoalZone : NetworkBehaviour
{
    public int teamScored = 0; // 0 = segna Team0, 1 = segna Team1
    public string ballTag = "Ball";

    void OnTriggerEnter2D(Collider2D other)
    {
        if (!isServer) return;
        if (!other.CompareTag(ballTag)) return;

        var gm = FindObjectOfType<SimpleGameManager>();
        if (gm) gm.ServerOnGoal(teamScored);
    }
}
