using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using EngineGame = SabberStoneCore.Model.Game;

internal static partial class Program
{
    // Returns the number of failed candidates (a skipped candidate is not a failure), after the reports are written,
    // so the caller can fail the process without losing them.
    private static int RunWildCandidateSweep(string listPath, string outPath = null)
    {
        NativeMatch.ClockFreeBot = true;
        var ids = File.ReadAllLines(listPath).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).ToArray();
        var passed = new List<string>();
        var failed = new List<(string Id, string Reason)>();
        var skipped = new List<(string Id, string Reason)>();

        foreach (string id in ids)
        {
            try
            {
                var card = Cards.FromId(id);
                if (card == null) { failed.Add((id, "Cards.FromId null")); continue; }
                if (!card.Implemented && !string.IsNullOrWhiteSpace(card.Text)) { failed.Add((id, "not implemented")); continue; }

                // Stage a rich Wild board so targeted spells, Mechs, Dragons, Pirates, Beasts, Demons, Murlocs, Totems,
                // weapons, damaged minions, Combo, and enemy boards all have legal play targets!
                string hero = card.Class switch {
                    CardClass.DRUID => "HERO_06",
                    CardClass.HUNTER => "HERO_05",
                    CardClass.MAGE => "HERO_08",
                    CardClass.PALADIN => "HERO_04",
                    CardClass.PRIEST => "HERO_09",
                    CardClass.ROGUE => "HERO_03",
                    CardClass.SHAMAN => "HERO_02",
                    CardClass.WARLOCK => "HERO_07",
                    CardClass.WARRIOR => "HERO_01",
                    CardClass.DEMONHUNTER => "HERO_10",
                    CardClass.DEATHKNIGHT => "HERO_11",
                    _ => "HERO_08",
                };
                string deckKey = LocalDecks.All.Concat(LocalDecks.PlayerStarterDecks).FirstOrDefault(d => !d.IsClassic && d.Hero == hero)?.Id ?? "mage";
                var capture = new Capture();
                // Put one friendly minion of several tribes (GVG_078 Mech, CS2_120 Beast, FP1_012 Undead) + 2 enemy minions
                string enemyBoard = "CS2_182,CS2_120";
                if (card.PlayRequirements.TryGetValue(PlayReq.REQ_TARGET_WITH_RACE, out int race) && race == (int)Race.DEMON)
                    enemyBoard += ",CS2_065";
                var match = new NativeMatch(capture.Send, deckKey, "warrior", 777) {
                    IsWild = true,
                    DebugScenario = DebugScenario.Parse($"humanMana=10\nhumanSeat=first\nhumanBoard=GVG_078,CS2_120,FP1_012\nnpcBoard={enemyBoard}"),
                    BotTrace = _ => { },
                };
                match.Start();
                match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());

                var game = match.Game;
                var human = game.Player1;
                var npc = game.Player2;

                // Ensure slightly damaged heroes & minions for heal/damaged-minion requirements
                human.Hero.Damage = 5;
                npc.Hero.Damage = 5;
                if (human.BoardZone.Count > 0) human.BoardZone[0].Damage = 1;
                if (npc.BoardZone.Count > 0) npc.BoardZone[0].Damage = 1;
                // Equip a weapon if card needs one
                if (card.PlayRequirements.ContainsKey(PlayReq.REQ_WEAPON_EQUIPPED))
                {
                    var axe = Generic.DrawCard(human, Cards.FromId("CS2_106"));
                    FlushFieldHistory(match);
                    typeof(NativeMatch).GetMethod("SendHumanOptions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
                    var wOpt = capture.Last<AllOptions>(14);
                    int wIdx = wOpt.Options.FindIndex(o => o.MainOption?.Id == axe.Id);
                    if (wIdx >= 0) match.SendOption(wOpt.Id, wIdx, 0, -1, 0);
                }
                // Play a cheap Coin first if card has Combo
                if (card.Combo)
                {
                    var coin = Generic.DrawCard(human, Cards.FromId("GAME_005"));
                    FlushFieldHistory(match);
                    typeof(NativeMatch).GetMethod("SendHumanOptions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);
                    var preOpt = capture.Last<AllOptions>(14);
                    int coinIdx = preOpt.Options.FindIndex(o => o.MainOption?.Id == coin.Id);
                    if (coinIdx >= 0) match.SendOption(preOpt.Id, coinIdx, 0, -1, 0);
                }

                // Make sure hand has room and draw the candidate card
                while (human.HandZone.Count > 7)
                {
                    var drop = human.HandZone[0];
                    human.HandZone.Remove(drop);
                    human.SetasideZone.Add(drop);
                }
                var staged = Generic.DrawCard(human, card);
                if (staged.Cost > 10)
                {
                    staged[GameTag.COST] = 10;
                    if (staged.Cost > 10) human.BaseMana = Math.Max(human.BaseMana, staged.Cost);
                }
                FlushFieldHistory(match);
                typeof(NativeMatch).GetMethod("SendHumanOptions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(match, null);

                var options = capture.Last<AllOptions>(14);
                int playIndex = -1;
                int subIndex = -1;
                int targetId = 0;
                for (int i = 0; i < options.Options.Count; i++)
                {
                    var opt = options.Options[i];
                    if (opt.MainOption?.Id != staged.Id) continue;
                    if (opt.SubOptions != null && opt.SubOptions.Count > 0)
                    {
                        for (int s = 0; s < opt.SubOptions.Count; s++)
                        {
                            var sub = opt.SubOptions[s];
                            if (sub.PlayError != 0) continue;
                            playIndex = i;
                            subIndex = s;
                            targetId = sub.Targets?.FirstOrDefault(t => t.PlayError == 0)?.Id ?? 0;
                            break;
                        }
                    }
                    else if (opt.MainOption.PlayError == 0)
                    {
                        playIndex = i;
                        targetId = opt.MainOption.Targets?.FirstOrDefault(t => t.PlayError == 0)?.Id ?? 0;
                    }
                    if (playIndex >= 0) break;
                }

                if (playIndex < 0)
                {
                    skipped.Add((id, "not playable on default sweep board"));
                    continue;
                }

                int position = (card.Type == CardType.MINION || card.Type == CardType.LOCATION) ? 1 : 0;
                match.SendOption(options.Id, playIndex, targetId, subIndex, position);

                // Resolve up to 4 chained Discover / Choice screens if the card opened any
                for (int step = 0; step < 4 && game.State == State.RUNNING; step++)
                {
                    var choices = capture.Last<EntityChoices>(17);
                    if (choices == null || choices.Id != match.HumanChoiceId) break;
                    var pick = choices.Entities.Take(Math.Max(1, choices.CountMin)).ToList();
                    match.SendChoices(choices.Id, pick);
                }

                // If played minion has Deathrattle and is on board, destroy it so Deathrattle + transport packets are tested too
                if (game.State == State.RUNNING && staged is Minion playedMinion && playedMinion.Zone == human.BoardZone && card.Deathrattle)
                {
                    playedMinion.Destroy();
                    var endOpts = capture.Last<AllOptions>(14);
                    int endIdx = endOpts?.Options.FindIndex(o => o.MainOption == null) ?? -1;
                    if (endIdx >= 0) match.SendOption(endOpts.Id, endIdx, 0, -1, 0);
                }

                // Check R1-R7 transport admission!
                var packetFaults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(p => (IReadOnlyList<PowerHistoryData>)p.List));
                if (packetFaults.Count > 0)
                {
                    failed.Add((id, "ADMISSION: " + string.Join("; ", packetFaults.Take(3).Select(f => f.ToString()))));
                    continue;
                }
                var ctrlFaults = ControllerAdmissionInvariant.Faults(game);
                if (ctrlFaults.Count > 0)
                {
                    failed.Add((id, "R5: " + string.Join("; ", ctrlFaults.Take(2))));
                    continue;
                }

                // Check Exact Clone & Snapshot Restore!
                var clone = game.CloneExact(history: true);
                var snap = EngineGame.LoadSnapshot(game.SaveSnapshot());
                if (clone.Turn != game.Turn || snap.Turn != game.Turn
                    || clone.Player1.BoardZone.Count != game.Player1.BoardZone.Count
                    || snap.Player1.BoardZone.Count != game.Player1.BoardZone.Count
                    || clone.Player1.HandZone.Count != game.Player1.HandZone.Count
                    || snap.Player1.HandZone.Count != game.Player1.HandZone.Count)
                {
                    failed.Add((id, "clone/snapshot mismatch"));
                    continue;
                }

                passed.Add(id);
            }
            catch (Exception ex)
            {
                failed.Add((id, "EXCEPTION: " + ex.GetType().Name + ": " + ex.Message.Split('\n')[0]));
            }
        }

        Console.WriteLine($"WILD_SWEEP total={ids.Length} passed={passed.Count} skipped={skipped.Count} failed={failed.Count}");
        foreach (var (id, reason) in failed.Take(40))
            Console.WriteLine($"  FAIL {id}: {reason}");
        foreach (var (id, reason) in skipped.Take(30))
            Console.WriteLine($"  SKIP {id}: {reason}");
        if (outPath != null)
        {
            File.WriteAllLines(outPath + ".pass.txt", passed);
            File.WriteAllLines(outPath + ".skip.txt", skipped.Select(x => x.Id + "\t" + x.Reason));
            File.WriteAllLines(outPath + ".fail.txt", failed.Select(x => x.Id + "\t" + x.Reason));
        }
        return failed.Count;
    }
}
