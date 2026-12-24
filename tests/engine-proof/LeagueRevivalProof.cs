using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Identity;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

// The League of Explorers: Revived! (Adventure 581, Scenario 3458): Madame Lazul (DAL_729) and all 5 boss encounters.
internal static class LeagueRevivalProof
{
    private static void Check(bool value, string message) => Core2026Proof.Check(value, "league revival: " + message);

    private static Game StartEncounter(string p2Hero, int p2Health = 30, bool coop = false,
        string[] p2Board = null, string[] p1Deck = null, string[] p2Deck = null, int seed = 17)
    {
        var config = new GameConfig {
            StartPlayer = 1,
            Player1HeroClass = CardClass.DRUID,
            Player1HeroCard = Cards.FromId("TB_LEAGUE_REVIVAL_Elise"),
            Player1StartingHealth = 30,
            Player1Deck = (p1Deck ?? Enumerable.Repeat("CS2_182", 20)).Select(Cards.FromId).ToList(),
            Player2HeroClass = Cards.FromId(p2Hero).Class == CardClass.INVALID ? CardClass.NEUTRAL : Cards.FromId(p2Hero).Class,
            Player2HeroCard = Cards.FromId(p2Hero),
            Player2StartingHealth = p2Health,
            Player2Deck = (p2Deck ?? Enumerable.Repeat("CS2_120", 20)).Select(Cards.FromId).ToList(),
            Player2StartingBoard = p2Board,
            Shuffle = false, SkipMulligan = true, History = true, RandomSeed = seed, SkipCoin = true, Coop = coop,
            PoolFormat = GenerationFormat.Wild,
        };
        var game = new Game(config);
        game.StartGame();
        return game;
    }

    private static void GiveMana(Controller c, int mana = 10)
    {
        c.BaseMana = mana;
        c.UsedMana = 0;
    }

    private static void MadameLazul()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_Terraviss");
        GiveMana(game.Player1);
        new SummonTask("ULD_309").Process(game, game.Player1, game.Player1.Hero, null);
        foreach (var e in game.Player2.HandZone.ToList()) game.Player2.HandZone.Remove(e);
        string[] oppCards = { "CS2_029", "CS2_024", "EX1_277" };
        foreach (string id in oppCards)
            Generic.AddHandPhase(game.Player2, Entity.FromCard(game.Player2, Cards.FromId(id)));
        int oppBefore = game.Player2.HandZone.Count;

        var lazul = Entity.FromCard(game.Player1, Cards.FromId("DAL_729"));
        Generic.AddHandPhase(game.Player1, lazul);
        int handBefore = game.Player1.HandZone.Count;

        game.Process(PlayCardTask.Minion(game.Player1, (IPlayable)lazul, 0));
        var view = game.GetPendingDecisions().FirstOrDefault();
        Check(view != null && view.Options.Count == 3,
            $"Madame Lazul opens a 3-card Discover decision (options={(view == null ? "null" : view.Options.Count.ToString())})");
        var answer = new SabberStoneCore.Model.Decisions.DecisionAnswer(view.Id, view.ControllerId, new[] { view.Options[0].OptionId });
        Check(game.TryAnswer(answer, out string err), "Madame Lazul Discover answer accepted: " + err);
        Check(!game.Resolution.HasSuspendedEffect, "Madame Lazul suspended decision clears after answer");

        Check(game.Player2.HandZone.Count == oppBefore, "Madame Lazul copies without removing from opponent hand");
        Check(game.Player1.HandZone.Count == handBefore,
            $"Madame Lazul adds 1 discovered copy to player hand (before={handBefore}, after={game.Player1.HandZone.Count}, cards={string.Join(",", game.Player1.HandZone.Select(e => e.Card.Id))})");
        var copied = game.Player1.HandZone.LastOrDefault(e => oppCards.Contains(e.Card.Id));
        Check(copied != null, "Madame Lazul discovered card matches opponent hand");
        Check(copied != null && copied.Cost == Math.Max(0, copied.Card.Cost - 1),
            $"Madame Lazul triggers Dwarven Archaeologist Discover discount (base={copied?.Card.Cost}, actual={copied?.Cost})");

