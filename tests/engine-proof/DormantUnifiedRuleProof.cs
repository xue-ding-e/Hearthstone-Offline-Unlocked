using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.Conditions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

// Shared Dormant lifecycle for CORE_BT_156, EDR_469, and Watfin's behaviour copies of MEND_040 (#328).
// #289 stays open until Imprisoned Felmaw (BT_211) is admitted in its Wild wave.
internal static class DormantUnifiedRuleProof
{
    private const GameTag EntryTurn = (GameTag)32005;

    private static Game NewGame() => new Game(new GameConfig { RandomSeed = 23, StartPlayer = 1, Shuffle = false,
        SkipMulligan = true, History = true, Logging = false,
        Player1HeroClass = CardClass.WARRIOR, Player2HeroClass = CardClass.WARRIOR });

    [GroupProof("dormant-unified-rule")]
    internal static void Run()
    {
        Definitions();
        BehaviourCopy();
        Vilefiend();
        VilefiendRushOnAwakening();
        Sprite();
        HelperlessTimedCondition();
        TimedListenerCopy();
        TimedListenerTransfer();
        Console.WriteLine("PASS dormant unified rule: behaviour copy, timed sleep, Sprite hero-power wake, helperless predicate wake, timed listener copy and transfer");
    }

    private static void Definitions()
    {
        var vilefiend = Cards.FromId("CORE_BT_156");
        var sprite = Cards.FromId("EDR_469");
        Core2026Proof.Check(vilefiend.Dormant != null && vilefiend.Dormant.Turns == 2, "Imprisoned Vilefiend carries a 2-start DormantDefinition");
        Core2026Proof.Check(sprite.Dormant != null && sprite.Dormant.Turns == null, "Slumbering Sprite carries an external-condition DormantDefinition");
        Core2026Proof.Check(Cards.FromId("EDR_469e").Power.Trigger != null, "Sprite condition helper keeps its INSPIRE awaken trigger");
    }

    private static void HelperlessTimedCondition()
    {
        var game = NewGame(); game.StartGame();
        var p = game.CurrentPlayer;
        var card = Cards.FromId("CS2_231").Clone();
        card.Dormant = new DormantDefinition(2, null,
            awakenCondition: new SelfCondition(m => m.Controller.BoardZone.Count == 2));
        var sleeper = Entity.FromCard(p, card, zone: p.BoardZone) as Minion;
        game.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(sleeper.IsDormant && DormantRules.TurnsRemaining(sleeper) == 2
            && sleeper.AppliedEnchantments?.Count is null or 0, "helperless minion sleeps while its predicate is false");
        Summon(p, "CS2_182");
        Core2026Proof.Check(!sleeper.IsDormant && !sleeper.Untouchable && DormantRules.TurnsRemaining(sleeper) == 0,
            "helperless timed minion wakes during aura processing when its predicate becomes true");
    }

    private static void TimedListenerCopy()
    {
        var game = NewGame(); game.StartGame();
        var p = game.CurrentPlayer;
        var card = Cards.FromId("EDR_979").Clone();
        card.Dormant = new DormantDefinition(2, null, "EDR_979e2");
        var sleeper = (Minion)Entity.FromCard(p, card, zone: p.BoardZone);
        var listener = sleeper.AppliedEnchantments.Single();

        new SummonCopyTask(EntityType.TARGET).Process(game, p, p.Hero, sleeper);
        var copy = p.BoardZone.Slots.OfType<Minion>().Single(m => m != sleeper);
        var copyListener = copy.AppliedEnchantments?.SingleOrDefault();
        Core2026Proof.Check(copy.IsDormant && DormantRules.TurnsRemaining(copy) == 2
            && copyListener?.Card.Id == "EDR_979e2" && copyListener.Id != listener.Id
            && copyListener.Target == copy && copyListener.ActivatedTrigger != null,
            "summon-copy of timed sleeper attaches its own active Dormant listener");
        // Give the listeners cards to draw so fatigue does not absorb their armor.
        for (int i = 0; i < 2; i++)
            Entity.FromCard(p, Cards.FromId("CS2_182"), zone: p.DeckZone);
        End(game);
        Core2026Proof.Check(p.Hero.Armor == 6, "both timed sleepers grant armor at the owner's turn end");
    }

