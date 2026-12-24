"""Compile production Arena transport/DTO code against isolated client boundaries."""
from pathlib import Path
import re
import sys

arena = Path(__file__).resolve().parents[2] / "plugin/arena"
source = (arena / "NativeArena.cs").read_text()
# Harmony installation, scene bootstrap and home callbacks are pinned against the real client separately.
start = source.index("    internal static void Initialize(")
end = source.index("    private static ArenaView Read()", start)
source = source[:start] + source[end:]
start = source.index("    private static bool HomeButton(")
end = source.index("    internal static void Update()", start)
source = source[:start] + source[end:]
source = source.replace("    private static DraftManager loggedIn;\n", "")
source = re.sub(r"^using (BepInEx.Logging|HarmonyLib|Hearthstone.UI|PegasusShared|PegasusUtil|UnityEngine);\n", "", source, flags=re.M)
source = source.replace("Hearthstone.UI.Widget", "Widget")
# Progression has the real LocalProfile and can exercise the production presentation.
presentation = (arena / "NativeArenaPresentation.cs").read_text()
guards = presentation[presentation.index("    private static readonly HashSet<string> partsLogged"):
                      presentation.index("    private static void HideOwnPart(")]
headlines = presentation[presentation.index("    // UberText lives"):
                         presentation.index("    private static bool NamedFor(")]
start = presentation.index("    private static bool LandingRatings(")
end = presentation.index("\n}\n", start)
load = (arena / "NativeArenaLoad.cs").read_text()
path_of = load[load.index("    private static string PathOf("):load.index("    private static bool Alive(")]
source = source.rstrip().removesuffix("}") + "#if ENGINE_SOURCE\n" + guards + headlines + presentation[start:end] + "\n" + path_of + "#endif\n}\n"
source += "\n#if ENGINE_SOURCE\n" + (arena / "NativeArenaMatch.cs").read_text() + "\n#endif\n"
Path(sys.argv[1]).write_text("namespace NativeArenaBoundary {\nusing PegasusShared;\nusing PegasusUtil;\n" + source + "\n}\n")
