"""Exercise production Handheld UI / save-picker code with isolated native boundaries."""
from pathlib import Path
import re
import sys

layout = (Path(__file__).parents[2] / "plugin/DeckLayout.cs").read_text()
placement_selection = re.search(r"^                DeckRect\[\] row = DeckMulliganGeometry.Cards.*?(?=^                Apply\(\);)", layout, re.M | re.S)
if placement_selection is None:
    raise ValueError("Missing production mulligan placement selection")
profiles = (Path(__file__).parents[2] / "plugin/NativeProfileSelector.cs").read_text()
profile_members = []
for name in ("Build", "ConfigureMeta", "QueueTooltipTrace", "SampleTooltipTrace", "ArrangePaceRow", "ArrangeDifficultyRow", "CenterPaceRows", "PlacePaceText", "TextHeight", "ArrangePaceNote", "StackPaceRows", "SamplePaceCheck", "Corners"):
    method = re.search(r"^    (?:private|internal) (?:static )?(?:void|float|IEnumerable<Vector3>) " + name + r"\([^)]*\)\n    \{.*?^    }", profiles, re.M | re.S)
    if method is None:
        raise ValueError("Missing production profile menu method: " + name)
    profile_members.append(method.group())
pace_row = re.search(r"^    private GameObject ChoiceRow\(.*?^    }", profiles, re.M | re.S).group()
pace_layout = re.search(r"        beforeLayout.Add\(\(\) => \{.*?        }\);", pace_row, re.S).group()
profile_members.append("private void AddPaceLayout(GameObject wrapper, Mesh mesh, float localUnit, float localWidth, "
    "Component name, Component stats, PegUIElement control, Component glyph, bool kit) {\n"
    "var nameScale = name.transform.localScale; var statsScale = stats == null ? new Vector3(1, 1, 1) : stats.transform.localScale; "
    "var controlScale = control.transform.localScale;\n" + pace_layout + "\n}")
form_kit = (Path(__file__).parents[2] / "plugin/ProfileFormKit.cs").read_text()
rendered_bounds = re.search(r"^    internal static Bounds\? RenderedBounds\(.*?^    }", form_kit, re.M | re.S).group()
Path(sys.argv[1]).write_text(
    "using Matrix4x4 = System.Numerics.Matrix4x4;\nusing Quaternion = System.Numerics.Quaternion;\n"
    + "static partial class DeckLayoutRuntimeHarness { private static void Bind() {\n" + placement_selection.group() + "\n}\n}\n"
    + "static partial class ProfileMenuRuntimeHarness {\nprivate sealed partial class NativeProfileMenu : ButtonListMenu {\n"
    + "\n".join(profile_members) + "\n}\nprivate static partial class ProfileFormKit {\n" + rendered_bounds + "\n}\n}\n")

reader = re.search(r"^    internal static string ReadDifficulty\(.*?^    }", profiles, re.M | re.S).group()
with Path(sys.argv[1]).open("a") as output:
    output.write("\nstatic class DifficultyReadHarness {\n" + reader + "\nprivate static class OfflineGuard { internal static void ValidateProfileFiles(string path) {} }\n}\n")

selection = re.search(r"        Func<bool> choose = \(\) => \{.*?        };", pace_row, re.S).group()
with Path(sys.argv[1]).open("a") as output:
    output.write("\nstatic class DifficultySelectionHarness { internal static readonly List<string> Logs = new();\n"
                 "internal static bool Choose(bool locked, string id, Action select) {\n" + selection + "\nreturn choose(); }\n"
                 "private static class NativeProfileSelector { internal static void Log(string text) => Logs.Add(text); }\n}\n")

buttons = (Path(__file__).parents[2] / "plugin/NativeButtonKit.cs").read_text()
fit = re.search(r"^    internal static FitResult FitOrThrow\(.*?^    }", buttons, re.M | re.S).group()
phone_fit = re.search(r"^    internal static void FitPhonePlank\(.*?^    }", buttons, re.M | re.S).group()
with Path(sys.argv[1]).open("a") as output:
    output.write("\nstatic partial class ButtonFitHarness {\n" + fit + "\n" + phone_fit + "\n}\n")
    placement = re.findall(r"^    (?:private sealed class PhonePlacement|internal static (?:bool PlacePhonePlank|void FaceLabel|Transform UniformParent)\().*?^    }", buttons, re.M | re.S)
    if len(placement) != 4:
        raise ValueError("Missing production Phone plank placement code")
    output.write("\nstatic partial class PhonePlacementHarness {\n" + "\n".join(placement)
                 .replace("Quaternion.identity", "Quaternion.Identity").replace("Matrix4x4.identity", "Matrix4x4.Identity") + "\n}\n")

plugin = Path(__file__).parents[2] / "plugin"
with Path(sys.argv[1]).open("a") as output:
    output.write("\nstatic partial class MatchRuntimeChecks {\n")
    for name, methods in (
        ("ClientBridge", ("RecoverSpecialMatchStart", "ReleaseMatch")),
        ("NativeRunModes", ("IsStarting", "InterruptFight", "GiveUpFight", "ResetFight")),
        ("NativeCoopMode", ("OwnsMatch", "RecoverStartFailure", "UpdateStartRecovery", "Leave")),
        ("NativeMatchTracker", ("Tick",)),
    ):
        source = (plugin / (name + ".cs")).read_text()
        output.write(f"private static partial class {name} {{\n")
        for method in methods:
            declaration = re.search(
                r"^    (?:private|internal) static (?:bool|void) " + method
                + r"\([^\n]*\)(?: =>.*?;|\n    \{.*?^    })", source, re.M | re.S)
            if declaration is None:
                raise ValueError(f"Missing production match method: {name}.{method}")
            output.write(declaration.group() + "\n")
        output.write("}\n")
    output.write("}\n")
