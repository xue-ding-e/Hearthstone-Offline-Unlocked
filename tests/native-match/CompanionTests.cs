using System;
using System.Linq;
using System.Collections.Generic;
using PegasusGame;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class Program
{
    private static void CompanionAndLarvaProjection()
    {
        foreach (bool bot in new[] { false, true })
        foreach (var id in new[] { "MEND_300", "MEND_303", "MEND_307" })
        {
            var (match, capture) = AnimationMatch(bot);
            var player = match.Game.CurrentPlayer;
            var old = CompanionRules.Roster(player);
            var source = Generic.DrawCard(player, Cards.FromId(id));
            FlushHistory(match);
            int cursor = capture.WirePackets.Count;
            InvokeProcess(match, PlayCardTask.Any(player, source));
            FlushHistory(match);
            var rows = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToArray();
            var previews = rows.Where(row => row.HasMetaData && (int)row.MetaData.Type == (int)MetaDataType.SHOW_BIG_CARD)
                .Select(row => row.MetaData.Info.Single()).ToArray();
            Check(previews.Distinct().Count() == 3 && previews.Length == 3, id + " presents every companion slot");
            var roster = CompanionRules.Roster(player);
            for (int i = 0; i < previews.Length; i++)
            {
                var actor = rows.TakeWhile(row => !(row.HasMetaData && row.MetaData.Info.Contains(previews[i])))
                    .Single(row => row.HasFullEntity && row.FullEntity.Entity == previews[i]).FullEntity;
                Check(actor.Name == roster[i] && actor.Tags.Any(tag => tag.Name == (int)GameTag.TRANSFORMED_FROM_CARD
                    && tag.Value == Cards.FromId(old[i]).AssetId), id + " names both sides of the transformation");
            }
            var faults = NativeAdmission.ValidatePackets(capture.HistorySnapshots().Select(packet => (IReadOnlyList<PowerHistoryData>)packet.List));
            Check(faults.Count == 0, id + " native admission: " + string.Join("; ", faults));
        }
        CompanionUpgradeRewind();
        for (int i = 1; i <= 11; i++)
        {
            var capture = new Capture(); var match = StartAtHumanTurn(capture);
            var p = match.Game.Player1;
            foreach (var card in p.HandZone.ToArray()) p.SetasideZone.Add(p.HandZone.Remove(card));
            p.BaseMana = 10; p.UsedMana = 0; p.IsComboActive = true; p.Hero.Damage = 5;
            var installed = p.Hero.HeroPower; installed.IsExhausted = true;
            var larva = Generic.DrawCard(p, Cards.FromId("BE_720t" + i));
            var target = larva.Card.Class == CardClass.MAGE ? p.Opponent.Hero : larva.Card.Class == CardClass.PRIEST ? p.Hero : null;
            FlushHistory(match);
            InvokeProcess(match, PlayCardTask.Any(p, larva, target));
            FlushHistory(match);
            var power = p.GraveyardZone.OfType<HeroPower>().Single();
            var history = NativeHistory(capture);
            Check(history.Any(x => x.HasFullEntity && x.FullEntity.Entity == power.Id
                && x.FullEntity.Name == NativeMatch.TransportCardId(power.Card.Id)), "temporary basic power reveals pinned native identity");
            Check(history.Count(x => x.HasPowerStart && x.PowerStart.Source == power.Id) == 1,
                "triggered basic power has one activation block");
            var tags = ReplayNativeEntityTags(history, power.Id);
            Check(tags[(int)GameTag.CARDTYPE] == (int)CardType.HERO_POWER
                && tags[(int)GameTag.COST] == (larva.Card.Class == CardClass.DEMONHUNTER ? 1 : 2)
                && tags[(int)GameTag.ZONE] == (int)SabberStoneCore.Enums.Zone.GRAVEYARD
                && (!tags.TryGetValue((int)GameTag.EXHAUSTED, out int exhausted) || exhausted == 0),
                "triggered basic power native type/cost/retirement/exhaustion");
            var installedTags = ReplayNativeEntityTags(history, installed.Id);
            Check(installedTags[(int)GameTag.EXHAUSTED] == 1 && installedTags[(int)GameTag.COST] == installed.Cost,
                "installed power native cost and exhaustion remain intact");
            Check(p.Hero.HeroPower == installed && installed.IsExhausted && p.UsedMana == 1,
                "native activation preserves installed power and pays only Larva");
            CheckPinnedClientIds(capture); capture.SerializeAll();
        }
        {
            var capture = new Capture(); var match = StartAtHumanTurn(capture); var p = match.Game.Player1;
            p.BaseMana = 10; p.UsedMana = 0;
            foreach (var card in p.HandZone.ToArray()) p.SetasideZone.Add(p.HandZone.Remove(card));
            var spell = Generic.DrawCard(p, Cards.FromId("MEND_300"));
            FlushHistory(match);
            InvokeProcess(match, PlayCardTask.Spell(p, spell));
            FlushHistory(match);
            var history = NativeHistory(capture);
            foreach (var entry in history)
            {
                var entity = entry.HasFullEntity ? entry.FullEntity : entry.HasShowEntity ? entry.ShowEntity : entry.HasChangeEntity ? entry.ChangeEntity : null;
                Check(entity == null || entity.Tags.All(t => !CompanionRules.IsInternalTag((GameTag)t.Name)), "roster tags do not leak in native entities");
                Check(!entry.HasTagChange || !CompanionRules.IsInternalTag((GameTag)entry.TagChange.Tag), "roster tag changes remain private");
            }
            var frozen = SabberStoneCore.Kettle.PowerHistoryBuilder.FullEntity(spell).Entity;
            foreach (int tag in Enumerable.Range(31070, 4)) frozen.Tags[(GameTag)tag] = 1;
            int cursor = capture.Packets.Count;
            SendHistoryEntries(match, new List<SabberStoneCore.Kettle.IPowerHistoryEntry> {
                new SabberStoneCore.Kettle.PowerHistoryFullEntity { Entity = frozen },
                new SabberStoneCore.Kettle.PowerHistoryShowEntity { Entity = frozen },
                new SabberStoneCore.Kettle.PowerHistoryChangeEntity { Entity = frozen, CardId = spell.Card.Id }
            });
            Check(NativeHistory(capture, cursor).SelectMany(e => e.HasFullEntity ? e.FullEntity.Tags
                    : e.HasShowEntity ? e.ShowEntity.Tags : e.HasChangeEntity ? e.ChangeEntity.Tags : new List<PegasusGame.Tag>())
                .All(t => !CompanionRules.IsInternalTag((GameTag)t.Name)), "private roster blocked on all three snapshot paths");
            var summon = Generic.DrawCard(p, Cards.FromId("CORE_NEW1_031")); p.UsedMana = 0;
            FlushHistory(match);
            InvokeProcess(match, PlayCardTask.Spell(p, summon));
            FlushHistory(match);
            var beast = p.BoardZone.Single();
            Check(CompanionRules.Roster(p).Contains(beast.Card.Id)
                && NativeHistory(capture).Any(x => x.HasFullEntity && x.FullEntity.Entity == beast.Id && x.FullEntity.Name == beast.Card.Id),
                "native companion summon projects replacement identity");
        }
        Console.WriteLine("PASS companion/Larva native identities, costs, exhaustion, retirement and private roster");
    }

    private static void CompanionUpgradeRewind()
    {
        string pet = PetFamilyWithNative(4);
        using var fixture = new LikeMatchFixture(true, pet);
        var capture = new Capture();
        var match = new NativeMatch(capture.Send, "warrior", "warrior", 8427) {
            DebugScenario = DebugScenario.Parse("humanHand=MEND_300,TIME_003\nhumanMana=10")
        };
        match.Start();
        match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
        match.StopNpc();
        var p = match.Game.Player1;
        int petId = PetEntity(NativeHistory(capture), pet).Entity;
        int cursor = capture.WirePackets.Count;
        InvokeProcess(match, p.Options().First(t => t.Source?.Card.Id == "MEND_300"));
        FlushFieldHistory(match);
        var upgrade = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToArray();
        var previews = upgrade.Where(row => row.HasMetaData && (int)row.MetaData.Type == (int)MetaDataType.SHOW_BIG_CARD)
            .Select(row => row.MetaData.Info.Single()).ToArray();
        Check(previews.Length == 3 && previews.Distinct().Count() == 3 && previews.All(id => id < petId),
            "all three upgrade previews lie below the pet's reset ID");

        InvokeProcess(match, p.Options().First(t => t.Source?.Card.Id == "TIME_003"));
        FlushFieldHistory(match);
        cursor = capture.WirePackets.Count;
        InvokeProcess(match, ChooseTask.Pick(p, match.Game.Rewind.RewindEntityId));
        FlushFieldHistory(match);
        var rows = capture.HistorySnapshots(cursor).SelectMany(packet => packet.List).ToArray();
        int reset = Array.FindIndex(rows, row => row.HasResetGame);
        Check(reset >= 0 && PetEntity(rows.Skip(reset), pet).Entity == petId, "Rewind restores the same pet");
        foreach (int id in previews)
            Check(rows.Take(reset).Count(row => row.HasTagChange && row.TagChange.Entity == id
                && row.TagChange.Tag == (int)GameTag.ZONE && row.TagChange.Value == (int)SabberStoneCore.Enums.Zone.REMOVEDFROMGAME) == 1
                && !rows.Skip(reset).Any(row => row.HasFullEntity && row.FullEntity.Entity == id),
                "Rewind retires each SETASIDE upgrade preview before GAME_RESET");
    }

}
