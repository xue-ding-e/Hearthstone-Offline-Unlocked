using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

// Issue #361: a Choose One MINION's options resolve as battlecries, so Elusive (CANT_BE_TARGETED_BY_SPELLS) must not
// block targeting them (retail: ordinary battlecries target Faerie Dragon fine). Choose One SPELL options stay
// spell-targeted and Elusive keeps blocking them. The option entity's PARENT_CARD points at a MINION parent.
internal static class ChooseOneElusiveProof
{
    private static Game NewGame(bool history = true) => new Game(new GameConfig { RandomSeed = 7, StartPlayer = 1, Shuffle = false,
        SkipMulligan = true, History = history, Logging = false,
        Player1HeroClass = CardClass.DRUID, Player2HeroClass = CardClass.WARRIOR });

    [GroupProof("choose-one-elusive")]
    internal static void Run()
    {
        int minionParents = 0, spellParents = 0, minionOptions = 0, spellOptions = 0;
        foreach (var card in Cards.All)
        {
            if (!card.ChooseOne || !card.Implemented) continue;
            var game = NewGame(); game.StartGame();
            var control = (Minion)Entity.FromCard(game.Player2, Cards.FromId("CS2_182"), zone: game.Player2.BoardZone);
            var faerie = (Minion)Entity.FromCard(game.Player2, Cards.FromId("NEW1_023"), zone: game.Player2.BoardZone);
            game.DeathProcessingAndAuraUpdate();
            Core2026Proof.Check(faerie.Card.CantBeTargetedBySpells && !control.Card.CantBeTargetedBySpells, "Elusive fixture pair");
            var parent = Entity.FromCard(game.Player1, card, zone: game.Player1.SetasideZone);
            Core2026Proof.Check(parent.ChooseOnePlayables != null && parent.ChooseOnePlayables.Length >= 2,
                "choose one options materialized: " + card.Id);
            foreach (var option in parent.ChooseOnePlayables)
            {
                if (option == null) continue;
                bool controlValid = option.IsValidPlayTarget(control);
                bool faerieValid = option.IsValidPlayTarget(faerie);
                if (card.Type == CardType.MINION)
                {
                    minionOptions++;
                    // A battlecry option that could target a plain minion must also target the Elusive one.
                    Core2026Proof.Check(!controlValid || faerieValid, "Choose One minion option blocked by Elusive: " + card.Id + "/" + option.Card.Id);
                }
                else
                {
                    spellOptions++;
                    // Spell options keep the Elusive gate.
                    Core2026Proof.Check(!controlValid || !faerieValid, "Choose One spell option bypassed Elusive: " + card.Id + "/" + option.Card.Id);
                }
            }
            if (card.Type == CardType.MINION) minionParents++; else spellParents++;
        }
        Core2026Proof.Check(minionParents >= 20 && spellParents >= 10,
            $"Choose One corpus swept (minion parents {minionParents}, spell parents {spellParents})");
        Core2026Proof.Check(minionOptions > minionParents * 2 - 1 && spellOptions > 0, "options inspected on both sides");
        PlayedKeeper(history: true, transform: false);
        PlayedKeeper(history: true, transform: true);
        PlayedKeeper(history: false, transform: true);
        CombinedWrath(fandralAura: false);
        CombinedWrath(fandralAura: true);
        TargetlessLivingRootsWithFandral();
        StaleLivingRootsOption();
        LivingRootsBranches();
        RepeatedLivingRootsWithFandral();
        AutoplayCombinedPowerOfTheWild();
        IndependentOptionTags();
        Console.WriteLine($"PASS choose one elusive: {minionParents} minion parents ({minionOptions} options) target NEW1_023; " +
            $"{spellParents} spell parents ({spellOptions} options) stay Elusive-blocked; Keeper Moonfire plays through");
    }

