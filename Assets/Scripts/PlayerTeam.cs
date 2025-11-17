using Mirror;
public class PlayerTeam : NetworkBehaviour
{
    [SyncVar] public int team; // 0 = sinistra, 1 = destra
}
