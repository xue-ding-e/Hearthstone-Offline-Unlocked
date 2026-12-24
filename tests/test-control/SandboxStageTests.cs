// `sandbox-stage` request validation (plugin/TestControlProtocol.cs): the lab-only in-match card sandbox command. The
// scenario grammar itself is DebugScenario's (checked in-game against the live card db); here the wire shape is pinned:
// required fields, mutation classification, line shape, size and character bounds, and the release strip (the command's
// case and helper sit behind #if !SOLOSTONE_RELEASE; PluginSourcePins keeps them out of a release build).
internal sealed partial class NativeTestControl
{
    internal static void CheckSandboxStageProtocol()
    {
        int checks = 0;
        void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
        string Request(string fields) => "{\"v\":1,\"id\":\"stage\",\"cmd\":\"sandbox-stage\"" + fields + "}";
        var staged = TestControlProtocol.Parse(Request(",\"matchId\":\"m1\",\"scenario\":\"humanMana=10\\nhumanHand=EX1_166\""));
        Check(staged.Mutation, "sandbox-stage is a mutation");
        Check(staged.Text("matchId") == "m1", "matchId parses");
        Check(staged.Text("scenario") == "humanMana=10\nhumanHand=EX1_166", "scenario keeps its lines: " + staged.Text("scenario"));
        // Comment and blank lines ride along for the in-game parser.
        Check(TestControlProtocol.Parse(Request(",\"matchId\":\"m1\",\"scenario\":\"# staging EX1_166\\n\\nhumanMana=10\""))
            .Text("scenario").StartsWith("#"), "comments pass the wire check");
        foreach (string fields in new[] {
            "",                                  // no matchId, no scenario
            ",\"matchId\":\"m1\"",               // no scenario
            ",\"scenario\":\"humanMana=10\"",    // no matchId
            ",\"matchId\":\"m1\",\"scenario\":\"\"",
            ",\"matchId\":\"m1\",\"scenario\":\"just-text\"",
            ",\"matchId\":\"m1\",\"scenario\":\"=value\"",
            ",\"matchId\":\"m1\",\"scenario\":\"key=\"",
            ",\"matchId\":\"m1\",\"scenario\":\"humanMana=10\\t\"",
            ",\"matchId\":\"m1\",\"scenario\":\"humanMana=" + new string('x', 4090) + "\"",
            ",\"matchId\":\"m1\",\"scenario\":\"humanMana=10\",\"extra\":1",
            ",\"matchId\":\"m1\",\"scenario\":\"humanMana=10\",\"optionsId\":3" })
        {
            bool rejected = false;
            try { TestControlProtocol.Parse(Request(fields)); } catch (FormatException) { rejected = true; }
            Check(rejected, "invalid sandbox-stage: " + fields);
        }
        // The bounds are inclusive: a 4096-character scenario and every DebugScenario key=value shape ride the wire.
        Check(TestControlProtocol.Parse(Request(",\"matchId\":\"m1\",\"scenario\":\"humanHandMods=EX1_166,3,-,-,-,golden\""))
            .Text("scenario").Contains("golden"), "hand-mod shape parses");
        const string scenario = "humanMana=10";
        string comment = "#" + new string('x', 4096 - scenario.Length - 2);
        string longScenario = comment + "\n" + scenario;
        var longRequest = TestControlProtocol.Parse(Request(",\"matchId\":\"m1\",\"scenario\":\"" + comment + "\\n" + scenario + "\""));
        var operation = new ControlOperation(longRequest);
        int commits = 0;
        string frozen = null;
        longRequest.DispatchSandboxStage(operation, (match, text, commit) => {
            Check(match == "m1" && text == longScenario && text.Length == 4096,
                "dispatch passes the complete 4096-character scenario to staging");
            commit("humanMana=10");
        }, () => commits++, reason => frozen = reason);
        Check(operation.Phase == "settled" && commits == 1 && frozen == null, "successful stage settles");
        operation = new ControlOperation(staged);
        staged.DispatchSandboxStage(operation, (_, _, commit) => throw new InvalidOperationException("save failed"),
            () => commits++, reason => frozen = reason);
        Check(operation.Phase == "rejected" && !operation.Detail.ContainsKey("staged") && commits == 1 && frozen == null,
            "failure before the swap rejects without freezing");
        operation = new ControlOperation(staged);
        staged.DispatchSandboxStage(operation, (_, _, commit) => {
            commit("humanMana=10; humanHand=EX1_166");
            throw new InvalidOperationException("client send failed");
        }, () => commits++, reason => frozen = reason);
        Check(operation.Phase == "fault" && commits == 2 && (bool)operation.Detail["staged"]
            && (string)operation.Detail["applied"] == "humanMana=10; humanHand=EX1_166"
            && frozen == (string)operation.Detail["error"] && frozen.Contains("client send failed"),
            "post-swap failure identifies the committed stage and freezes mutations");
        Console.WriteLine($"PASS {checks} sandbox-stage protocol checks");
    }
}
