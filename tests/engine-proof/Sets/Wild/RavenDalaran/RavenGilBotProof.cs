using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static DragonsProof;

public static class RavenGilBotProof
{
    public static void Run()
    {
        RunGilneas();
        RunBoomsday();
        ExperimenterRemoval();
        OmegaMindSecret();
        TestSubjectEdgeCases();
        ExperimenterCopyDiscount();
        Console.WriteLine("PASS Raven GIL (12) + BOT (16) unit proofs");
    }

    private static void Check(bool condition, string message) =>
        Core2026Proof.Check(condition, "RavenGilBot: " + message);

    private static void EndTurn(Game game)
    {
        Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), "end turn");
    }

    private static void ClearDeck(Controller player)
    {
        foreach (var card in player.DeckZone.ToArray())
            player.DeckZone.Remove(card);
    }

    private static IPlayable AddToDeck(Controller player, string cardId) =>
        Entity.FromCard(player, Cards.FromId(cardId), zone: player.DeckZone);

    private static Minion PlayToBoard(Game game, IPlayable card, int position)
    {
        var task = PlayCardTask.Any(card.Controller, card, zonePosition: position);
        Check(game.Process(task), $"legal play of {card.Card.Id} at pos {position}");
        return (Minion)card;
    }

    private static void ExperimenterRemoval()
    {
        foreach (var removal in new[] { "death", "silence", "polymorph" })
        {
            var game = NewGame(CardClass.PRIEST);
            var p = game.Player1;
            var apple = AddToHand(p, "GIL_667");
            var first = Summon(p, "BOT_566");
            var second = Summon(p, "BOT_566");
            game.AuraUpdate();
            Check(apple.Cost == 1, "two Experimenters share the one-mana floor");
            if (removal == "death") Core2026Proof.Kill(game, first);
            else Core2026Proof.Play(game, p, removal == "silence" ? "CS2_203" : "CS2_022", first);
            Check(apple.Cost == 2, removal + " leaves only the second Experimenter discount");
            Core2026Proof.Kill(game, second);
            Check(apple.Cost == 5, removal + " leaves no discount after the last Experimenter dies");
        }
    }

    private static void TestSubjectEdgeCases()
    {
        var lethalGame = NewGame(CardClass.PRIEST);
        var lp = lethalGame.Player1;
        var lethalSubject = Summon(lp, "BOT_558"); // 0/2
        Play(lethalGame, AddToHand(lp, "CS1_130"), lethalSubject); // Holy Smite: 3 damage
        Check(lethalSubject.Zone == lp.GraveyardZone, "the lethal spell kills Test Subject");
        Check(lp.HandZone.Any(c => c.Card.Id == "CS1_130"),
            "a lethal friendly spell is still returned to hand by the Deathrattle");

        foreach (var secretFirst in new[] { false, true })
        {
            var game = NewGame(CardClass.PRIEST);
            var p = game.Player1;
            if (secretFirst)
            {
                EndTurn(game);
                Play(game, AddToHand(p.Opponent, "EX1_287"));
                EndTurn(game);
            }
            var subject = Summon(p, "BOT_558");
            if (!secretFirst)
            {
                EndTurn(game);
                Play(game, AddToHand(p.Opponent, "EX1_287"));
                EndTurn(game);
            }
            var countered = (Spell)AddToHand(p, "CS1_130");
            Play(game, countered, subject);
            Check(countered.IsCountered && subject.Zone == p.BoardZone, "Counterspell stops Holy Smite");
            Core2026Proof.Kill(game, subject);
            Check(!p.HandZone.Any(c => c.Card.Id == "CS1_130"),
                "a Counterspell-countered friendly spell is never returned (" +
                (secretFirst ? "secret first" : "subject first") + ")");
        }

        var redirectedGame = NewGame(CardClass.PRIEST);
        var owner = redirectedGame.Player1;
        var redirectedSubject = Summon(owner, "BOT_558");
        EndTurn(redirectedGame);
        Play(redirectedGame, AddToHand(owner.Opponent, "tt_010"));
        EndTurn(redirectedGame);
        var buff = AddToHand(owner, "CS2_004");
        Play(redirectedGame, buff, redirectedSubject);
        var bender = owner.Opponent.BoardZone.Single(m => m.Card.Id == "tt_010a");
        Check(buff.CardTarget == bender.Id && bender.Health > bender.Card.Health
            && redirectedSubject.Health == redirectedSubject.Card.Health, "Spellbender receives the buff");
        Core2026Proof.Kill(redirectedGame, redirectedSubject);
        Check(!owner.HandZone.Any(c => c.Card.Id == "CS2_004"), "Test Subject never returns the redirected spell");
    }

    // BOT_566: the owner's Deathrattle discount must not travel with a copy taken by the opponent (#663).
    private static void ExperimenterCopyDiscount()
    {
        var game = NewGame(CardClass.PRIEST);
        var p = game.Player1; // priest: casts Mind Vision against the Experimenter's owner
        Summon(p.Opponent, "BOT_566");
        var apple = AddToHand(p.Opponent, "GIL_667"); // 5m Deathrattle minion, sole card in that hand
        game.AuraUpdate();
        Check(apple.Cost == 2, "the Experimenter discounts its owner's Deathrattle minion by 3");
        Play(game, AddToHand(p, "CS2_003")); // Mind Vision copies a random card in the enemy hand
        var copy = p.HandZone.FirstOrDefault(c => c.Card.Id == "GIL_667");
        Check(copy != null && copy.Cost == 5,
            $"the stolen copy keeps its full cost (got {copy?.Cost})");
    }

    private static void OmegaMindSecret()
    {
        var game = NewGame(CardClass.SHAMAN);
        var p = game.Player1;
        p.Hero.Damage = 10;
        Core2026Proof.Play(game, p, "BOT_543");
        var trap = Core2026Proof.Play(game, p, "EX1_610");
        var attacker = Summon(p.Opponent, "CS2_182");
        Check(trap.HasLifeSteal, "Omega Mind applies to a Secret this turn");
        EndTurn(game);
        Check(!trap.HasLifeSteal, "the armed Secret loses temporary Lifesteal");
        Core2026Proof.Attack(game, attacker, p.Hero);
        Check(attacker.Damage == 2 && p.Opponent.Hero.Damage == 2 && p.Hero.Damage == 14,
            "Explosive Trap damages both enemies without healing on the following turn");
    }

    private static void RunGilneas()
    {
        // GIL_134 Holy Water: deals 4 damage to a minion; if killed, adds copy to hand; if survived, no copy.
        Case("GIL_134", CardClass.PRIEST, (game, p, card) =>
        {
            var small = Summon(p.Opponent, "CS2_182"); // 4/5 -> survives 4 dmg
            Play(game, card, small);
            Check(small.Damage == 4 && small.Zone == p.Opponent.BoardZone && p.HandZone.Count == 0,
                "GIL_134 does not add a copy when the minion survives");

            var lethal = Summon(p.Opponent, "CS2_172"); // 3/2 -> dies
            var second = AddToHand(p, "GIL_134");
            Play(game, second, lethal);
            Check(lethal.Zone == p.Opponent.GraveyardZone
                  && p.HandZone.Count == 1
                  && p.HandZone[0].Card.Id == "CS2_172",
                "GIL_134 adds a copy of the killed minion to hand");
        });

        // GIL_518 Wing Blast: costs 4 normally, costs 1 if a minion died this turn (both before and after entering hand).
        Case("GIL_518", CardClass.HUNTER, (game, p, card) =>
        {
            Check(card.Cost == 4, "GIL_518 starts at 4 mana before any death");
            var fodder = Summon(p.Opponent, "CS2_172"); // 3/2
            fodder.ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();
            Check(card.Cost == 1, "GIL_518 drops to 1 mana after a minion dies while in hand");

            var drawnAfterDeath = AddToHand(p, "GIL_518");
            game.AuraUpdate();
            Check(drawnAfterDeath.Cost == 1, "GIL_518 costs 1 mana when entering hand after a death this turn");

            var target = Summon(p.Opponent, "CS2_182"); // 4/5
            Play(game, drawnAfterDeath, target);
            Check(target.Damage == 4, "GIL_518 deals 4 damage to a minion");

            EndTurn(game);
            EndTurn(game);
            game.AuraUpdate();
            Check(card.Cost == 4, "GIL_518 resets to 4 mana on a new turn");
        });

        // GIL_571 Witching Hour: summons a random friendly Beast that died this game.
        Case("GIL_571", CardClass.DRUID, (game, p, card) =>
        {
            Check(!p.Options().Any(t => t.PlayerTaskType == PlayerTaskType.PLAY_CARD && t.Source?.Id == card.Id),
                "GIL_571 is unplayable before a friendly Beast dies");

            var nonBeast = Summon(p, "CS2_182");
            nonBeast.ToBeDestroyed = true;
            var beast = Summon(p, "CS2_172"); // Bloodfen Raptor (Beast)
            beast.ToBeDestroyed = true;
            var enemyBeast = Summon(p.Opponent, "CS2_120"); // River Crocolisk (Beast)
            enemyBeast.ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();

            Play(game, card);
            Check(p.BoardZone.Count == 1 && p.BoardZone[0].Card.Id == "CS2_172",
                "GIL_571 resurrects only a friendly Beast that died");
        });

        // GIL_598 Tess Greymane: 7m 6/6 replays cards from another class played this game.
        Case("GIL_598", CardClass.ROGUE, (game, p, card) =>
        {
            Check(card.Cost == 7 && ((Minion)card).AttackDamage == 6 && ((Minion)card).BaseHealth == 6,
                "GIL_598 has 7m 6/6 stats");
            Play(game, AddToHand(p, "CS2_182")); // Neutral - should not replay
            Play(game, AddToHand(p, "CS2_023")); // Mage Arcane Intellect - should replay
            int handBefore = p.HandZone.Count;
            int boardBefore = p.BoardZone.Count;
            p.UsedMana = 0;
            Play(game, card);
            Check(p.BoardZone.Count == boardBefore + 1, "GIL_598 does not replay Neutral minions");
            Check(p.HandZone.Count == handBefore - 1 + 2, "GIL_598 replays non-Rogue class spell Arcane Intellect");
        });

        // GIL_637 Ferocious Howl: playable with no minions on board; draws 1, gains Armor = new hand size.
        Case("GIL_637", CardClass.DRUID, (game, p, card) =>
        {
            AddToHand(p, "CS2_182");
            AddToHand(p, "CS2_182");
            int armorBefore = p.Hero.Armor;
            Play(game, card);
            // Started with 3 cards (GIL_637 + 2), cast GIL_637 (2 left), drew 1 (3 in hand) -> +3 Armor
            Check(p.HandZone.Count == 3 && p.Hero.Armor == armorBefore + 3,
                $"GIL_637 draws 1 and gains 1 Armor per card in hand (got hand={p.HandZone.Count}, armor={p.Hero.Armor})");
        });

        // GIL_653 Woodcutter's Axe: 2m 2/2 Deathrattle gives +2/+1 to a random friendly Rush minion, skipping Untouchable.
        Case("GIL_653", CardClass.WARRIOR, (game, p, card) =>
        {
            var rush = Summon(p, "GIL_562"); // 1/3 Rush Poisonous
            var untouchableRush = Summon(p, "GIL_562");
            untouchableRush[GameTag.DORMANT] = 1;
            untouchableRush[GameTag.UNTOUCHABLE] = 1;
            var nonRush = Summon(p, "CS2_182"); // 4/5

            Play(game, card);
            Check(p.Hero.Weapon?.AttackDamage == 2 && p.Hero.Weapon?.Durability == 2,
                "GIL_653 equips a 2/2 weapon");

            p.Hero.Weapon.ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();
            Check(rush.AttackDamage == 3 && rush.BaseHealth == 4,
                "GIL_653 buffs the interactable friendly Rush minion by +2/+1");
            Check(untouchableRush.AttackDamage == 1 && untouchableRush.BaseHealth == 3,
                "GIL_653 skips Untouchable Rush minions");
            Check(nonRush.AttackDamage == 4 && nonRush.BaseHealth == 5,
                "GIL_653 skips non-Rush minions");
        });

        // GIL_663 Witchwood Apple: adds three 2/2 Treants (GIL_663t) to hand.
        Case("GIL_663", CardClass.DRUID, (game, p, card) =>
        {
            Play(game, card);
            Check(p.HandZone.Count == 3
                  && p.HandZone.All(c => c.Card.Id == "GIL_663t" && c.Cost == 2
                                         && ((Minion)c).AttackDamage == 2 && ((Minion)c).BaseHealth == 2),
                "GIL_663 adds three 2m 2/2 GIL_663t Treants to hand");
        });

        // GIL_667 Rotten Applebaum: 5m 4/5 Taunt, Deathrattle restores 4 Health to your hero.
        Case("GIL_667", CardClass.WARRIOR, (game, p, card) =>
        {
            p.Hero.Damage = 10;
            Play(game, card);
            var apple = (Minion)card;
            Check(apple.HasTaunt && apple.AttackDamage == 4 && apple.BaseHealth == 5,
                "GIL_667 is a 4/5 Taunt minion");
            apple.ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();
            Check(p.Hero.Damage == 6, "GIL_667 Deathrattle restores 4 Health to your hero");
        });

        // GIL_687 WANTED!: deals 3 to a minion; if killed, adds a Coin (GAME_005) to hand; if survived, no Coin.
        Case("GIL_687", CardClass.ROGUE, (game, p, card) =>
        {
            var big = Summon(p.Opponent, "CS2_182"); // 4/5 survives
            Play(game, card, big);
            Check(big.Damage == 3 && p.HandZone.Count == 0,
                "GIL_687 does not grant a Coin when the minion survives");

            var small = Summon(p.Opponent, "CS2_172"); // 3/2 dies
            Play(game, AddToHand(p, "GIL_687"), small);
            Check(small.Zone == p.Opponent.GraveyardZone
                  && p.HandZone.Count == 1
                  && p.HandZone[0].Card.Id == "GAME_005",
                "GIL_687 adds a Coin when it kills the target minion");
        });

        // GIL_800 Duskfallen Aviana: on each player's turn, the first card played costs (0).
        Case("GIL_800", CardClass.DRUID, (game, p, card) =>
        {
            var p1CardA = AddToHand(p, "CS2_182"); // 4m
            var p1CardB = AddToHand(p, "CS2_182"); // 4m
            var p2CardA = AddToHand(p.Opponent, "CS2_182"); // 4m
            var p2CardB = AddToHand(p.Opponent, "CS2_182"); // 4m

            Play(game, card); // First card played this turn (Aviana itself!)
            game.AuraUpdate();
            Check(p1CardA.Cost == 4 && p1CardB.Cost == 4,
                "GIL_800 does not discount subsequent cards after a card was already played this turn");

            EndTurn(game); // Player 2's turn, 0 cards played
            game.AuraUpdate();
            Check(p2CardA.Cost == 0 && p2CardB.Cost == 0,
                "GIL_800 discounts opponent's hand to (0) on their turn before their first card");
            Play(game, p2CardA);
            game.AuraUpdate();
            Check(p2CardB.Cost == 4,
                "GIL_800 removes discount after opponent plays their first card");

            EndTurn(game); // Player 1's turn, 0 cards played
            game.AuraUpdate();
            Check(p1CardA.Cost == 0 && p1CardB.Cost == 0,
                "GIL_800 discounts owner's hand to (0) on next turn before first card");
            Play(game, p1CardA);
            game.AuraUpdate();
            Check(p1CardB.Cost == 4,
                "GIL_800 removes discount after owner plays their first card");
        });

        // GIL_825 Lord Godfrey: 7m 4/4 deals 2 to all other minions, repeating if any die.
        Case("GIL_825", CardClass.WARLOCK, (game, p, card) =>
        {
            var hp2 = Summon(p.Opponent, "CS2_172"); // 3/2 -> dies wave 1
            var hp4 = Summon(p.Opponent, "CS2_182"); // 4/5 -> 2+2+2=6 dmg over 3 waves -> dies wave 3
            var hp3 = Summon(p.Opponent, "CS2_125"); // 3/3 -> 2 dmg wave 1, dies wave 2 -> triggers wave 3
            Play(game, card);
            Check(hp2.Zone == p.Opponent.GraveyardZone
                  && hp3.Zone == p.Opponent.GraveyardZone
                  && hp4.Zone == p.Opponent.GraveyardZone,
                "GIL_825 repeats Battlecry waves when minions die");
            Check(card.Zone == p.BoardZone && ((Minion)card).Damage == 0,
                "GIL_825 does not damage itself");
        });

        // GIL_905 Carrion Drake: 5m 3/7 Battlecry gains Poisonous only if a minion died this turn.
        Case("GIL_905", CardClass.HUNTER, (game, p, card) =>
        {
            Play(game, card);
            Check(!((Minion)card).Poisonous, "GIL_905 does not gain Poisonous when no minion died this turn");

            var victim = Summon(p.Opponent, "CS2_172");
            victim.ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();

            var second = (Minion)AddToHand(p, "GIL_905");
            Play(game, second);
            Check(second.Poisonous, "GIL_905 gains Poisonous when a minion died this turn");
        });
    }

    private static void RunBoomsday()
    {
        // BOT_042 Weapons Project: each player equips a 2/3 Gearblade (BOT_042t) and gains 6 Armor.
        Case("BOT_042", CardClass.WARRIOR, (game, p, card) =>
        {
            Play(game, card);
            Check(p.Hero.Armor == 6 && p.Opponent.Hero.Armor == 6,
                "BOT_042 grants 6 Armor to both players");
            Check(p.Hero.Weapon?.Card.Id == "BOT_042t" && p.Hero.Weapon.AttackDamage == 2 && p.Hero.Weapon.Durability == 3,
                "BOT_042 equips 2/3 BOT_042t for owner");
            Check(p.Opponent.Hero.Weapon?.Card.Id == "BOT_042t" && p.Opponent.Hero.Weapon.AttackDamage == 2 && p.Opponent.Hero.Weapon.Durability == 3,
                "BOT_042 equips 2/3 BOT_042t for opponent");
        });

        // BOT_103 Stargazer Luna: after playing right-most card in hand, draw a card.
        Case("BOT_103", CardClass.MAGE, (game, p, card) =>
        {
            var left = AddToHand(p, "CS2_172");
            var right = AddToHand(p, "CS2_172");
            Play(game, card);
            int beforeLeft = p.HandZone.Count;
            Play(game, left);
            Check(p.HandZone.Count == beforeLeft - 1, "BOT_103 does not draw when playing a non-right-most card");

            var newRight = p.HandZone.Last();
            int beforeRight = p.HandZone.Count;
            Play(game, newRight);
            Check(p.HandZone.Count == beforeRight, "BOT_103 draws 1 card after playing the right-most card");

            // The owner's Luna ignores the opponent's right-most play.
            Summon(p.Opponent, "BOT_103");
            EndTurn(game);
            var oppCard = AddToHand(p.Opponent, "CS2_172");
            int ownerHand = p.HandZone.Count;
            int opponentHand = p.Opponent.HandZone.Count;
            int opponentDeck = p.Opponent.DeckZone.Count;
            Play(game, oppCard);
            Check(p.Opponent.HandZone.Count == opponentHand && p.Opponent.DeckZone.Count == opponentDeck - 1
                && p.HandZone.Count == ownerHand, "the opponent's right-most play draws only for their own Luna");
            EndTurn(game);
        });

        // BOT_237 Beryllium Nullifier: 7m 4/8 Magnetic + Elusive (standalone and magnetized).
        Case("BOT_237", CardClass.WARRIOR, (game, p, card) =>
        {
            var host = Summon(p, "BOT_031"); // 0/2 Goblin Bomb (Mech)
            PlayToBoard(game, card, 0);
            Check(host.AttackDamage == 4 && host.BaseHealth == 10
                  && host.CantBeTargetedBySpells && host.CantBeTargetedByHeroPowers,
                "BOT_237 magnetizes +4/+8 and Elusive onto adjacent right Mech");
            Check(card.Zone == p.SetasideZone, "BOT_237 moves to setaside after magnetizing");
        });

        // BOT_256 Astromancer: full-board play summons nothing (no phantom graveyard minion, no RNG);
        // otherwise the summoned minion appears beside Astromancer.
        Case("BOT_256", CardClass.MAGE, (game, p, card) =>
        {
            var y1 = Summon(p, "CS2_182");
            var y2 = Summon(p, "CS2_182");
            var y3 = Summon(p, "CS2_182");
            AddToHand(p, "CS2_023"); // keeps hand size (the summoned Cost) at 1
            p.UsedMana = 0;
            var astro = PlayToBoard(game, card, 1);
            Check(p.BoardZone[astro.ZonePosition] == astro && p.BoardZone[astro.ZonePosition + 1].Card.Id != "BOT_256"
                  && p.BoardZone[astro.ZonePosition + 1].Cost == p.HandZone.Count,
                "BOT_256 summons its random minion beside itself (right of Astromancer)");

            // Fill the board so a second Astromancer is played into the 7th slot.
            while (p.BoardZone.Count < 6) Summon(p, "CS2_182");
            var rngBefore = game.Random.CaptureState();
            p.UsedMana = 0;
            Play(game, AddToHand(p, "BOT_256"));
            Check(p.BoardZone.Count == 7 && p.GraveyardZone.Count(e => e is Minion) == 0
                  && game.Random.CaptureState().Equals(rngBefore),
                "BOT_256 played into the 7th slot summons nothing, creates no phantom graveyard minion, and consumes no RNG");
        });

        // BOT_242 Myra's Unstable Element: draws the rest of the deck; Myra's itself never causes fatigue.
        Case("BOT_242", CardClass.ROGUE, (game, p, card) =>
        {
            // Empty deck: draws nothing, inflicts zero fatigue.
            ClearDeck(p);
            int hand = p.HandZone.Count;
            Play(game, card);
            Check(p.HandZone.Count == hand - 1 && p.DeckZone.Count == 0 && p.Hero.Damage == 0,
                "BOT_242 on empty deck draws nothing and inflicts zero fatigue");

            // Short deck: draws exactly the remaining cards, no fatigue.
            ClearDeck(p);
            AddToDeck(p, "CS2_182");
            AddToDeck(p, "CS2_182");
            AddToDeck(p, "CS2_182");
            p.UsedMana = 0;
            Play(game, AddToHand(p, "BOT_242"));
            Check(p.DeckZone.Count == 0 && p.Hero.Damage == 0 && p.HandZone.Count == 3,
                $"BOT_242 on short deck draws exactly the 3 remaining cards without fatigue (hand={p.HandZone.Count})");

            // Overflowing deck: fills the hand, burns the overflow, never fatigues.
            ClearDeck(p);
            while (!p.DeckZone.IsFull) AddToDeck(p, "CS2_182");
            int overflow = p.DeckZone.Count - (p.HandZone.MaxSize - p.HandZone.Count);
            p.UsedMana = 0;
            Play(game, AddToHand(p, "BOT_242"));
            Check(p.HandZone.IsFull && p.DeckZone.IsEmpty && p.Hero.Damage == 0
                && game.HistoryFacts.Query.Burns().Count() == overflow,
                "BOT_242 draws or burns all 99 cards without fatigue");
        });

        // BOT_299 Omega Assembly: Discover a Mech; at 10 Mana Crystals keep all 3.
        Case("BOT_299", CardClass.WARRIOR, (game, p, card) =>
        {
            Play(game, card);
            Check(p.Choice == null && p.HandZone.Count == 3 && p.HandZone.All(c => c.Card.IsRace(Race.MECHANICAL)),
                "BOT_299 at 10 Mana Crystals adds all 3 Mechs directly to hand");

            p.BaseMana = 5;
            var low = AddToHand(p, "BOT_299");
            Play(game, low);
            Check(p.Choice != null && p.Choice.Choices.Count == 3,
                "BOT_299 below 10 Mana Crystals offers a Discover choice of 3 Mechs");
            Choose(game, p, 0);
            Check(p.HandZone.Count == 4 && p.HandZone[3].Card.IsRace(Race.MECHANICAL),
                "BOT_299 below 10 Mana Crystals adds only the chosen Mech");

            p.BaseMana = 9;
            p.UsedMana = 0;
            var nine = AddToHand(p, "BOT_299");
            Play(game, nine);
            Check(p.Choice != null && p.Choice.Choices.Count == 3,
                "BOT_299 at 9 Mana Crystals offers a Discover choice of 3 Mechs");
            Choose(game, p, 0);

            p.BaseMana = 11;
            p.UsedMana = 0;
            int mechsBefore = p.HandZone.Count(c => c.Card.IsRace(Race.MECHANICAL));
            var eleven = AddToHand(p, "BOT_299");
            Play(game, eleven);
            Check(p.Choice == null && p.HandZone.Count(c => c.Card.IsRace(Race.MECHANICAL)) == mechsBefore + 3,
                "BOT_299 at 11 Mana Crystals adds all 3 Mechs directly to hand");
        });

        // BOT_429 Flark's Boom-Zooka: summons 3 minions from deck, they attack interactable enemies, then die; safe on empty deck.
        Case("BOT_429", CardClass.HUNTER, (game, p, card) =>
        {
            ClearDeck(p);
            Play(game, card); // Empty deck must not throw
            Check(p.BoardZone.Count == 0, "BOT_429 safely resolves with an empty deck");

            AddToDeck(p, "CS2_182"); // 4/5
            AddToDeck(p, "CS2_182"); // 4/5
            AddToDeck(p, "CS2_182"); // 4/5
            var untouchable = Summon(p.Opponent, "CS2_172");
            untouchable[GameTag.DORMANT] = 1;
            untouchable[GameTag.UNTOUCHABLE] = 1;
            var enemy = Summon(p.Opponent, "CS2_182"); // 4/5 -> should die from attacks

            p.UsedMana = 0;
            Play(game, AddToHand(p, "BOT_429"));
            Check(p.DeckZone.Count == 0, "BOT_429 recruits all 3 minions from deck");
            Check(p.BoardZone.Count == 0 && p.GraveyardZone.Count(e => e is Minion) == 3,
                "BOT_429 kills all summoned minions after attacking");
            Check(enemy.Zone == p.Opponent.GraveyardZone && untouchable.Zone == p.Opponent.BoardZone,
                "BOT_429 attacks interactable enemy minions and skips Untouchable ones");

            // A recruited Dormant minion (BT_156 Imprisoned Vilefiend) is skipped, not forced to attack.
            ClearDeck(p);
            AddToDeck(p, "BT_156"); // Dormant for 2 turns => Untouchable while recruited
            var watcher = Summon(p.Opponent, "CS2_182");
            p.UsedMana = 0;
            Play(game, AddToHand(p, "BOT_429"));
            Check(watcher.Damage == 0 && watcher.Zone == p.Opponent.BoardZone,
                "BOT_429 does not force a recruited Dormant minion to attack");
        });

        // BOT_436 Prismatic Lens: draws a minion and a spell and swaps their costs; no swap if only one is drawn.
        Case("BOT_436", CardClass.PALADIN, (game, p, card) =>
        {
            ClearDeck(p);
            AddToDeck(p, "EX1_383"); // Tirion Fordring (8m minion)
            AddToDeck(p, "CS2_087"); // Blessing of Might (1m spell)

            Play(game, card);
            var drawnMinion = p.HandZone.Single(c => c is Minion);
            var drawnSpell = p.HandZone.Single(c => c is Spell);
            Check(drawnMinion.Cost == 1 && drawnSpell.Cost == 8,
                $"BOT_436 swaps minion (8->1) and spell (1->8) costs (got m={drawnMinion.Cost}, s={drawnSpell.Cost})");

            // Only one type in deck -> draw it, do not swap
            ClearDeck(p);
            AddToDeck(p, "EX1_383"); // 8m minion only
            Play(game, AddToHand(p, "BOT_436"));
            var onlyMinion = p.HandZone.First(c => c.Id != drawnMinion.Id && c is Minion);
            Check(onlyMinion.Cost == 8, "BOT_436 does not alter cost when only a minion is drawn");

            // A drawn minion whose draw-replacement trigger (EDR_260t) takes the last spell must not
            // make Lens draw that stale spell again.
            ClearDeck(p);
            AddToDeck(p, "EDR_260t"); // Illusory Greenwing: on being drawn it summons and draws a card
            AddToDeck(p, "CS2_023");  // the sole spell
            p.UsedMana = 0;
            Play(game, AddToHand(p, "BOT_436"));
            Check(p.DeckZone.Count == 0
                  && p.HandZone.Any(c => c is Spell && c.Card.Id == "CS2_023")
                  && p.BoardZone.Any(m => m.Card.Id == "EDR_260t")
                  && onlyMinion.Cost == 8,
                "BOT_436 survives a replacement draw taking the last spell and swaps nothing");
        });

        // BOT_444 Floop's Glorious Gloop: gain 1 temp mana per minion death THIS turn only.
        Case("BOT_444", CardClass.DRUID, (game, p, card) =>
        {
            p.UsedMana = 5; // 5 remaining mana
            Play(game, card); // costs 1 -> 4 remaining mana
            int before = p.RemainingMana;
            var d1 = Summon(p, "CS2_172");
            var d2 = Summon(p.Opponent, "CS2_172");
            d1.ToBeDestroyed = true;
            d2.ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();
            Check(p.RemainingMana == before + 2,
                $"BOT_444 grants +1 temporary mana for each minion death this turn (got {p.RemainingMana}, expected {before + 2})");

            EndTurn(game);
            EndTurn(game);
            int nextTurnMana = p.RemainingMana;
            var d3 = Summon(p.Opponent, "CS2_172");
            d3.ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();
            Check(p.RemainingMana == nextTurnMana,
                "BOT_444 expires at end of turn and does not grant mana on later turns");
        });

        // BOT_508 Necrium Vial: triggers a friendly minion's Deathrattle twice.
        Case("BOT_508", CardClass.ROGUE, (game, p, card) =>
        {
            var apple = Summon(p, "GIL_667"); // DR: heal 4 to own hero
            p.Hero.Damage = 10;
            Play(game, card, apple);
            Check(p.Hero.Damage == 2 && apple.Zone == p.BoardZone,
                "BOT_508 triggers friendly minion's Deathrattle twice without killing it");
        });

        // BOT_521 Ectomancy: summons copies of all interactable friendly Demons.
        Case("BOT_521", CardClass.WARLOCK, (game, p, card) =>
        {
            Summon(p, "CS2_065"); // Voidwalker (Demon)
            Summon(p, "CS2_182"); // Chillwind Yeti (non-Demon)
            var untouchableDemon = Summon(p, "CS2_065");
            untouchableDemon[GameTag.DORMANT] = 1;
            untouchableDemon[GameTag.UNTOUCHABLE] = 1;

            Play(game, card);
            Check(p.BoardZone.Count == 4
                  && p.BoardZone.Count(m => m.Card.Id == "CS2_065") == 3
                  && p.BoardZone.Count(m => m.Card.Id == "CS2_182") == 1,
                "BOT_521 copies only interactable friendly Demons");
        });

        // BOT_543 Omega Mind: at 10 Mana Crystals, spells have Lifesteal this turn only.
        Case("BOT_543", CardClass.SHAMAN, (game, p, card) =>
        {
            p.Hero.Damage = 10;
            Play(game, card); // at 10 Mana Crystals
            var bolt = AddToHand(p, "CS2_029"); // Fireball 6 dmg
            Play(game, bolt, p.Opponent.Hero);
            Check(p.Hero.Damage == 4, $"BOT_543 grants Lifesteal to spells this turn (damage={p.Hero.Damage}, expected 4)");

            EndTurn(game);
            EndTurn(game);
            var nextBolt = AddToHand(p, "CS2_029");
            Play(game, nextBolt, p.Opponent.Hero);
            Check(p.Hero.Damage == 4, "BOT_543 Lifesteal expires at end of turn");

            p.BaseMana = 5;
            p.UsedMana = 0;
            var lowMind = AddToHand(p, "BOT_543");
            Play(game, lowMind);
            var lowBolt = AddToHand(p, "CS2_024"); // Frostbolt 3 dmg
            Play(game, lowBolt, p.Opponent.Hero);
            Check(p.Hero.Damage == 4, "BOT_543 does not grant Lifesteal below 10 Mana Crystals");

            p.Hero.Damage = 13;
            p.BaseMana = 9;
            p.UsedMana = 0;
            var nineMind = AddToHand(p, "BOT_543");
            Play(game, nineMind);
            var nineBolt = AddToHand(p, "CS2_029"); // Fireball 6 dmg
            Play(game, nineBolt, p.Opponent.Hero);
            Check(p.Hero.Damage == 13, $"BOT_543 at 9 Mana Crystals grants no Lifesteal (got {p.Hero.Damage})");

            p.BaseMana = 11;
            p.UsedMana = 0;
            var elevenMind = AddToHand(p, "BOT_543");
            Play(game, elevenMind);
            var elevenBolt = AddToHand(p, "CS2_029"); // Fireball 6 dmg
            Play(game, elevenBolt, p.Opponent.Hero);
            Check(p.Hero.Damage == 7, $"BOT_543 at 11 Mana Crystals grants Lifesteal (got {p.Hero.Damage})");
        });

        // BOT_558 Test Subject: Deathrattle returns spells cast on it to hand.
        Case("BOT_558", CardClass.PRIEST, (game, p, card) =>
        {
            Play(game, card);
            var subject = (Minion)card;
            Play(game, AddToHand(p, "CS2_004"), subject); // Power Word: Shield
            subject.ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();
            Check(p.HandZone.Any(c => c.Card.Id == "CS2_004"),
                "BOT_558 returns friendly spells cast on it to hand on Deathrattle");
        });

        // BOT_563 Wargear: 5m 5/5 Magnetic.
        Case("BOT_563", CardClass.WARRIOR, (game, p, card) =>
        {
            var host = Summon(p, "BOT_031"); // 0/2 Goblin Bomb (Mech)
            PlayToBoard(game, card, 0);
            Check(host.AttackDamage == 5 && host.BaseHealth == 7 && card.Zone == p.SetasideZone,
                "BOT_563 magnetizes +5/+5 onto adjacent right Mech");
        });

        // BOT_566 Reckless Experimenter: DR minions cost (3) less (not below 1), die at end of turn (friendly only).
        Case("BOT_566", CardClass.PRIEST, (game, p, card) =>
        {
            var drLow = AddToHand(p, "EX1_029");  // Leper Gnome (1m DR) -> stays 1
            var drMid = AddToHand(p, "EX1_012");  // Bloodmage Thalnos (2m DR) -> becomes 1 (floor)
            var drHigh = AddToHand(p, "GIL_667"); // Rotten Applebaum (5m DR) -> becomes 2
            var nonDr = AddToHand(p, "CS2_182");  // Chillwind Yeti (4m non-DR) -> stays 4

            Play(game, card);
            game.AuraUpdate();
            Check(drLow.Cost == 1 && drMid.Cost == 1 && drHigh.Cost == 2 && nonDr.Cost == 4,
                $"BOT_566 reduces DR minion costs by 3 with floor 1 (low={drLow.Cost}, mid={drMid.Cost}, high={drHigh.Cost}, nonDr={nonDr.Cost})");

            var enemyDr = Summon(p.Opponent, "GIL_667");
            Play(game, drHigh);
            EndTurn(game);
            Check(drHigh.Zone == p.GraveyardZone, "BOT_566 destroys friendly DR minion played this turn at end of turn");
            Check(enemyDr.Zone == p.Opponent.BoardZone, "BOT_566 does not affect enemy DR minions");

            var oppPlayedDr = AddToHand(p.Opponent, "EX1_029");
            Play(game, oppPlayedDr);
            EndTurn(game);
            Check(oppPlayedDr.Zone == p.Opponent.BoardZone, "BOT_566 does not destroy enemy DR minions played while Experimenter is on board");
            game.AuraUpdate();
            Check(drMid.Cost == 1, "BOT_566 keeps cost floor at 1 on subsequent turns while alive");
        });

        // BOT_568 The Soularium: draws 3 cards; unplayed drawn cards are discarded at end of turn.
        Case("BOT_568", CardClass.WARLOCK, (game, p, card) =>
        {
            ClearDeck(p);
            AddToDeck(p, "CS2_182");
            AddToDeck(p, "CS2_182");
            AddToDeck(p, "CS2_182");
            var kept = AddToHand(p, "CS2_172");

            Play(game, card);
            Check(p.HandZone.Count == 4, "BOT_568 draws 3 cards");
            var onePlayed = p.HandZone.First(c => c.Id != kept.Id);
            Play(game, onePlayed);
            EndTurn(game);
            Check(p.HandZone.Count == 1 && p.HandZone[0].Id == kept.Id,
                "BOT_568 discards unplayed drawn cards at end of turn without discarding earlier hand cards");
        });

        // BOT_912 Kangor's Endless Army: resurrects friendly Mechs keeping ONLY Magnetic upgrades.
        Case("BOT_912", CardClass.PALADIN, (game, p, card) =>
        {
            var mech = Summon(p, "BOT_031"); // 0/2 Goblin Bomb
            var wargear = AddToHand(p, "BOT_563"); // 5/5 Magnetic
            PlayToBoard(game, wargear, 0); // magnetize onto BOT_031 -> 5/7
            Generic.AddEnchantmentBlock(game, Cards.FromId("BOT_566e"), p.Hero, mech); // non-Magnetic enchantment
            Check(mech.AttackDamage == 5 && mech.BaseHealth == 7, "Mech has Wargear magnetic upgrade before death");

            mech.ToBeDestroyed = true;
            game.DeathProcessingAndAuraUpdate();

            p.UsedMana = 0;
            Play(game, card);
            Check(p.BoardZone.Count == 1, "BOT_912 resurrects 1 dead Mech");
            var resurrected = p.BoardZone[0];
            Check(resurrected.Card.Id == "BOT_031"
                  && resurrected.AttackDamage == 5 && resurrected.BaseHealth == 7,
                $"BOT_912 keeps Magnetic upgrade stats (got {resurrected.AttackDamage}/{resurrected.BaseHealth})");
            Check(resurrected.AppliedEnchantments == null
                  || resurrected.AppliedEnchantments.All(e => e.Card.Id != "BOT_566e"),
                "BOT_912 does not re-apply non-Magnetic enchantments");
        });
    }
}