        // Hand-to-hand copy preserves handbuffs, cost reductions and duplicate printings in the opponent's hand.
        var buffedGame = StartEncounter("TB_LEAGUE_REVIVAL_Terraviss");
        GiveMana(buffedGame.Player1);
        new SummonTask("ULD_309").Process(buffedGame, buffedGame.Player1, buffedGame.Player1.Hero, null);
        foreach (var e in buffedGame.Player2.HandZone.ToList()) buffedGame.Player2.HandZone.Remove(e);
        var buffedYeti = (Minion)Entity.FromCard(buffedGame.Player2, Cards.FromId("CS2_182"));
        Generic.AddHandPhase(buffedGame.Player2, buffedYeti);
        buffedYeti.AttackDamage += 2;
        buffedYeti.BaseHealth += 2;
        ((Playable)buffedYeti).SetCostValue(2, persistent: false);
        var secondYeti = (Minion)Entity.FromCard(buffedGame.Player2, Cards.FromId("CS2_182"));
        Generic.AddHandPhase(buffedGame.Player2, secondYeti);
        var lazul2 = Entity.FromCard(buffedGame.Player1, Cards.FromId("DAL_729"));
        Generic.AddHandPhase(buffedGame.Player1, lazul2);
        buffedGame.Process(PlayCardTask.Minion(buffedGame.Player1, (IPlayable)lazul2, 0));
        var view2 = buffedGame.GetPendingDecisions().FirstOrDefault();
        Check(view2 != null && view2.Options.Count == 2,
            $"Madame Lazul exposes duplicate hand printings as distinct choices (options={view2?.Options.Count})");
        var buffedOpt = view2.Options.First(o => buffedGame.IdEntityDic[o.OptionId] is Minion m && m.AttackDamage == 6);
        Check(buffedGame.TryAnswer(new SabberStoneCore.Model.Decisions.DecisionAnswer(view2.Id, view2.ControllerId, new[] { buffedOpt.OptionId }), out string err2),
            "Madame Lazul buffed copy choice accepted: " + err2);
        var handCopy = buffedGame.Player1.HandZone.OfType<Minion>().Last(m => m.Card.Id == "CS2_182");
        Check(handCopy.AttackDamage == 6 && handCopy.Health == 7 && handCopy.Cost == 1,
            $"Madame Lazul preserves handbuffs and discounts while stacking Archaeologist (got {handCopy.AttackDamage}/{handCopy.Health} cost {handCopy.Cost})");
    }

    private static void Terraviss()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_Terraviss", 30);
        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);
        Check(game.Player2.Hero.Weapon == null, "Terraviss starts unarmed");

        var rawWild = Cards.RandomPool(game, PoolDestination.Other, game.Player2.Hero.HeroPower, game.Player2).All
            .Where(c => c.Collectible && c.Type == CardType.WEAPON && c.Implemented)
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .ToList();
        var allowed = rawWild.Distinct(CardIdentity.Comparer).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        Check(allowed.Contains("GVG_043") || allowed.Count > 50,
            $"Terraviss Wild pool includes Wild-era weapons (count={allowed.Count})");
        Check(allowed.Count <= rawWild.Count, "Terraviss Wild pool deduplicates reprints by CardIdentity");
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player2.Hero.Weapon != null, "Terraviss Hero Power equips a weapon when unarmed");
        Check(allowed.Contains(game.Player2.Hero.Weapon.Card.Id),
            $"Terraviss Hero Power equips from the Wild match weapon pool ({game.Player2.Hero.Weapon.Card.Id})");
        int atkBefore = game.Player2.Hero.Weapon.AttackDamage;

        game.Process(EndTurnTask.Any(game.Player2));
        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player2.Hero.Weapon != null && game.Player2.Hero.Weapon.AttackDamage == atkBefore + 1,
            "Terraviss Hero Power buffs existing weapon by +1 Attack");
    }

    private static void BuriedFinley()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_FinleySandHero", 40,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_FinleySandPile" }, p2Deck: Array.Empty<string>());
        Check(game.Player2.Hero.IsImmune, "Buried Finley is Immune while Pile of Sand is on board");
        Check(BossRules.DrawsNothing(game.Player2), "Buried Finley does not draw cards");

        var pile = game.Player2.BoardZone.First(m => m.Card.Id == "TB_LEAGUE_REVIVAL_FinleySandPile");
        pile.ToBeDestroyed = true;
        game.DeathProcessingAndAuraUpdate();
        Check(!game.Player2.Hero.IsImmune, "Buried Finley loses Immunity once Pile of Sand dies");
        Check(game.Player2.BoardZone.Count == 1, "Pile of Sand Deathrattle summons a minion from the sand pool");

        new SummonTask("CS2_182").Process(game, game.Player1, game.Player1.Hero, null);
        new SummonTask("CS2_182").Process(game, game.Player2, game.Player2.Hero, null);
        var eliseMinion = game.Player1.BoardZone.Single(m => m.Card.Id == "CS2_182");
        var finleyMinion = game.Player2.BoardZone.Last(m => m.Card.Id == "CS2_182");
        int eliseHpBefore = eliseMinion.Health;
        int finleyHpBefore = finleyMinion.Health;

        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(eliseMinion.Health == eliseHpBefore - 1 && finleyMinion.Health == finleyHpBefore - 1,
            $"Shifting Sands deals 1 damage to minions on both boards (elise={eliseHpBefore}->{eliseMinion.Health}, finley={finleyHpBefore}->{finleyMinion.Health})");
        Check(game.Player2.BoardZone.Any(m => m.Card.Id == "TB_LEAGUE_REVIVAL_FinleySandPile") && game.Player2.Hero.IsImmune,
            "Shifting Sands summons a Pile of Sand and restores Finley Immunity");

        new SummonTask("TB_LEAGUE_REVIVAL_FinleyChest").Process(game, game.Player2, game.Player2.Hero, null);
        var chest = game.Player2.BoardZone.Last(m => m.Card.Id == "TB_LEAGUE_REVIVAL_FinleyChest");
        int eliseHand = game.Player1.HandZone.Count;
        chest.ToBeDestroyed = true;
        game.DeathProcessingAndAuraUpdate();
        string[] marin = { "LOOT_998h", "LOOT_998j", "LOOT_998k", "LOOT_998l" };
        Check(game.Player1.HandZone.Count == eliseHand + 1 && marin.Contains(game.Player1.HandZone.Last().Card.Id),
            "Sandy Chest Deathrattle adds a Marin treasure to Elise's hand");
    }

    private static void SummonPools()
    {
        var dinos = LeagueRevivalCards.DinoPool;
        var sand = LeagueRevivalCards.SandPool;
        Check(dinos.Distinct().Count() == 22 && sand.Distinct().Count() == 7, "distinct Dino Buddies and sand pools");
        foreach (string id in dinos.Concat(sand))
        {
            var card = Cards.FromId(id);
            Check(card.Implemented && card.Type == CardType.MINION, "summonable pool entry " + id);
        }
        Check(dinos.Contains("UNG_810") && dinos.Contains("UNG_082"), "Stegodon and Thunder Lizard in Dino Buddies");
        Check(sand.Contains("GIL_562"), "Vilebrood Skitterer in Pile of Sand");

        var game = StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", coop: true,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" });
        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);
        game.SetRandomSeed(70);
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player2.BoardZone.Single().Card.Id == "UNG_810", "Dino Buddies resolves the Stegodon roll");
    }

    private static void KrushBoardRefill()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", coop: true,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" });
        var krush = game.Player2.BoardZone.Single();
        var elise = game.Player1;
        GiveMana(elise);
        for (int i = 0; i < 7; i++)
            new SummonTask("CS2_182").Process(game, elise, elise.Hero, null);
        var soul = Entity.FromCard(elise, Cards.FromId("EX1_158"));
        Generic.AddHandPhase(elise, soul);
        game.Process(elise.Options().First(t => t.Source == soul));
        game.Process(EndTurnTask.Any(elise));
        Check(game.State != State.COMPLETE && !krush.IsDead && elise.BoardZone.Contains(krush)
            && elise.BoardZone.Count(m => m.Card.Id == "EX1_158t") == 6,
            "Soul of the Forest refills six slots and leaves the seventh for King Krush");
        game.Process(EndTurnTask.Any(game.Player2));
        Check(game.Player2.BoardZone.Contains(krush) && !elise.BoardZone.IsFull, "Krush crosses back and releases the slot");
    }

    private static void BrannCoop()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", 30, coop: true,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" });
        var krush = game.Player2.BoardZone.FirstOrDefault(m => m.Card.Id == "TB_LEAGUE_REVIVAL_BrannBoss");
        Check(krush != null, "King Krush, Untamed starts on Brann's side");
        Check(!CoopRules.BlocksTargetedSpell(krush), "King Krush can be targeted by spells");

        GiveMana(game.Player1);
        var sap = Entity.FromCard(game.Player1, Cards.FromId("EX1_581"));
        Generic.AddHandPhase(game.Player1, sap);
        game.Process(PlayCardTask.Any(game.Player1, (IPlayable)sap, krush));
        Check(game.Player2.BoardZone.Any(m => m.Id == krush.Id)
            && !game.Player2.HandZone.Any(e => e.Id == krush.Id)
            && game.State != State.COMPLETE,
            "Sap cannot bounce tracked co-op boss King Krush to hand");

        int krushHpBefore = krush.Health;
        var fireball = Entity.FromCard(game.Player1, Cards.FromId("CS2_029"));
        Generic.AddHandPhase(game.Player1, fireball);
        game.Process(PlayCardTask.Any(game.Player1, (IPlayable)fireball, krush));
        Check(krush.Health == krushHpBefore - 6, "Targeted damage spells still damage King Krush");

        game.Process(EndTurnTask.Any(game.Player1));
        Check(game.Player1.BoardZone.Any(m => m.Id == krush.Id), "King Krush switches to Elise's side at end of Elise's turn");

        GiveMana(game.Player2);
        int brannBoardBefore = game.Player2.BoardZone.Count;
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player2.BoardZone.Count == brannBoardBefore + 1, "Dino Buddies summons a Dinosaur");

        game.Process(EndTurnTask.Any(game.Player2));
        Check(game.Player2.BoardZone.Any(m => m.Id == krush.Id), "King Krush switches back to Brann's side at end of Brann's turn");

        GiveMana(game.Player1);
        var assassinate = Entity.FromCard(game.Player1, Cards.FromId("CS2_076"));
        Generic.AddHandPhase(game.Player1, assassinate);
        game.Process(PlayCardTask.Any(game.Player1, (IPlayable)assassinate, krush));
        Check(game.State == State.COMPLETE && game.Player1.PlayState == PlayState.WON && game.Player2.PlayState == PlayState.WON,
            "Targeted removal spells still defeat King Krush and win the co-op fight for both Elise and Brann");

        var loss1 = StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", 30, coop: true,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" });
        loss1.Player1.Hero.ToBeDestroyed = true;
        loss1.DeathProcessingAndAuraUpdate();
        loss1.CheckDeadHeroes();
        Check(loss1.State == State.COMPLETE && loss1.Player1.PlayState == PlayState.LOST && loss1.Player2.PlayState == PlayState.LOST,
            "Elise dying loses the co-op fight for both");

        var loss2 = StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", 30, coop: true,
            p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" });
        loss2.Player2.Hero.ToBeDestroyed = true;
        loss2.DeathProcessingAndAuraUpdate();
        loss2.CheckDeadHeroes();
        Check(loss2.State == State.COMPLETE && loss2.Player1.PlayState == PlayState.LOST && loss2.Player2.PlayState == PlayState.LOST,
            "Brann dying loses the co-op fight for both");
    }

    private const string CoopHero = "TB_LEAGUE_REVIVAL_BrannAIHero", KrushId = "TB_LEAGUE_REVIVAL_BrannBoss";

    // Elise casts cardId from her hand at target (when given) with a full Mana pool.
    private static IPlayable Cast(Game game, string cardId, IPlayable target = null, Controller caster = null)
    {
        var c = caster ?? game.Player1;
        GiveMana(c);
        var spell = Entity.FromCard(c, Cards.FromId(cardId));
        Generic.AddHandPhase(c, spell);
        game.Process(PlayCardTask.Any(c, spell, target));
        return spell;
    }

    // The co-op fight with King Krush and an ordinary minion (Chillwind Yeti) on Brann's side.
    private static (Game Game, Minion Krush, Minion Yeti) KrushFight()
    {
        var game = StartEncounter(CoopHero, 30, coop: true, p2Board: new[] { KrushId, "CS2_182" });
        return (game, game.Player2.BoardZone.Single(m => m.Card.Id == KrushId), game.Player2.BoardZone.Single(m => m.Card.Id == "CS2_182"));
    }

    // Every entity in the game that carries King Krush's card: himself, plus any copy an effect made of him.
    private static int KrushCards(Game game) => game.IdEntityDic.Values.Count(e => e.Card.Id == KrushId);

    private static void CheckKrushStays(Game game, Minion krush, string what)
    {
        Check(krush.Zone == game.Player2.BoardZone && game.State != State.COMPLETE,
            $"{what} leaves the tracked boss King Krush on Brann's board");
        Check(KrushCards(game) == 1, $"{what} makes no copy of King Krush (cards={KrushCards(game)})");
    }

    // The end of Elise's turn and of Brann's: King Krush crosses to the side of the player who just ended, attacks an
    // enemy there, and comes back. Both of his triggers still run on his own card.
    private static void CheckKrushRoundTrip(Game game, Minion krush, string what)
    {
        game.Process(EndTurnTask.Any(game.Player1));
        Check(game.Player1.BoardZone.Contains(krush), $"{what}: King Krush keeps his end-of-turn trigger and crosses to Elise's side");
        game.Process(EndTurnTask.Any(game.Player2));
        Check(game.Player2.BoardZone.Contains(krush) && !krush.IsDead && game.State != State.COMPLETE,
            $"{what}: King Krush attacks and crosses back to Brann's side");
    }

    private static void CheckKrushKillWins(Game game, Minion krush, string what)
    {
        Cast(game, "CS2_076", krush);
        Check(krush.IsDead && game.State == State.COMPLETE && game.Player1.PlayState == PlayState.WON
            && game.Player2.PlayState == PlayState.WON, $"{what}: killing King Krush afterwards still wins the fight for both");
    }

    // Recycle, Entomb and Psychic Scream take minions off the board without killing them. King Krush stays: the fight is
    // won only by his death, so a boss shuffled away could never be defeated. Ordinary minions move as usual.
    private static void KrushZoneRemoval()
    {
        // Recycle copies its target into the owner's deck, then sets the original aside: neither half touches the boss.
        var (recycle, krush, yeti) = KrushFight();
        Cast(recycle, "GVG_031", krush);
        CheckKrushStays(recycle, krush, "Recycle");
        Cast(recycle, "GVG_031", yeti);
        Check(yeti.Zone == recycle.Player2.SetasideZone && recycle.Player2.DeckZone.Any(e => e.Card.Id == "CS2_182" && e.Id != yeti.Id),
            "Recycle still shuffles an ordinary minion into its owner's deck");
        CheckKrushStays(recycle, krush, "Recycle on a neighbour");
        CheckKrushKillWins(recycle, krush, "Recycle");

        // Entomb moves its target into the caster's deck.
        var (entomb, krush2, yeti2) = KrushFight();
        Cast(entomb, "LOE_104", krush2);
        CheckKrushStays(entomb, krush2, "Entomb");
        Cast(entomb, "LOE_104", yeti2);
        Check(yeti2.Zone == entomb.Player1.DeckZone, "Entomb still shuffles an ordinary minion into the caster's deck");
        CheckKrushStays(entomb, krush2, "Entomb on a neighbour");
        CheckKrushKillWins(entomb, krush2, "Entomb");

        // Psychic Scream shuffles every minion on both boards into the opponent's deck.
        var (scream, krush3, yeti3) = KrushFight();
        new SummonTask("CS2_200").Process(scream, scream.Player1, scream.Player1.Hero, null);
        Cast(scream, "LOOT_008");
        CheckKrushStays(scream, krush3, "Psychic Scream");
        Check(scream.Player1.BoardZone.Count == 0 && scream.Player2.BoardZone.Count == 1
            && scream.Player2.DeckZone.Any(e => e.Card.Id == "CS2_182") && scream.Player2.DeckZone.Any(e => e.Card.Id == "CS2_200"),
            "Psychic Scream still shuffles the ordinary minions on both boards");
        CheckKrushKillWins(scream, krush3, "Psychic Scream");

        // An exile (Reno Jackson's Battlecry removes the enemy board from the game) is no different from a shuffle.
        var (exile, krush4, yeti4) = KrushFight();
        foreach (Minion m in exile.Player2.BoardZone.Interactable.ToList()) Generic.RemoveMinionFromGame(m);
        Check(krush4.Zone == exile.Player2.BoardZone && yeti4.Zone == exile.Player2.SetasideZone,
            "An exile effect removes the ordinary minion and leaves King Krush on the board");
        CheckKrushKillWins(exile, krush4, "Exile");

        // Direct board-removal shuffles (Typhoon, Corrupted Dream) also leave King Krush on board while shuffling others.
        var (typhoon, krush5, yeti5) = KrushFight();
        Cast(typhoon, "EDR_232");
        CheckKrushStays(typhoon, krush5, "Typhoon");
        Check(yeti5.Zone?.Type == Zone.DECK, "Typhoon still shuffles the ordinary minion into a deck");
        CheckKrushKillWins(typhoon, krush5, "Typhoon");

        var (dream, krush6, yeti6) = KrushFight();
        Cast(dream, "EDR_846t2", krush6);
        CheckKrushStays(dream, krush6, "Corrupted Dream");
        Cast(dream, "EDR_846t2", yeti6);
        Check(yeti6.Zone == dream.Player2.DeckZone, "Corrupted Dream still shuffles the ordinary minion into its owner's deck");
        CheckKrushKillWins(dream, krush6, "Corrupted Dream");

        // Ordinary copy spells (Seance, explicitly in the run's Priest bucket) still deliver a hand copy without removing Krush.
        var (seance, krush7, _) = KrushFight();
        int handBefore = seance.Player1.HandZone.Count;
        Cast(seance, "TRL_097", krush7);
        Check(krush7.Zone == seance.Player2.BoardZone && seance.Player1.HandZone.Count == handBefore + 1
            && seance.Player1.HandZone.Last().Card.Id == KrushId,
            "Seance still copies King Krush to hand while leaving the tracked boss on board");
        CheckKrushKillWins(seance, krush7, "Seance");
    }

    // A replacement transform (Infectious Sporeling: a new body takes the slot, the old one is set aside) and in-place
    // transforms (Hex, Polymorph, Devolve: the entity's card is rewritten) keep King Krush's card, stats and triggers.
    private static void KrushTransforms()
    {
        var (spore, krush, yeti) = KrushFight();
        var sporeling = (Minion)Entity.FromCard(spore.Player1, Cards.FromId("BT_731"), zone: spore.Player1.BoardZone);
        krush.TakeDamage(sporeling, 1);
        Check(krush.Card.Id == KrushId && krush.Health == krush.Card.Health - 1 && krush.HasTaunt
            && !spore.Player2.SetasideZone.Any(e => e.Id == krush.Id) && KrushCards(spore) == 1,
            "Infectious Sporeling cannot replace King Krush with a plain Sporeling");
        yeti.TakeDamage(sporeling, 1);
        Check(!spore.Player2.BoardZone.Contains(yeti) && spore.Player2.BoardZone.Any(m => m.Card.Id == "BT_731"),
            "Infectious Sporeling still replaces the ordinary minion it damages");
        CheckKrushRoundTrip(spore, krush, "Infectious Sporeling");
        CheckKrushKillWins(spore, krush, "Infectious Sporeling");

        // Hex leaves a Taunt Frog, Polymorph a plain Sheep.
        foreach (var (spell, form) in new[] { ("EX1_246", "hexfrog"), ("CS2_022", "CS2_tk1") })
        {
            var (game, boss, victim) = KrushFight();
            Cast(game, spell, boss);
            Check(boss.Zone == game.Player2.BoardZone && boss.Card.Id == KrushId && boss.HasTaunt
                && boss.AttackDamage == boss.Card.ATK && boss.Health == boss.Card.Health && KrushCards(game) == 1,
                $"{spell} cannot transform King Krush in place");
            Cast(game, spell, victim);
            Check(victim.Card.Id == form && victim.AttackDamage == (spell == "EX1_246" ? 0 : 1)
                && victim.HasTaunt == (spell == "EX1_246"),
                $"{spell} still transforms the ordinary minion");
            CheckKrushRoundTrip(game, boss, spell);
            CheckKrushKillWins(game, boss, spell);
        }

        // Devolve rewrites every enemy minion in place.
        var (devolve, krush5, yeti5) = KrushFight();
        Cast(devolve, "CFM_696");
        Check(krush5.Zone == devolve.Player2.BoardZone && krush5.Card.Id == KrushId && krush5.HasTaunt && KrushCards(devolve) == 1
            && yeti5.Card.Id != "CS2_182" && yeti5.Card.Cost == 3, "Devolve transforms the ordinary minion and not King Krush");
        CheckKrushRoundTrip(devolve, krush5, "Devolve");
        CheckKrushKillWins(devolve, krush5, "Devolve");

        // TransformCopyTask (e.g. Tribute Dance) must not overwrite Krush's tags or stats before ChangeEntity runs.
        var (copyTransform, krush6, yeti6) = KrushFight();
        new TransformCopyTask().Process(copyTransform, copyTransform.Player1, krush6, yeti6);
        Check(krush6.Zone == copyTransform.Player2.BoardZone && krush6.Card.Id == KrushId && krush6.HasTaunt
            && krush6.AttackDamage == krush6.Card.ATK && krush6.Health == krush6.Card.Health,
            "TransformCopyTask leaves King Krush's card, Taunt and stats untouched");
        CheckKrushRoundTrip(copyTransform, krush6, "TransformCopyTask");
        CheckKrushKillWins(copyTransform, krush6, "TransformCopyTask");
    }

    // King Krush is CANT_BE_SILENCED (Minion.Silence honors the tag): a targeted Silence and a Mass Dispel leave his
    // Taunt and his end-of-turn crossing alone, on either side of the board, while ordinary minions are silenced.
    private static void KrushSilence()
    {
        // CS2_234 is a destroy effect in this engine and capped at 3 Attack, so the targeted Silence here is CFM_657
        // (SilenceTask, any Attack): it reaches King Krush and stops at the tag.
        var (game, krush, _) = KrushFight();
        Cast(game, "CFM_657", krush);
        Check(krush.Zone == game.Player2.BoardZone && krush.HasTaunt && !krush.IsSilenced,
            "targeted Silence cannot strip King Krush's Taunt");
        new SummonTask("CS2_168").Process(game, game.Player2, game.Player2.Hero, null);
        var raider = game.Player2.BoardZone.Single(m => m.Card.Id == "CS2_168");
        Cast(game, "CFM_657", raider);
        Check(raider.IsSilenced, "targeted Silence still silences an ordinary minion");
        CheckKrushRoundTrip(game, krush, "Silence");
        CheckKrushKillWins(game, krush, "Silence");

        var (dispel, krush2, yeti2) = KrushFight();
        Cast(dispel, "EX1_626");
        Check(krush2.HasTaunt && !krush2.IsSilenced && yeti2.IsSilenced,
            "Mass Dispel silences the ordinary minions and not King Krush");
        CheckKrushRoundTrip(dispel, krush2, "Mass Dispel");
        CheckKrushKillWins(dispel, krush2, "Mass Dispel");

        // Brann's own Mass Dispel, cast while King Krush stands on Elise's side of the board, changes nothing either.
        var (game2, krush3, _) = KrushFight();
        game2.Process(EndTurnTask.Any(game2.Player1));
        Check(game2.Player1.BoardZone.Contains(krush3), "King Krush crossed to Elise's side before Brann's Mass Dispel");
        Cast(game2, "EX1_626", caster: game2.Player2);
        Check(game2.Player1.BoardZone.Contains(krush3) && krush3.HasTaunt && !krush3.IsSilenced,
            "Mass Dispel from Brann leaves King Krush intact on Elise's side");
        game2.Process(EndTurnTask.Any(game2.Player2));
        Check(game2.Player2.BoardZone.Contains(krush3), "King Krush crosses back to Brann's side after that Mass Dispel");
        CheckKrushKillWins(game2, krush3, "Mass Dispel on Elise's side");
    }

    private static void RenoJackson()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_RenoAIHero", 50);
        Check(BossRules.AvoidsEnemyHero(game.Player2), "Reno hero avoids attacking Elise directly");

        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);

        int hp0 = game.Player1.Hero.Health;
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player1.Hero.Health == hp0 - 3, "Gatling Wand deals 3 damage on first use");

        new SummonTask("CS2_182").Process(game, game.Player2, game.Player2.Hero, null);
        game.Process(EndTurnTask.Any(game.Player2));
        game.Process(EndTurnTask.Any(game.Player1));
        var attacks = game.Player2.Options().Where(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK).ToList();
        Check(attacks.All(t => t.Target != game.Player1.Hero), "Reno's minions cannot attack Elise's hero");

        GiveMana(game.Player2);
        int hp1 = game.Player1.Hero.Health;
        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player1.Hero.Health == hp1 - 4, "Gatling Wand escalates to 4 damage on second use");

        // Disabling Reno's Hero Power on Turn 1 (Mindbreaker) still advances Gatling Wand to 4 missiles on Turn 2.
        var disabled = StartEncounter("TB_LEAGUE_REVIVAL_RenoAIHero", 50);
        new SummonTask("ICC_902").Process(disabled, disabled.Player1, disabled.Player1.Hero, null);
        disabled.Process(EndTurnTask.Any(disabled.Player1));
        GiveMana(disabled.Player2);
        Check(!disabled.Player2.Options().Any(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER),
            "Mindbreaker disables Reno's Gatling Wand on Turn 1");
        disabled.Process(EndTurnTask.Any(disabled.Player2));
        var breaker = disabled.Player1.BoardZone.Single(m => m.Card.Id == "ICC_902");
        breaker.ToBeDestroyed = true;
        disabled.DeathProcessingAndAuraUpdate();
        disabled.Process(EndTurnTask.Any(disabled.Player1));
        GiveMana(disabled.Player2);
        int hp2 = disabled.Player1.Hero.Health;
        disabled.Process(HeroPowerTask.Any(disabled.Player2));
        Check(disabled.Player1.Hero.Health == hp2 - 4,
            $"Gatling Wand still escalates to 4 damage on Turn 2 after Mindbreaker disabled Turn 1 (dealt {hp2 - disabled.Player1.Hero.Health})");
    }

    private static void BossTargeting()
    {
        foreach (bool coop in new[] { false, true })
        {
            var game = coop
                ? StartEncounter("TB_LEAGUE_REVIVAL_BrannAIHero", coop: true, p2Board: new[] { "TB_LEAGUE_REVIVAL_BrannBoss" })
                : StartEncounter("TB_LEAGUE_REVIVAL_RenoAIHero");
            game.Process(EndTurnTask.Any(game.Player1));
            var bot = game.Player2;
            GiveMana(bot);
            foreach (var card in bot.HandZone.ToList()) bot.HandZone.Remove(card);
            var bolt = Entity.FromCard(bot, Cards.FromId("CS2_024"));
            Generic.AddHandPhase(bot, bolt);
            Check(bot.Options().Any(t => t.Source == bolt && t.Target == game.Player1.Hero), "Frostbolt can legally target Elise");
            Check(LocalBot.Choose(bot.Options()).Target != game.Player1.Hero, "fallback never shoots Elise");
            new SummonTask("CS2_182").Process(game, game.Player1, game.Player1.Hero, null);
            var minion = game.Player1.BoardZone.Single(m => m.Card.Id == "CS2_182");
            int allowed = coop ? game.Player1.BoardZone.Single(m => CoopRules.IsBossSide(m)).Id : minion.Id;
            var view = BotDriver.ForBoss().FairViewFactory(game, bot.PlayerId, 17, DeckStyle.Value);
            foreach (var actions in new[] { view.Actions, view.OrderedActions })
            {
                var targets = actions.Where(a => a.Source == bolt.Id).Select(a => a.Target).ToList();
                Check(targets.Contains(allowed) && !targets.Contains(game.Player1.Hero.Id)
                    && (!coop || !targets.Contains(minion.Id)), "search retains enemy targets and protects Elise and co-op allies");
            }
        }
    }

    private static void DarkPharaohTekahn()
    {
        var game = StartEncounter("TB_LEAGUE_REVIVAL_TekahnAIHero", 70);
        game.Process(EndTurnTask.Any(game.Player1));
        GiveMana(game.Player2);
        int handBefore = game.Player2.HandZone.Count;

        game.Process(HeroPowerTask.Any(game.Player2));
        Check(game.Player2.HandZone.Count == handBefore + 1, "EVIL Grasp adds a Lackey to Tekahn's hand");
        var lackey = (Minion)game.Player2.HandZone.Last();
        Check(lackey.Card[GameTag.MARK_OF_EVIL] == 1, "EVIL Grasp generates a Lackey (MARK_OF_EVIL == 1)");
        Check(lackey.AttackDamage == 4 && lackey.Health == 4, $"Tekahn's Turn 1 ULD_168e aura makes Lackeys 4/4 in hand (got {lackey.AttackDamage}/{lackey.Health})");
    }

    [GroupProof("league-revival")]
    internal static void Run()
    {
        MadameLazul();
        Terraviss();
        BuriedFinley();
        SummonPools();
        KrushBoardRefill();
        BrannCoop();
        KrushZoneRemoval();
        KrushTransforms();
        KrushSilence();
        RenoJackson();
        BossTargeting();
        DarkPharaohTekahn();
        Console.WriteLine("PASS league revival: Madame Lazul, Terraviss, Buried Finley, Brann co-op, Reno, Tekahn");
    }
}
