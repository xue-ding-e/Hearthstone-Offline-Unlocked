static partial class ButtonFitHarness
{
    // Keep the production acceptance path. Replace Unity's text and chrome work with the measured fit facts.
    internal sealed class UIBButton
    {
        internal string name = "TestPlank", Text;
        internal bool HasLabel, Sliced, Refuse;
        internal int FitCalls;
        internal readonly Fitted Marker = new();
        internal Fitted GetComponent<T>() => Marker;
        internal void SetText(string text) { if (HasLabel) Text = text; }
    }

    internal sealed class Fitted { internal bool LabelRequired; }
    internal sealed class Camera { }
    internal sealed class FitResult { internal bool Sliced, Widened; internal string Detail = ""; }
    private static UIBButton LabelOf(UIBButton button) => button.HasLabel ? button : null;
    private static void FaceCamera(UIBButton button, Camera camera) { }

    private static FitResult Fit(UIBButton button, float scale)
    {
        button.FitCalls++;
        return new FitResult
        {
            Sliced = button.Sliced,
            Widened = button.Sliced && scale > 1 && !button.Refuse,
            Detail = button.Refuse ? "a centre slice cannot take the change" : ""
        };
    }

    private static bool Rejects(UIBButton button, string label, float scale, string fallback, string detail)
    {
        try { FitOrThrow(button, label, scale, fallback); }
        catch (InvalidOperationException error) { return error.Message.Contains(detail, StringComparison.Ordinal); }
        return false;
    }

    internal static void Run(Action<bool, string> check)
    {
        var icon = new UIBButton();
        check(Rejects(icon, "REMATCH", 1, null, "has no UberText") && icon.FitCalls == 0,
            "FitOrThrow rejects a native-width icon anyway when text is required");
        check(Rejects(icon, "", 1.4f, "Guide", "has no UberText") && icon.FitCalls == 0,
            "FitOrThrow rejects an icon when the requested fallback requires text");
        check(!FitOrThrow(icon, "").Sliced && !icon.Marker.LabelRequired, "an intentionally unlabelled native-width icon can still fit");

        var plank = new UIBButton { HasLabel = true };
        check(!FitOrThrow(plank, "REMATCH").Sliced && plank.Text == "REMATCH" && plank.Marker.LabelRequired,
            "a native-width text plank keeps its label");
        bool rejected = false;
        try { FitPhonePlank(plank, new Camera(), "REMATCH"); }
        catch (InvalidOperationException error) { rejected = error.Message.Contains("menu plank is not 3-sliced"); }
        check(rejected, "Phone fit refuses a labelled but unsliced plank");
        check(Rejects(plank, "Recipe guide", 1.4f, null, "is not a 3-slice plate"),
            "an unsliced plank refuses widening without a fallback");
        check(!FitOrThrow(plank, "Recipe guide", 1.4f, "Guide").Widened && plank.Text == "Guide",
            "an unsliced text plank can use the fallback label at native width");
        var sliced = new UIBButton { HasLabel = true, Sliced = true };
        check(FitOrThrow(sliced, "Recipe guide", 1.4f, "Guide").Widened && sliced.Text == "Recipe guide",
            "a sliced plate retains the full label when widened");
        sliced.Refuse = true;
        check(Rejects(sliced, "Guide", 1.4f, null, "fit refused"), "a failed width fit remains an error");
    }
}