    // End to end: Keeper of the Grove picking Moonfire deals 2 to Faerie Dragon (#361's report).
    private static void PlayedKeeper(bool history, bool transform)
    {
        var game = NewGame(history); game.StartGame();
        var p = game.Player1;
        p.BaseMana = 10; p.UsedMana = 0;
        var faerie = (Minion)Entity.FromCard(game.Player2, Cards.FromId("NEW1_023"), zone: game.Player2.BoardZone);
        game.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(faerie.Untouchable == false && faerie.Card.CantBeTargetedBySpells, "Faerie Dragon is Elusive, not Untouchable");
        var keeper = transform
            ? Generic.ChangeEntityBlock(p, Add(p, "CS2_182"), Cards.FromId("EX1_166"), true)
            : Add(p, "EX1_166");
        Core2026Proof.Check(keeper.ChooseOnePlayables.All(option => option[GameTag.PARENT_CARD] == keeper.Id),
            $"Keeper options carry parent ID (history {history}, transform {transform})");
        var moonfire = p.Options().OfType<PlayCardTask>().FirstOrDefault(t =>
            t.Source?.Id == keeper.Id && t.ChooseOne == 1 && t.Target?.Id == faerie.Id);
        Core2026Proof.Check(moonfire != null, "Controller.Options offers Keeper Moonfire on Faerie Dragon");
        Core2026Proof.Check(game.Process(moonfire), "offered Keeper Moonfire on Faerie Dragon accepted");
        Core2026Proof.Check(faerie.Damage == 2, "Moonfire option dealt 2 to Faerie Dragon");
        // Use a fresh target so failure specifically tests Elusive.
        var elusive = Summon(p.Opponent, "NEW1_023");
        var plain = Summon(p.Opponent, "CS2_182");
        var wrath = Add(p, "EX1_154");
        var wrathOptions = p.Options().OfType<PlayCardTask>().Where(t => t.Source?.Id == wrath.Id).ToArray();
        Core2026Proof.Check(wrathOptions.Any(t => t.Target?.Id == plain.Id)
            && wrathOptions.All(t => t.Target?.Id != elusive.Id), "Wrath options still exclude Elusive targets");
        var bolt = Add(p, "CS2_029");
        Core2026Proof.Check(!game.Process(PlayCardTask.SpellTarget(p, bolt, elusive)), "Fireball still cannot target Faerie Dragon");
    }

    private static void CombinedWrath(bool fandralAura)
    {
        var game = NewGame(); game.StartGame();
        var p = game.CurrentPlayer;
        p.BaseMana = 10; p.UsedMana = 0;
        var elusive = fandralAura ? Summon(p, "CORE_OG_044") : Summon(p.Opponent, "NEW1_023");
        var wrath = Add(p, "CORE_EX1_154");
        var draw = Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.DeckZone);
        if (fandralAura)
        {
            elusive[GameTag.CANT_BE_TARGETED_BY_SPELLS] = 1;
            elusive[GameTag.CANT_BE_TARGETED_BY_HERO_POWERS] = 1;
            Core2026Proof.Check(p.ChooseBoth && wrath[GameTag.CHOOSE_BOTH] == 0, "Fandral gives Wrath Choose Both through the controller aura");
        }
        else
        {
            Generic.AddEnchantmentBlock(game, Cards.FromId("JAIL_861e"), p.Hero, wrath);
            Core2026Proof.Check(wrath[GameTag.CHOOSE_BOTH] == 1, "Noxious Bribe marks Wrath with Choose Both");
        }
        Core2026Proof.Check(!p.Options().OfType<PlayCardTask>().Any(t => t.Source?.Id == wrath.Id),
            $"Controller.Options omits combined Wrath when {elusive.Card.Name} is the only minion");
        Core2026Proof.Check(!game.Process(PlayCardTask.Spell(p, wrath)) && wrath.Zone == p.HandZone
            && p.UsedMana == 0 && draw.Zone == p.DeckZone,
            "engine rejects targetless combined Wrath without spending mana or drawing");

