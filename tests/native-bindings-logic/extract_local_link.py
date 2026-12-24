"""Compile the game-server connection hooks from ClientBridge against a boundary stub (#185)."""
from pathlib import Path
import sys

source = Path(__file__).parents[2] / "plugin/ClientBridge.cs"
text = source.read_text(encoding="utf-8")
start = text.index("    private static bool Connected(ref bool __result)")
end = text.index("    private static bool DropSend(", start)
Path(sys.argv[1]).write_text(
    "namespace ClientLinkBoundary {\n"
    "internal static partial class ClientLinkTests {\n"
    + text[start:end] + "\n"
    "}\n"
    # The pinned client's own enum (Assembly-CSharp Network+DisconnectReason), member for member, so the
    # boundary tests can only spell reasons that exist: there is no Idle or Timeout member to hide behind.
    "internal static class Network { internal enum DisconnectReason {\n"
    "Unload, GameState_Restart, EndGameScreen, GameState_Reconnect, DALA_Tavern, ULDA_Dungeon, ULDA_Tavern,\n"
    "TB_BaconShop_Tutorial, TB_RoadToNR_Tavern, Network_Unreachable, DisconnectAfterFailedPings, GameCanceled, LeaveSpectator } }\n"
    "}\n",
    encoding="utf-8",
)
