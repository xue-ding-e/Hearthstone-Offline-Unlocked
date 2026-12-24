"""Compile the native card lookup and transport mapping with a client definition stub."""
from pathlib import Path
import re
import sys

plugin = Path(__file__).resolve().parents[2] / "plugin"


def method(file, signature):
    return re.search(r"^    " + re.escape(signature) + r"\n    \{.*?^    }",
                     (plugin / file).read_text(), re.M | re.S).group()


Path(sys.argv[1]).write_text(
    "using System;\n"
    "internal static class NativeMatch {\n"
    + method("NativeMatch.cs", "internal static string TransportCardId(string cardId)") + "\n}\n"
    "internal static class ClientBridge {\n"
    + method("ClientBridge.cs", "internal static bool ClientKnowsCard(string cardId)") + "\n}\n",
    encoding="utf-8",
)
