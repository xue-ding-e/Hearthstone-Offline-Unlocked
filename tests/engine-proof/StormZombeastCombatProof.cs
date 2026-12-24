using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class StormZombeastCombatProof
{
    [GroupProof("storm-zombeast-combat")]
    internal static void Run()
    {
        foreach (var (first, ingredient, printedLifesteal, cleave, grantLifesteal) in new[] {
            ("EDR_849", "CORE_GIL_558", true, false, false),
            ("EDR_849", "CORE_SCH_605", false, true, true),
            ("JAIL_395", "CORE_SCH_605", false, true, false)
        })
        {
            var game = QuestLifecycleProof.Fixture();
            var p = game.Player1;
            var ids = new[] { first, ingredient };
            var catalog = OfflinePoolFixtures.FixtureCatalog(ids);
            var members = catalog.Root.Element("Members");
            members.ReplaceNodes(members.Elements("Card").Where(c => ids.Contains((string)c.Attribute("cardId"))).ToArray());
            typeof(Game).GetProperty(nameof(Game.OfflinePools)).SetValue(game, OfflinePoolFixtures.Manifest(catalog));

            var quest = (Spell)Play(game, p, "TLC_EVENT_400");
            QuestRules.Advance(quest, 3);
            Core2026Proof.Check(p.Choice.Choices.Select(id => game.IdEntityDic[id].Card.Id).SequenceEqual(ids.Take(1)),
                "Storm first choice offers the Beast with a card effect");
            EvHooksCardsProof.Pick(game);
            Core2026Proof.Check(p.Choice.Choices.Select(id => game.IdEntityDic[id].Card.Id).SequenceEqual(ids.Skip(1)),
                "Storm second choice offers the keyword Beast");
            EvHooksCardsProof.Pick(game);

            var crafted = p.HandZone.OfType<Minion>().Single();
            Core2026Proof.Check(crafted.Card.Id == "ICC_828t" && crafted[GameTag.MODULAR_ENTITY_PART_1] == Cards.FromId(ids[0]).AssetId
                && crafted[GameTag.MODULAR_ENTITY_PART_2] == Cards.FromId(ingredient).AssetId
                && crafted[GameTag.DISPLAYED_CREATOR] == quest.Id && crafted.Cost == Math.Max(0, crafted.Card.Cost - 3),
                "Storm retains both components, the quest creator, and the discount");

            game = Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools);
            p = game.Player1;
            var beast = (Minion)game.IdEntityDic[crafted.Id];
            if (first == "JAIL_395")
            {
                p.UsedMana = 0;
                int cost = beast.Cost;
                int mana = PrepareRules.ManaToSpend(beast);
                var prepare = p.Options().SingleOrDefault(t => t is PrepareCardTask && t.Source.Id == beast.Id);
                Core2026Proof.Check(beast[GameTag.PREPARE] == 1 && beast[GameTag.DECK_ACTION_COST] == 1
                    && prepare != null && game.Process(prepare), "Sewer Swimmer Zombeast exposes and accepts the normal Prepare action");
                Core2026Proof.Check(beast.Zone == p.HandZone && p.UsedMana == mana && beast.Cost == cost - mana - 1
                    && beast[GameTag.PREPARING] == 1 && beast[GameTag.CANT_PLAY] == 1,
                    "Prepare pays mana, discounts the same held Zombeast and locks it for a turn");
                AssertVisibleAttachment(game, beast, "JAIL_907e");
                AssertVisibleAttachment(game, beast, "JAIL_907e02");
                End(game); End(game);
            }
            PlayEntity(game, p, beast);
            Core2026Proof.Check(beast.HasLifeSteal == printedLifesteal && beast[GameTag.LIFESTEAL] == (printedLifesteal ? 1 : 0)
                && beast[CombatRules.Cleave] == (cleave ? 1 : 0)
                && !BonusEffects.HasState(beast),
                "Storm Zombeast inherits printed keywords without giving itself a Bonus Effect");
            var shown = game.PowerHistory.Full.OfType<PowerHistoryShowEntity>().Select(row => row.Entity)
                .Last(entity => entity.Id == beast.Id);
            shown.Tags.TryGetValue(GameTag.LIFESTEAL, out int shownLifesteal);
            shown.Tags.TryGetValue(CombatRules.Cleave, out int shownCleave);
            Core2026Proof.Check(shownLifesteal == (printedLifesteal ? 1 : 0)
                && shownCleave == (cleave ? 1 : 0), "client sees exactly the inherited combat keywords");
            Core2026Proof.Check(!game.PowerHistory.Full.OfType<PowerHistoryShowEntity>().Select(row => row.Entity)
                .Any(entity => entity.Tags.TryGetValue(GameTag.ATTACHED, out int attached) && attached == beast.Id
                    && Cards.FromId(entity.Name)?.Power?.Enchant?.Effects.Any(effect => effect.Tag == GameTag.LIFESTEAL) == true),
                "Storm publishes no stray Lifesteal enchantment on the Zombeast");
            if (grantLifesteal)
            {
                Play(game, p, "DAL_568ts", beast);
                AssertVisibleAttachment(game, beast, "DAL_568e");
                Core2026Proof.Check(beast.HasLifeSteal && beast[CombatRules.Cleave] == 1,
                    "the same attacking Zombeast has both Lifesteal and Cleave");
            }

            var left = Summon(p.Opponent, "CS2_200");
            var target = Summon(p.Opponent, "EX1_007");
            var right = Summon(p.Opponent, "CS2_200");
            var distant = Summon(p.Opponent, "CS2_200");
            left.BaseHealth = right.BaseHealth = 20;
            p.Hero.TakeDamage(p.Opponent.Hero, 25);
            int attack = beast.AttackDamage;
            Attack(game, beast, target);
            Core2026Proof.Check(target.Zone == p.Opponent.GraveyardZone && (cleave ? left.Damage == attack && right.Damage == attack
                : left.Damage == 0 && right.Damage == 0) && distant.Damage == 0,
                "Storm attack kills its target and cleaves only immediate neighbors when inherited");
            int expectedHealing = printedLifesteal || grantLifesteal ? attack * (cleave ? 3 : 1) : 0;
            Core2026Proof.Check(p.Hero.Damage == 25 - expectedHealing,
                "Storm Lifesteal heals from the main hit and both adjacent hits in the same attack");

            if (first == "EDR_849" && beast.Zone == p.BoardZone)
            {
                var later = (Minion)Play(game, p, "CS2_182");
                Core2026Proof.Check(BonusEffectsProof.Count(later) == 1, "Raptor component grants a Bonus Effect to a later minion");
            }
        }
        Console.WriteLine("PASS Storm Zombeast: printed Lifesteal, Lifesteal across three Cleave hits, Prepare hand action and client-visible attachments");
    }

    private static void AssertVisibleAttachment(Game game, IPlayable target, string id)
    {
        var attachment = target.AppliedEnchantments.Single(effect => effect.Card.Id == id);
        Core2026Proof.Check(attachment.Target == target && game.PowerHistory.Full.OfType<PowerHistoryShowEntity>()
            .Any(row => row.Entity.Id == attachment.Id && row.Entity.Name == id && row.Entity.Tags[GameTag.ATTACHED] == target.Id),
            $"{id} is attached to the Zombeast and published to the client");
    }
}