        var yeti = Summon(p.Opponent, "CS2_182");
        var options = p.Options().OfType<PlayCardTask>().Where(t => t.Source?.Id == wrath.Id).ToArray();
        Core2026Proof.Check(options.Length == 1 && options[0].Target?.Id == yeti.Id,
            "combined Wrath offers only the ordinary minion");
        Core2026Proof.Check(!game.Process(PlayCardTask.SpellTarget(p, wrath, elusive)) && elusive.Damage == 0,
            $"engine rejects combined Wrath targeting Elusive {elusive.Card.Name}");
        PlayEntity(game, p, wrath, yeti);
        Core2026Proof.Check(yeti.Damage == 4 && draw.Zone == p.HandZone,
            "combined Wrath resolves both branches on a legal target");
    }

    private static void TargetlessLivingRootsWithFandral()
    {
        var game = NewGame(); game.StartGame();
        var p = game.CurrentPlayer;
        p.BaseMana = 10; p.UsedMana = 0;
        Summon(p, "CORE_OG_044");
        var roots = Add(p, "CORE_AT_037");
        Core2026Proof.Check(p.ChooseBoth && roots[GameTag.CHOOSE_BOTH] == 0,
            "Fandral gives Living Roots Choose Both through the controller aura");
        Core2026Proof.Check(!game.Process(PlayCardTask.Spell(p, roots, chooseOne: 2))
            && roots.Zone == p.HandZone && p.UsedMana == 0 && p.BoardZone.Count == 1,
            "Fandral rejects targetless Living Roots with the Sapling option without spending mana or summoning");
    }

    private static void StaleLivingRootsOption()
    {
        var game = NewGame(); game.StartGame();
        var p = game.CurrentPlayer;
        p.BaseMana = 10; p.UsedMana = 0;
        var fandral = Summon(p, "CORE_OG_044");
        var roots = Add(p, "CORE_AT_037");
        var enemy = p.Opponent.Hero;
        int damage = enemy.Damage;
        var option = p.Options().OfType<PlayCardTask>().SingleOrDefault(t => t.Source == roots && t.Target == enemy);
        Core2026Proof.Check(p.ChooseBoth && option is { SkipPrePhase: true, ChooseOne: <= 0 },
            "Controller.Options offers targeted combined Living Roots with skipPrePhase");
        option.ChooseOne = 0;
        Kill(game, fandral);
        Core2026Proof.Check(!p.ChooseBoth, "Fandral's death removes Choose Both");
        Core2026Proof.Check(!game.Process(option) && roots.Zone == p.HandZone && p.UsedMana == 0
            && enemy.Damage == damage && p.BoardZone.IsEmpty,
            "Living Roots rejects the stale Choose Both option before payment");
    }

    private static void LivingRootsBranches()
    {
        var game = NewGame(); game.StartGame();
        var p = game.CurrentPlayer;
        p.BaseMana = 10; p.UsedMana = 0;
        var enemy = p.Opponent.Hero;
        int damage = enemy.Damage;
        var roots = Add(p, "CORE_AT_037");
        foreach (int branch in new[] { 0, 3 })
            Core2026Proof.Check(!game.Process(PlayCardTask.SpellTarget(p, roots, enemy, chooseOne: branch))
                && roots.Zone == p.HandZone && p.UsedMana == 0 && enemy.Damage == damage && p.BoardZone.IsEmpty,
                $"Living Roots rejects branch {branch} without Choose Both before payment");
        Core2026Proof.Check(!game.Process(PlayCardTask.SpellTarget(p, roots, enemy, chooseOne: 3, skipPrePhase: true))
            && roots.Zone == p.HandZone && p.UsedMana == 0 && enemy.Damage == damage && p.BoardZone.IsEmpty,
            "Living Roots rejects out-of-range branch 3 with skipPrePhase before payment");
        Core2026Proof.Check(game.Process(PlayCardTask.SpellTarget(p, roots, enemy, chooseOne: 1))
            && p.UsedMana == 1 && enemy.Damage == damage + 2 && p.BoardZone.IsEmpty,
            "Living Roots branch 1 deals damage");
        Core2026Proof.Check(game.Process(PlayCardTask.Spell(p, Add(p, "CORE_AT_037"), chooseOne: 2))
            && p.UsedMana == 2 && enemy.Damage == damage + 2 && p.BoardZone.Count == 2,
            "Living Roots branch 2 summons two Saplings");

        foreach (int branch in new[] { 1, 2 })
        {
            p.UsedMana = 0;
            var minion = Add(p, "JAIL_455");
            var side = branch == 1 ? p : p.Opponent;
            Core2026Proof.Check(EitherSideRules.Supports(minion.Card)
                && game.Process(PlayCardTask.Any(p, minion, chooseOne: branch, zonePosition: 0))
                && minion.Zone == side.BoardZone, $"either-side branch {branch} plays onto the selected board");
        }
    }

    private static void RepeatedLivingRootsWithFandral()
    {
        foreach (int branch in new[] { 0, 2 })
        {
            var game = NewGame(); game.StartGame();
            var p = game.CurrentPlayer;
            Summon(p, "CORE_OG_044");
            Play(game, p, "EDR_464");
            p.UsedMana = 0;
            var roots = Add(p, "CORE_AT_037");
            var target = p.Opponent.Hero;
            int damage = target.Damage;
            Core2026Proof.Check(game.Process(PlayCardTask.SpellTarget(p, roots, target, chooseOne: branch))
                && target.Damage == damage + 4 && p.UsedMana == 1 && p.BoardZone.Count == 6,
                $"Tyrande repeats both Living Roots effects on the surviving target with Fandral (branch {branch})");
        }
    }

    private static void AutoplayCombinedPowerOfTheWild()
    {
        var game = NewGame(); game.StartGame();
        var p = game.CurrentPlayer;
        var yeti = Summon(p, "CS2_182");
        var spell = Add(p, "EX1_160");
        spell[GameTag.CHOOSE_BOTH] = 1;
        var random = game.Random.CaptureState();
        Core2026Proof.Check(!p.ChooseBoth && AutoPlayRules.Play(spell, p.Hero)
            && game.Random.CaptureState().Equals(random), "locally combined Power of the Wild autoplays without a branch roll");
        var effect = game.PowerHistory.Full.OfType<PowerHistoryEffectPlayStart>().Single(e => e.Source == spell.Id);
        Core2026Proof.Check(game.PowerHistory.AutoChoiceOf(effect) is { LegalTargets: 0, Mode: 0, ModeCardId: null, ModeRandom: false },
            "locally combined Power of the Wild records no selected mode");
        Core2026Proof.Check(yeti.AttackDamage == 5 && yeti.Health == 6 && p.BoardZone.AnyInteractable(m => m.Card.Id == "EX1_160t"),
            "autoplay resolves both Power of the Wild effects");
    }

    private static void IndependentOptionTags()
    {
        foreach (var (id, count) in new[] { ("EX1_166", 2), ("TRL_343", 4) })
        foreach (bool transform in new[] { true, false })
        {
            var game = NewGame(); game.StartGame();
            var p = game.CurrentPlayer;
            var parent = transform ? Generic.ChangeEntityBlock(p, Add(p, "CS2_182"), Cards.FromId(id), true) : Add(p, id);
            var options = parent.ChooseOnePlayables;
            Core2026Proof.Check(options.Length == count && options.All(o => o[GameTag.ENTITY_ID] == o.Id)
                && options.Select(o => o.Id).Distinct().Count() == count,
                $"{id} options have distinct ENTITY_ID tags (transform {transform})");
            foreach (var option in options)
                option[GameTag.CARD_TARGET] = option.Id;
            Core2026Proof.Check(options.All(o => o[GameTag.CARD_TARGET] == o.Id),
                $"{id} options have independent CARD_TARGET tags (transform {transform})");
        }
    }
}
