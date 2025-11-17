using System.Collections.Generic;
using UnityEngine;

public class BallContactDebug : MonoBehaviour
{
    class TouchInfo
    {
        public float lastTouchTime;
    }

    Dictionary<PlayerKick, TouchInfo> touchMap = new Dictionary<PlayerKick, TouchInfo>();

    void OnCollisionStay2D(Collision2D collision)
    {
        var pk = collision.collider.GetComponentInParent<PlayerKick>();
        if (pk != null)
        {
            if (!touchMap.ContainsKey(pk))
                touchMap[pk] = new TouchInfo();
            touchMap[pk].lastTouchTime = Time.time;
        }
    }

    public bool IsRecentlyTouching(PlayerKick who, float grace = 0.1f)
    {
        if (touchMap.TryGetValue(who, out var info))
            return (Time.time - info.lastTouchTime) <= grace;
        return false;
    }
    // tieni una lista di giocatori attualmente a contatto con la palla
    private readonly HashSet<PlayerKick> touchingPlayers = new HashSet<PlayerKick>();

    void OnCollisionEnter2D(Collision2D collision)
    {
        var pk = collision.collider.GetComponentInParent<PlayerKick>();
        if (pk != null && !touchingPlayers.Contains(pk))
            touchingPlayers.Add(pk);
    }

    void OnCollisionExit2D(Collision2D collision)
    {
        var pk = collision.collider.GetComponentInParent<PlayerKick>();
        if (pk != null)
            touchingPlayers.Remove(pk);
    }

    // funzione server-safe per chiedere "sto toccando?"
    public bool IsTouching(PlayerKick who)
    {
        return touchingPlayers.Contains(who);
    }
}
