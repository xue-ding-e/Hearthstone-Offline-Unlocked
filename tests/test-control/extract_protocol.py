"""Compile production request validation without the socket/UI implementation."""
from pathlib import Path
import sys

source = (Path(__file__).resolve().parents[2] / "plugin/TestControlProtocol.cs").read_text(encoding='utf-8')
request = source[:source.index("internal sealed class ControlLines")]
operation = source[source.index("internal sealed class ControlOperation"):source.index("internal sealed class ControlLedger")]
Path(sys.argv[1]).write_text(request + operation, encoding='utf-8')
