using System;
using System.IO;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using EngineZone = SabberStoneCore.Enums.Zone;

// Client-free coverage for the reset snapshot and durable profile guard. Native-match tests exercise the live stager.
internal static class SandboxStageTests
{
    internal static void Run()
    {
        ResetBlockMatchesTheRewindShape();
        MarkingALiveMatchDropsPlacementOnSettlementAndRecovery();
        Console.WriteLine("PASS sandbox stage: rewind-shaped reset and durable placement progression guard");
    }

    // SandboxStageBlock.Build: one GAME_RESET block, the shape a rewind restore emits (RewindRules). The transport's
    // AppendRewindReset demands exactly this structure: block start, a SourceIsRewind reset payload, nothing but
    // FULL_ENTITY entries until the block end, and one complete snapshot of the game's registry.
    private static void ResetBlockMatchesTheRewindShape()
    {
        var game = new SabberStoneCore.Model.Game(new SabberStoneCore.Config.GameConfig { RandomSeed = 17, StartPlayer = 1,
            Shuffle = false, SkipMulligan = true, History = true, Logging = false,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 30).ToList() });
        game.StartGame();
        DebugScenario.Parse("humanHand=EX1_166\nnpcBoard=EX1_595").Apply(game);
        var block = SandboxStageBlock.Build(game);
        Check(block.Count >= 4, "the block has a start, payload, entities and an end");
        Check(block[0] is PowerHistoryBlockStart start && start.BlockType == BlockType.GAME_RESET, "opens with a GAME_RESET block start");
        var reset = block[1] as PowerHistoryResetGame;
        Check(reset != null && reset.SourceIsRewind, "the reset payload is a rewind-sourced reset (what AppendRewindReset requires)");
        Check(reset.CreateGame.Players.Length == 2 && reset.CreateGame.Game != null, "the reset carries the game and both players");
        Check(block[block.Count - 1] is PowerHistoryBlockEnd, "closes with a block end");
        var fulls = block.Skip(2).Take(block.Count - 3).Cast<PowerHistoryFullEntity>().ToList();
        Check(fulls.Count == block.Count - 3, "nothing but FULL_ENTITY entries between payload and end");
        Check(fulls.Select(full => full.Entity.Id).SequenceEqual(game.IdEntityDic.Values.Select(entity => entity.Id).OrderBy(id => id)),
            "one FULL_ENTITY per registry entity, ascending: " + fulls.Count + " of " + game.IdEntityDic.Count);
        foreach (var full in fulls)
        {
            var tags = full.Entity.Tags;
            Check(tags.TryGetValue(GameTag.ZONE, out int zone) && zone != (int)EngineZone.INVALID, "entity " + full.Entity.Id + " carries a zone");
        }
        Check(fulls.Any(full => full.Entity.Name == "EX1_166"), "the staged hand card is named in the snapshot");
        Check(fulls.Any(full => full.Entity.Name == "EX1_595"), "the staged NPC body is named in the snapshot");
        Check(fulls.All(full => game.IdEntityDic.ContainsKey(full.Entity.Id)), "no entity outside the registry");
    }

    private static void MarkingALiveMatchDropsPlacementOnSettlementAndRecovery()
    {
        string directory = Path.Combine(Path.GetTempPath(), "solostone-sandbox-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "profile.xml");
            using (var profile = new LocalProfile(path))
            {
                string BeginAndMark()
                {
                    var match = profile.BeginLaunch("mage", "warrior", 11, "npc", "npc-deck", 1500,
                        achievementContext: null, mode: null, launch: _ => { },
                        placementOpponent: new LocalPlacementOpponent { NpcId = "placement", DeckId = "placement-deck", Rating = 1400 });
                    profile.MarkStarted(match.Id);
                    Check(!profile.Pending.DebugScenario && profile.Pending.PlacementOpponent?.NpcId == "placement",
                        "ordinary ranked match starts with its placement opponent");
                    profile.MarkSandboxStage(match.Id);
                    Check(profile.Pending.DebugScenario && profile.Pending.PlacementOpponent == null,
                        "staging persists the debug flag and removes placement in the same commit");
                    return match.Id;
                }
                string settleId = BeginAndMark();
                var settled = profile.Settle(settleId, "Won", 1, false);
                Check(settled.DebugScenario && settled.PlacementOpponent == null && settled.Ladder == null
                    && profile.Pending == null && profile.History.Count == 0, "staged placement books no win or progression");
                BeginAndMark();
            }
            using (var profile = new LocalProfile(path))
            {
                Check(profile.Pending?.DebugScenario == true && profile.Pending.PlacementOpponent == null,
                    "staging flag and placement removal survive reloading");
                profile.RecoverInterrupted();
                Check(profile.Pending == null && profile.History.Count == 0, "interrupted staged placement books no loss");
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("TEST: " + message);
    }
}
