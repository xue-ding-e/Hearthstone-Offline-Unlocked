"""Compile the production board geometry reader against test Unity boundaries."""
from pathlib import Path
import sys

source = Path(__file__).parents[2] / "plugin/NativeBoardCorners.cs"
text = source.read_text(encoding="utf-8")
start = text.index("    private sealed class BoardScene")
end = text.index("\n#if !SOLOSTONE_RELEASE", start)
Path(sys.argv[1]).write_text(
    "using Corner = BoardCornerLists.Corner;\n"
    "using Node = BoardCornerLists.Node;\n"
    "using UnityEngine;\n"
    "internal static partial class BoardSceneTests\n{\n"
    + text[start:end] + "\n}\n",
    encoding="utf-8",
)