    private static void TimedListenerTransfer()
    {
        var game = NewGame(); game.StartGame();
        var owner = game.CurrentPlayer;
        var recipient = owner.Opponent;
        var card = Cards.FromId("EDR_979").Clone();
        card.Dormant = new DormantDefinition(2, null, "EDR_979e2");
        var sleeper = (Minion)Entity.FromCard(owner, card, zone: owner.BoardZone);
        var listener = sleeper.AppliedEnchantments.Single();

        End(game);
        var draw = Entity.FromCard(recipient, Cards.FromId("CS2_182"), zone: recipient.DeckZone);
        new ControlTask(EntityType.TARGET).Process(game, recipient, recipient.Hero, sleeper);
        Core2026Proof.Check(sleeper.Controller == recipient && sleeper.IsDormant
            && DormantRules.TurnsRemaining(sleeper) == 2, "control transfer preserves the timed sleep");
        End(game);
        Core2026Proof.Check(recipient.Hero.Armor == 3 && draw.Zone == recipient.HandZone,
            "transferred sleeper grants armor and draws at its new controller's first turn end");
        Core2026Proof.Check(sleeper.AppliedEnchantments.Single() == listener && listener.Controller == recipient,
            "control transfer rebinds the existing Dormant listener");
    }

    // #328: Watfin.Offers builds its suspicious offer as new Card(...) + UseBehaviourFrom(original); the copy must
    // keep the original's Dormant definition or a copied Ash Worm would enter play active.
    private static void BehaviourCopy()
    {
        var original = Cards.FromId("MEND_040");
        Core2026Proof.Check(original.Dormant != null && original.Dormant.AwakenCondition != null, "Ash Worm sleeps until the board is full");
        var tags = new Dictionary<GameTag, int>(original.Tags);
        tags.Remove(GameTag.COLLECTIBLE);
        var raw = tags.Select(x => new Tag(x.Key, x.Value)).ToArray();
        var custom = new Card("JAIL_EVENT_100t", 133446, raw, new Dictionary<PlayReq, int>(),
            original.Entourage.ToArray(), original.RefTags.Select(x => new Tag(x.Key, x.Value)).ToArray(), preserveText: true);
        custom.Implemented = true; custom.UseBehaviourFrom(original);
        Core2026Proof.Check(custom.Dormant == original.Dormant, "UseBehaviourFrom copies the Dormant definition (#328)");

        var game = NewGame(); game.StartGame();
        var p = game.Player1;
        p.BaseMana = 10; p.UsedMana = 0;
        var worm = (Minion)Entity.FromCard(p, custom);
        Generic.SummonBlock(game, worm, -1, null);
        game.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(worm.IsDormant && worm.Untouchable && worm[GameTag.DORMANT] == 1, "behaviour-copied Ash Worm enters Dormant");
        Core2026Proof.Check(!p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK && t.Source?.Id == worm.Id),
            "sleeping copy cannot attack");
        while (!p.BoardZone.IsFull) Summon(p, "CS2_182");
        game.DeathProcessingAndAuraUpdate();
        Core2026Proof.Check(!worm.IsDormant && !worm.Untouchable, "Ash Worm wakes when the board fills");
    }

    // Vilefiend displays its timer directly on the minion.
    private static void Vilefiend()
    {
        var game = NewGame(); game.StartGame();
        var p = game.Player1;
        p.BaseMana = 10; p.UsedMana = 0;
        var m = (Minion)Add(p, "CORE_BT_156");
        PlayEntity(game, p, m);
        Core2026Proof.Check(m.IsDormant && DormantRules.HasState(m) && m[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2,
            "Vilefiend sleeps two owner starts through DormantRules");
        Core2026Proof.Check(m.AppliedEnchantments?.Count is null or 0, "Vilefiend uses its own timer without a helper");
        End(game);
        Core2026Proof.Check(m[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2, "opponent start does not tick");
        End(game);
        Core2026Proof.Check(m[GameTag.TAG_SCRIPT_DATA_NUM_1] == 1 && m.IsDormant, "first owner start ticks to one");
        End(game); End(game);
        Core2026Proof.Check(!m.IsDormant, "second owner start awakens");
        // Clone parity for the migrated sleeper.
        var cloneGame = NewGame(); cloneGame.StartGame();
        var q = cloneGame.Player1;
        q.BaseMana = 10; q.UsedMana = 0;
        var sleeper = (Minion)Add(q, "CORE_BT_156");
        PlayEntity(cloneGame, q, sleeper);
        End(cloneGame);
        var clone = cloneGame.CloneExact(history: true);
        End(clone); End(clone); End(clone); End(clone);
        Core2026Proof.Check(!((Minion)clone.IdEntityDic[sleeper.Id]).IsDormant && sleeper.IsDormant && sleeper[GameTag.TAG_SCRIPT_DATA_NUM_1] == 2,
            "cloned Vilefiend wakes independently while the source keeps its clock");
    }

    private static void VilefiendRushOnAwakening()
    {
        foreach (bool replace in new[] { false, true })
        {
            var game = NewGame(); game.StartGame();
            var owner = game.Player1;
            var original = Summon(owner, "CS2_182");
            var card = Cards.FromId("CORE_BT_156");
            Minion sleeper;
            if (replace)
            {
                sleeper = (Minion)Entity.FromCard(owner, card);
                owner.BoardZone.Replace(original, sleeper);
            }
            else
                sleeper = (Minion)Generic.ChangeEntityBlock(owner, original, card, true);

            var path = replace ? "replacement" : "transform";
            Core2026Proof.Check(sleeper.IsDormant && sleeper.IsRush && sleeper[EntryTurn] == game.Turn,
                $"{path} initializes Vilefiend's sleep and records its entry turn");
            Core2026Proof.Check(sleeper[GameTag.ATTACKABLE_BY_RUSH] == 0 && !game.RushMinions.Contains(sleeper.Id),
                $"{path} leaves sleeping Vilefiend out of Rush state");
            End(game); End(game);
            Core2026Proof.Check(sleeper.IsDormant && sleeper[GameTag.ATTACKABLE_BY_RUSH] == 0 && !game.RushMinions.Contains(sleeper.Id),
                $"{path} keeps Rush inactive after the first tick");
            End(game); End(game);
            Core2026Proof.Check(!sleeper.IsDormant && sleeper[GameTag.ATTACKABLE_BY_RUSH] == 1
                && game.RushMinions.Count(id => id == sleeper.Id) == 1,
                $"{path} registers Vilefiend for Rush on awakening");
            owner.SetasideZone.Add(owner.BoardZone.Remove(sleeper));
            Core2026Proof.Check(sleeper[EntryTurn] == 0, $"{path} clears Dormant entry turn on leaving play");
        }
    }

    // The external-condition sleeper wakes from its INSPIRE helper through DormantRules.Awaken.
    private static void Sprite()
    {
        var game = NewGame(); game.StartGame();
        var p = game.Player1;
        p.BaseMana = 10; p.UsedMana = 0;
        var m = (Minion)Add(p, "EDR_469");
        PlayEntity(game, p, m);
        Core2026Proof.Check(m.IsDormant && DormantRules.HasState(m), "Sprite sleeps through DormantRules");
        var helper = m.AppliedEnchantments.SingleOrDefault(e => e.Card.Id == "EDR_469e");
        Core2026Proof.Check(helper != null && helper.ActivatedTrigger != null && helper.Target == m && helper.Creator == m,
            "Sprite INSPIRE helper attached to its parent");
        End(game); End(game);
        p.UsedMana = 0;
        Core2026Proof.Check(game.Process(HeroPowerTask.Any(p)), "owner hero power accepted");
        Core2026Proof.Check(!m.IsDormant && !(m.AppliedEnchantments?.Any(e => e.Card.Id == "EDR_469e") ?? false),
            "successful owner power awakens the Sprite and retires the helper");
    }
}
