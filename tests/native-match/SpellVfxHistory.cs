using System;
using System.Linq;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using EngineEntity = SabberStoneCore.Model.Entities.Entity;

internal static partial class Program
{
    // Characterization of real SendHistory, not proof that Unity loaded or rendered the prefab.
    private static void SpellVfxHistory()
    {
        foreach (bool bot in new[] { false, true })
        foreach (var scenario in new[] {
            (Card: "END_000", Hits: 1, Amount: 2, School: 6),
            (Card: "TIME_001", Hits: 3, Amount: 2, School: 0),
            (Card: "CORE_CS2_029", Hits: 1, Amount: 6, School: 2),
            (Card: "CS2_024", Hits: 1, Amount: 3, School: 0),
            (Card: "CS2_072", Hits: 1, Amount: 2, School: 0),
            (Card: "EX1_277", Hits: 3, Amount: 1, School: 0) })
        {
            var (match, capture) = AnimationMatch(botTurn: bot, deck: "showcase-rogue-imbue");
            var owner = match.Game.CurrentPlayer;
            Character victim = owner.Opponent.Hero;
            if (scenario.Card == "CS2_072")
                victim = (Character)EngineEntity.FromCard(owner.Opponent, Cards.FromId("CS2_200"), zone: owner.Opponent.BoardZone);
            var source = EngineEntity.FromCard(owner, Cards.FromId(scenario.Card), zone: owner.HandZone);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            InvokeProcess(match, owner.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == source.Id
                && (t.Target == null || t.Target.Id == victim.Id)));
            FlushFieldHistory(match);
            var data = History(capture, cursor);
            if (scenario.Card is not ("END_000" or "TIME_001"))
                Check(!data.Any(e => e.HasSubSpellStart || e.HasSubSpellEnd), "Authored legacy effects keep their native route without duplicate sub-spells");
            var powers = data.Where(e => e.HasPowerStart && e.PowerStart.Source == source.Id && (int)e.PowerStart.Type == 3).ToArray();
            Check(powers.Length == 1, scenario.Card + " has one native play-effect activation");
            var power = powers[0].PowerStart;
            Check(power.HasEffectIndex && power.EffectIndex == 0 && power.SubOption == -1
                && string.IsNullOrEmpty(power.EffectCardId) && !power.HasTriggerKeyword,
                scenario.Card + " selects source CardDef primary play effect");
            bool targeted = scenario.Hits == 1;
            Check(power.Target == (targeted ? victim.Id : 0), scenario.Card + " header retains chosen target");
            var show = data.Single(e => e.HasShowEntity && e.ShowEntity.Entity == source.Id);
            Check(data.IndexOf(show) < data.IndexOf(powers[0]) && show.ShowEntity.Name == scenario.Card
                && SnapshotTag(show, GameTag.CARDTYPE) == 5, scenario.Card + " identity/type available before POWER");
            if (targeted) Check(SnapshotTag(show, GameTag.CARD_TARGET) == victim.Id, scenario.Card + " CARD_TARGET at play time");
            if (scenario.School != 0) Check(SnapshotTag(show, (GameTag)1635) == scenario.School, scenario.Card + " spell school at play time");
            if (scenario.Card == "END_000")
                Check(SnapshotTag(show, (GameTag)3692) == 1 && owner.Hero.HeroPower.Card.Id == "END_000p"
                    && owner[GameTag.IMBUE] == 1, "Eventuality Imbue presentation tag and Rogue power replacement");
            var metadata = data.Where(e => e.HasMetaData).Select(e => e.MetaData).ToArray();
            Check(metadata.Length == scenario.Hits * 2, scenario.Card + " each hit has TARGET and DAMAGE");
            for (int hit = 0; hit < scenario.Hits; hit++)
            {
                var target = metadata[hit * 2]; var damage = metadata[hit * 2 + 1];
                Check((int)target.Type == 0 && target.Data == source.Id && target.Info.SequenceEqual(new[] { victim.Id })
                    && (int)damage.Type == 1 && damage.Data == scenario.Amount && damage.Info.SequenceEqual(target.Info),
                    scenario.Card + " preserves ordered target range and per-hit amount");
            }
            Check(victim.Damage == scenario.Hits * scenario.Amount, scenario.Card + " gameplay damage unchanged");
            if (scenario.Card == "CS2_024") Check(victim.IsFrozen, "Frostbolt side effect preserved");
            capture.SerializeAll();
        }
        VolcanoDamageHistory();
        BrawlVfxHistory();
        Console.WriteLine("PASS spell VFX wire contracts: Eventuality, Chrono Daggers, Fireball, Frostbolt, Backstab, Arcane Missiles, Volcano, Brawl; both players");
    }

    private static void VolcanoDamageHistory()
    {
        foreach (bool bot in new[] { false, true })
        {
            var (match, capture) = AnimationMatch(botTurn: bot);
            var owner = match.Game.CurrentPlayer;
            var victim = LeaveBoardSummon(match, owner.Opponent, "CFM_671");
            victim.BaseHealth = 30;
            var source = EngineEntity.FromCard(owner, Cards.FromId("UNG_025"), zone: owner.HandZone);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            InvokeProcess(match, owner.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == source.Id));
            FlushFieldHistory(match);

            var damage = History(capture, cursor).Where(e => e.HasMetaData && (int)e.MetaData.Type == 1)
                .Select(e => e.MetaData).ToArray();
            Check(damage.Length == 15 && damage.All(hit => hit.Data == 1 && hit.Info.SequenceEqual(new[] { victim.Id })),
                $"Volcano (bot={bot}) sends fifteen one-damage hits on the minion; targets: "
                + string.Join(",", damage.SelectMany(hit => hit.Info)));
            Check(victim.Damage == 15 && owner.Hero.Damage == 0 && owner.Opponent.Hero.Damage == 0,
                $"Volcano (bot={bot}) damages only the minion");
            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots()
                .Select(p => (System.Collections.Generic.IReadOnlyList<PegasusGame.PowerHistoryData>)p.List));
            Check(faults.Count == 0, "Volcano passes native admission R1-R7: " + string.Join("; ", faults));
            capture.SerializeAll();
        }
    }

    private static void BrawlVfxHistory()
    {
        foreach (bool bot in new[] { false, true })
        {
            string seat = bot ? "opponent" : "owner";
            var (match, capture, owner) = LeaveBoardStart(bot);
            var friendly = LeaveBoardSummon(match, owner, "CS2_182");
            var enemyA = LeaveBoardSummon(match, owner.Opponent, "CS2_120");
            var enemyB = LeaveBoardSummon(match, owner.Opponent, "CS2_182");
            var sleeper = LeaveBoardSummon(match, owner, "TIME_046");
            var participants = new[] { friendly, enemyA, enemyB };

            var source = EngineEntity.FromCard(owner, Cards.FromId("EX1_407"), zone: owner.HandZone);
            FlushFieldHistory(match);
            int cursor = capture.Packets.Count;
            InvokeProcess(match, owner.Options().First(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == source.Id));
            FlushFieldHistory(match);

            var alive = participants.Where(m => m.Zone.Type == SabberStoneCore.Enums.Zone.PLAY).ToArray();
            var dead = participants.Where(m => m.Zone.Type == SabberStoneCore.Enums.Zone.GRAVEYARD).ToArray();
            Check(alive.Length == 1 && dead.Length == 2 && sleeper.Zone.Type == SabberStoneCore.Enums.Zone.PLAY,
                $"Brawl ({seat}) keeps one interactable survivor, destroys the other two, and spares Dormant");
            var survivor = alive[0];

            var data = History(capture, cursor);
            Check(!data.Any(e => e.HasSubSpellStart || e.HasSubSpellEnd),
                $"Brawl ({seat}) uses native BrawlSpell route without duplicate sub-spells");
            int powerStartIdx = data.FindIndex(e => e.HasPowerStart && e.PowerStart.Source == source.Id && (int)e.PowerStart.Type == 3);
            Check(powerStartIdx >= 0, $"Brawl ({seat}) emits a POWER block");
            var powerHeader = data[powerStartIdx].PowerStart;
            Check(powerHeader.HasEffectIndex && powerHeader.EffectIndex == 0 && powerHeader.SubOption == -1
                && string.IsNullOrEmpty(powerHeader.EffectCardId) && !powerHeader.HasTriggerKeyword,
                $"Brawl ({seat}) selects source CardDef primary play effect");

            // Extract Brawl's own POWER block task lists per wire packet, splitting on nested blocks, sub-spells, and FLUSH (MetaData.Type == 21),
            // matching client PowerProcessor.BuildTaskList so TARGET and all loser TO_BE_DESTROYED=1 rows must share ONE client PowerTaskList.
            var packets = capture.HistorySnapshots(cursor).ToArray();
            var taskLists = new System.Collections.Generic.List<System.Collections.Generic.List<PegasusGame.PowerHistoryData>>();
            bool inPower = false;
            int depth = 0, subDepth = 0;
            foreach (var packet in packets)
            {
                System.Collections.Generic.List<PegasusGame.PowerHistoryData> current = null;
                foreach (var row in packet.List)
                {
                    if (!inPower)
                    {
                        if (row.HasPowerStart && row.PowerStart.Source == source.Id && (int)row.PowerStart.Type == 3)
                        {
                            inPower = true;
                            depth = 1;
                            current = new System.Collections.Generic.List<PegasusGame.PowerHistoryData>();
                            taskLists.Add(current);
                        }
                        continue;
                    }
                    if (row.HasPowerStart) { depth++; current = null; continue; }
                    if (row.HasPowerEnd)
                    {
                        depth--;
                        current = null;
                        if (depth == 0) { inPower = false; break; }
                        continue;
                    }
                    if (depth != 1) continue;
                    if (row.HasSubSpellStart) { subDepth++; current = null; continue; }
                    if (row.HasSubSpellEnd) { subDepth = Math.Max(0, subDepth - 1); current = null; continue; }
                    if (subDepth > 0) continue;
                    if (current == null) { current = new System.Collections.Generic.List<PegasusGame.PowerHistoryData>(); taskLists.Add(current); }
                    current.Add(row);
                    if (row.HasMetaData && (int)row.MetaData.Type == 21) current = null;
                }
                if (!inPower && taskLists.Count > 0) break;
            }
            Check(!inPower && taskLists.Count > 0, $"Brawl ({seat}) wire POWER block opened and closed cleanly");

            var targetLists = taskLists.Where(tl => tl.Any(e => e.HasMetaData && (int)e.MetaData.Type == 0
                && (e.MetaData.Data == 0 || e.MetaData.Data == source.Id))).ToArray();
            Check(targetLists.Length == 1, $"Brawl ({seat}) wire POWER block has TARGET in exactly one client PowerTaskList");
            var brawlList = targetLists[0];

            var targetRows = brawlList.Where(e => e.HasMetaData && (int)e.MetaData.Type == 0
                && (e.MetaData.Data == 0 || e.MetaData.Data == source.Id)).ToArray();
            Check(targetRows.Length == 1, $"Brawl ({seat}) wire task list has exactly one META_DATA(TARGET)");
            Check(targetRows[0].MetaData.Data == source.Id, $"Brawl ({seat}) wire META_DATA(TARGET).Data equals Brawl source ID");
            Check(targetRows[0].MetaData.Info.SequenceEqual(participants.Select(m => m.Id)),
                $"Brawl ({seat}) wire META_DATA(TARGET).Info includes BOTH survivor and losers, excluding Dormant");

            int targetIdx = brawlList.IndexOf(targetRows[0]);
            int firstDestroyIdx = brawlList.FindIndex(e => e.HasTagChange && e.TagChange.Tag == (int)GameTag.TO_BE_DESTROYED && e.TagChange.Value == 1);
            Check(firstDestroyIdx > targetIdx, $"Brawl ({seat}) wire META_DATA(TARGET) precedes TO_BE_DESTROYED=1 tag changes in the same task list");

            var destroyedIds = brawlList
                .Where(e => e.HasTagChange && e.TagChange.Tag == (int)GameTag.TO_BE_DESTROYED && e.TagChange.Value == 1)
                .Select(e => e.TagChange.Entity).ToArray();
            Check(destroyedIds.Length == 2 && destroyedIds.ToHashSet().SetEquals(dead.Select(m => m.Id))
                && !destroyedIds.Contains(survivor.Id),
                $"Brawl ({seat}) wire task list marks TO_BE_DESTROYED=1 ONLY on the destroyed losers (same list as TARGET)");

            // Mirror client BrawlSpell.FindSurvivor(): first target in m_targets without TO_BE_DESTROYED=1 in the SAME PowerTaskList.
            int wireSurvivor = targetRows[0].MetaData.Info.FirstOrDefault(id => !destroyedIds.Contains(id));
            Check(wireSurvivor == survivor.Id, $"Brawl ({seat}) client BrawlSpell.FindSurvivor() resolves exact survivor {survivor.Id}");

            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(p => (System.Collections.Generic.IReadOnlyList<PegasusGame.PowerHistoryData>)p.List));
            Check(faults.Count == 0, $"Brawl ({seat}) passes all native admission rules (R1-R7): " + string.Join("; ", faults));
            capture.SerializeAll();
        }
    }
}
