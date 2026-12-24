using System;
using System.Collections.Generic;
using System.Linq;
using SabberStoneCore.Actions;
using SabberStoneCore.CardSets.Client.Adventures.NefarianRises;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

// Nefarian Rises! (co-op Tavern Brawl): the shared team result (CoopRules), Nefarian's side switch, phases and schedule, his spells
// and the brawl's player cards (CardSets/Client/Adventures/NefarianRises*).
internal static class NefarianRisesProof
{
    private static void Check(bool value, string message) => Core2026Proof.Check(value, "nefarian rises: " + message);

    private const GameTag HealthPhase = (GameTag)34712, AttackPhase = (GameTag)34713;

    // A co-op game: Player 1 (Priest) starts, Nefarian stands on Player 2's (Shaman's) side.
    internal static Game Brawl(int seed = 7, bool coop = true, bool boss = true, int health = 0)
    {
        var config = new GameConfig {
            StartPlayer = 1, Player1HeroClass = CardClass.PRIEST, Player2HeroClass = CardClass.SHAMAN,
            Player1Deck = Enumerable.Repeat("CS2_182", 20).Select(Cards.FromId).ToList(),
            Player2Deck = Enumerable.Repeat("CS2_120", 20).Select(Cards.FromId).ToList(),
            Shuffle = false, SkipMulligan = true, History = true, RandomSeed = seed, SkipCoin = true, Coop = coop,
            Player2StartingBoard = boss ? new[] { NefarianBoss.BossId } : null,
            Player1StartingHealth = health, Player2StartingHealth = health,
        };
        var game = new Game(config);
        game.StartGame();
        return game;
    }

    private static Minion Boss(Game game) => NefarianBoss.Find(game);

    // The MISSION_EVENT values sent on the game entity, in order, without the resets to 0.
    private static List<int> Voices(Game game) => game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryTagChange>()
        .Where(t => t.EntityId == game.Id && t.Tag == GameTag.MISSION_EVENT && t.Value != 0).Select(t => t.Value).ToList();

    private static Game Reload(Game game) => Game.LoadSnapshot(game.SaveSnapshot());

    // The META_DATA TARGET ids directly inside Nefarian's trigger block that plays the given spell's effect (after mark).
    private static HashSet<int> Aimed(Game game, int mark, string spell)
    {
        var entries = game.PowerHistory.Full.Skip(mark).ToList();
        var ids = new HashSet<int>();
        int open = entries.FindIndex(e => e is SabberStoneCore.Kettle.PowerHistoryBlockStart b && b.BlockType == BlockType.TRIGGER
            && b.EffectIndex == NefarianBoss.SpellEffect(spell) && game.IdEntityDic.TryGetValue(b.Source, out var owner) && NefarianBoss.IsBoss(owner));
        if (open < 0) return ids;
        int depth = 0;
        foreach (var e in entries.Skip(open + 1))
        {
            if (e is SabberStoneCore.Kettle.PowerHistoryBlockStart) depth++;
            else if (e is SabberStoneCore.Kettle.PowerHistoryBlockEnd && depth-- == 0) break;
            else if (depth == 0 && e is SabberStoneCore.Kettle.PowerHistoryMetaData m && m.Type == MetaDataType.TARGET) ids.UnionWith(m.Info);
        }
        return ids;
    }

    // The spell played from hand by the player (his spells cost nothing and need no target).
    private static void Cast(Game game, Controller player, string id) => Play(game, player, id);

    private static List<string> Graveyards(Game game) =>
        game.Player1.GraveyardZone.Concat(game.Player2.GraveyardZone).Where(p => p.Card.Type == CardType.SPELL).OrderBy(p => p.Id)
            .Select(p => p.Card.Id).ToList();

    [GroupProof("nefarian-rises")]
    internal static void Run()
    {
        TeamResult();
        Board();
        Phases();
        Schedule();
        Spells();
        UpdatedPrintings();
        PlayerCards();
        Content();
        Console.WriteLine("PASS nefarian rises: team result, side switch, phases, schedule, spells, player cards, shipped decks");
    }

    private static void TeamResult()
    {
        // A hero falls: both players lose.
        Game fall = Brawl(boss: false);
        fall.Player1.Hero.Damage = 26;
        Cast(fall, fall.Player1, NefarianBoss.Immolate4);
        Check(fall.State == State.COMPLETE && fall.Player1.PlayState == PlayState.LOST && fall.Player2.PlayState == PlayState.LOST,
            "a defeated hero loses for both");

        // A hero killed by an end-of-turn trigger ends the game there: no next turn, no draw (playtest 3).
        Game endTurn = Brawl(boss: false);
        Summon(endTurn.Player1, "EX1_298");
        endTurn.Player2.Hero.Damage = endTurn.Player2.Hero.BaseHealth - 1;
        int turn = endTurn.Turn, hand = endTurn.Player2.HandZone.Count;
        endTurn.Process(EndTurnTask.Any(endTurn.Player1));
        Check(endTurn.State == State.COMPLETE && endTurn.Player1.PlayState == PlayState.LOST && endTurn.Player2.PlayState == PlayState.LOST,
            "end-of-turn lethal loses for both");
        Check(endTurn.Turn == turn && endTurn.Player2.HandZone.Count == hand, "a finished game starts no new turn (turn "
            + turn + "->" + endTurn.Turn + ", hand " + hand + "->" + endTurn.Player2.HandZone.Count + ")");

        // Either player concedes: both lose.
        Game concede = Brawl();
        Check(concede.Process(ConcedeTask.Any(concede.Player2)), "concede accepted");
        Check(concede.Player1.PlayState == PlayState.LOST && concede.Player2.PlayState == PlayState.LOST, "a concession loses for both");

        // Nefarian dies: both win (his last phase, 1 Health left).
        Game win = Brawl();
        var boss = Boss(win);
        boss[HealthPhase] = 2; boss[AttackPhase] = 2;
        boss.Damage = 199;
        Attack(win, Summon(win.Player1, "CS2_182"), boss);
        Check(win.State == State.COMPLETE && win.Player1.PlayState == PlayState.WON && win.Player2.PlayState == PlayState.WON,
            "Nefarian defeated wins for both (" + win.State + " " + win.Player1.PlayState + " " + win.Player2.PlayState + " dead=" + boss.IsDead
            + " zone=" + boss.Zone?.Type + " hp=" + boss.Health + " defeated=" + CoopRules.IsBossDefeated(win) + " deathrattle=" + boss.Card.Deathrattle + ")");
        Check(CoopRules.IsBossDefeated(win), "boss marked defeated");

        Game mutual = Brawl();
        var last = Boss(mutual);
        last[HealthPhase] = 2;
        last[AttackPhase] = 2;
        last.Damage = 199;
        last.AttackDamage = 1;
        mutual.Player1.Hero.Damage = mutual.Player1.Hero.BaseHealth - 1;
        mutual.Player1.Hero.AttackDamage = 1;
        Check(mutual.Process(HeroAttackTask.Any(mutual.Player1, last)), "mutual lethal hero swing accepted");
        Check(mutual.Player1.PlayState == PlayState.LOST && mutual.Player2.PlayState == PlayState.LOST, "retaliation loses for both");

        // Without Coop the same death of a hero is an ordinary win for the other player.
        Game plain = Brawl(coop: false, boss: false);
        plain.Player1.Hero.Damage = 26;
        Cast(plain, plain.Player1, NefarianBoss.Immolate4);
        Check(plain.Player1.PlayState == PlayState.LOST && plain.Player2.PlayState == PlayState.WON, "ordinary games unchanged");
        Check(!CoopRules.IsCoop(plain) && CoopRules.IsCoop(Reload(Brawl())), "co-op mark only when set, kept by a snapshot");
    }

    private static void Board()
    {
        Game game = Brawl(health: 300);
        var boss = Boss(game);
        Check(boss.Controller == game.Player2 && boss.AttackDamage == 0 && boss.Health == 200 && boss.HasTaunt, "0/200 Taunt on Player 2's side");
        Check(boss.CantBeTargetedBySpells && !boss.CantBeTargetedByHeroPowers, "can't be targeted by spells");
        Check(game.Player1.Hero.HeroPower.TargetingRequirements(boss), "Lesser Heal can target Nefarian");
        var smite = (Spell)Entity.FromCard(game.Player1, Cards.FromId("CS1_130"));
        Check(!smite.TargetingRequirements(boss), "Holy Smite cannot target Nefarian");
        Check(!boss.Card.Deathrattle && boss[GameTag.DEATHRATTLE] == 0, "no Deathrattle (the client would show its skull)");
        // His hover (the client's custom keyword effect) rides on every full entity, so a hot-seat swap keeps it.
        Check(SabberStoneCore.Kettle.PowerHistoryBuilder.FullEntity(boss).Entity.Tags.TryGetValue(GameTag.CUSTOM_KEYWORD_EFFECT, out int hover)
            && hover == 1, "his full entity carries the hover tag");
        // The client's mission script finds him through the game entity's first script entity: his voice lines need it.
        Check(game[GameTag.TAG_SCRIPT_DATA_ENT_1] == boss.Id, "the game entity names him for the mission script");
        int mark = game.PowerHistory.Full.Count;
        End(game);
        Check(boss.Controller == game.Player1, "after Player 1's turn he stands on Player 1's side");
        // The side switch sits in a trigger block of his that names his swap effect.
        var after = game.PowerHistory.Full.Skip(mark).ToList();
        int swap = after.FindIndex(e => e is SabberStoneCore.Kettle.PowerHistoryBlockStart b && b.BlockType == BlockType.TRIGGER
            && b.Source == boss.Id && b.EffectIndex == NefarianBoss.SwapEffect);
        int control = after.FindIndex(e => e is SabberStoneCore.Kettle.PowerHistoryTagChange t && t.EntityId == boss.Id
            && t.Tag == GameTag.CONTROLLER && t.Value == game.Player1.PlayerId);
        int close = swap < 0 ? -1 : after.FindIndex(swap + 1, e => e is SabberStoneCore.Kettle.PowerHistoryBlockEnd);
        Check(swap >= 0 && control > swap && close > control, "his side switch plays his swap effect (block " + swap + ", control "
            + control + ", end " + close + ")");
        End(game);
        Check(boss.Controller == game.Player2, "after Player 2's turn back on Player 2's side");

        // A full side: every minion there is destroyed and he takes his place.
        Game full = Brawl(health: 300);
        for (int i = 0; i < 7; i++) Summon(full.Player1, "CS2_182");
        End(full);
        Check(Boss(full).Controller == full.Player1, "full side: he moved");
        // untouchable-ok: proof counts the whole board.
        Check(full.Player1.BoardZone.All(m => NefarianBoss.IsBoss(m) || m.Card.Id == NefarianBoss.RuneMinion), "full side: its minions destroyed");

        Game refill = Brawl(health: 300);
        for (int i = 0; i < 7; i++) Summon(refill.Player1, "LOE_089");
        End(refill);
        Check(Boss(refill).Controller == refill.Player1 && refill.Player1.BoardZone.IsFull, "Deathrattles leave room for the boss");

        // Reloaded from a snapshot he keeps switching.
        Game reloaded = Reload(Brawl(health: 300));
        End(reloaded);
        Check(Boss(reloaded).Controller == reloaded.Player1, "snapshot: switch still runs");
    }

    private static void Phases()
    {
        // 160: the hit stops at 160, he is Immune for the rest of the turn, gains 5 Attack and casts Don't Push Me! and
        // Elemental Eruption.
        Game game = Brawl(health: 300);
        var boss = Boss(game);
        boss.Damage = 38;
        var striker = Summon(game.Player1, "CS2_182");
        Attack(game, striker, boss);
        Check(boss.Health == 160, "160: the hit stops at the threshold (" + boss.Health + ")");
        Check(boss.IsImmune && boss.AttackDamage == 5 && boss[HealthPhase] == 1 && boss[AttackPhase] == 1, "160: Immune, 5 Attack");
        var graves = Graveyards(game);
        Check(graves.Contains(NefarianBoss.DontPush) && graves.Contains(NefarianBoss.Eruption), "160: Don't Push Me! and Elemental Eruption");
        Cast(game, game.Player1, NefarianBoss.Missiles10);
        Check(boss.Health == 160, "160: Immune for the rest of the turn");
        // While he is Immune his Taunt protects nobody, but the teammate's side stays out of reach (only boss-side targets).
        var mate = Summon(game.Player2, "CS2_120");
        var eager = Summon(game.Player1, "CS2_182");
        eager.IsExhausted = false;
        Check(!eager.ValidAttackTargets.Any() && !eager.CanAttack, "Immune Nefarian: no attack on the teammate's hero or minions ("
            + string.Join(",", eager.ValidAttackTargets.Select(t => t.Card.Id)) + ")");
        Check(game.Player1.Hero.ValidAttackTargets.All(CoopRules.IsBossSide), "hero attacks: boss side only");
        // The options the client is offered come from Controller.Options (its own target generator).
        var offered = game.Player1.Options().Where(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK || t.PlayerTaskType == PlayerTaskType.HERO_ATTACK).ToList();
        Check(offered.All(t => CoopRules.IsBossSide((ICharacter)t.Target)), "Immune Nefarian: no attack option on the teammate's side ("
            + string.Join(",", offered.Select(t => t.Target?.Card.Id)) + ")");
        Kill(game, mate);
        End(game);
        Check(!boss.IsImmune, "160: Immune ends with the turn");

        // 60: Glorious Finale and Twisted Light (heals him 30, 30 damage to every other minion), 10 Attack.
        End(game);
        boss.Damage = boss.BaseHealth - 62;
        var third = Summon(game.Player1, "CS2_182");
        Attack(game, third, boss);
        Check(boss[HealthPhase] == 2 && boss.AttackDamage == 10, "60: second phase, 10 Attack (" + boss.AttackDamage + ")");
        Check(boss.Health == 90, "60: Twisted Light heals him to 90 (" + boss.Health + ")");
        Check(Graveyards(game).Contains(NefarianBoss.Glorious) && Graveyards(game).Contains(NefarianBoss.TwistedLight), "60: Glorious Finale, Twisted Light");
        // untouchable-ok: proof reads the whole board.
        Check(game.Player1.BoardZone.Concat(game.Player2.BoardZone).All(m => NefarianBoss.IsBoss(m)), "60: Twisted Light clears the board");
        // His voice lines (client mission events) across both thresholds: true power + Elemental Eruption at 160, then
        // the second Attack gain, Glorious Finale and Twisted Light at 60.
        var voices = Voices(game);
        Check(voices.SequenceEqual(new[] { NefarianBoss.VoiceTruePower, NefarianBoss.VoiceShaman, NefarianBoss.VoiceDestroyYou,
            NefarianBoss.VoiceFinale, NefarianBoss.VoicePriest }), "voice lines at the thresholds (" + string.Join(",", voices) + ")");
        Check(game[GameTag.MISSION_EVENT] == 0, "the voice tag is back at 0 (a seat swap resends the game entity)");

        // One hit can't skip a phase: from 200 straight past 160 stops at 160.
        Game big = Brawl(health: 300);
        var giant = Summon(big.Player1, "CS2_182");
        giant.AttackDamage = 100;
        Attack(big, giant, Boss(big));
        Check(Boss(big).Health == 160, "a 100-damage hit stops at 160");

        // Too slow: after AttackAdvanceTurns of his casts in one attack phase he gains 5 Attack on his own.
        Game slow = Brawl(health: 1000);
        for (int i = 0; i < NefarianBoss.AttackAdvanceTurns; i++) End(slow);
        Check(Boss(slow).AttackDamage == 5 && Boss(slow)[HealthPhase] == 0, "time advances the attack phase (" + Boss(slow).AttackDamage + ")");
    }

    private static void Schedule()
    {
        // Seeded: the same seed casts the same spells; every cast is from his pool or a phase spell; never the same choice twice
        // in a row.
        List<string> Run(int seed)
        {
            Game game = Brawl(seed, health: 1000);
            for (int i = 0; i < 10; i++) End(game);
            Check(!game.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryTagChange>()
                .Any(t => t.EntityId == Boss(game).Id && t.Tag == GameTag.CAST_RANDOM_SPELLS && t.Value == 1),
                "boss spells must not fold into a missing parent tile");
            return Graveyards(game);
        }
        var a = Run(3); var b = Run(3);
        Check(a.SequenceEqual(b), "same seed, same schedule");
        var pool = new HashSet<string>(NefarianBoss.Pool(0, 0)) { NefarianBoss.DontPush };
        Check(a.All(id => pool.Contains(id)), "casts come from the first pool: " + string.Join(",", a));
        Check(a.Count >= 3, "he casts most turns (" + a.Count + " of 10)");
        Check(!a.Zip(a.Skip(1), (x, y) => x == y).Any(same => same), "no spell twice in a row");
        // Nor two turns of rest in a row (live 2026-11-23: a rest was kept as -1, which a tag reads back as 0, "no choice yet").
        for (int seed = 1; seed <= 12; seed++)
        {
            Game game = Brawl(seed, health: 1000);
            bool rested = false;
            for (int i = 0; i < 11; i++)
            {
                int spells = Graveyards(game).Count;
                End(game);
                bool rest = Graveyards(game).Count == spells;
                Check(!(rest && rested), "seed " + seed + ": two turns of rest in a row (turn " + (i + 1) + ")");
                rested = rest;
            }
        }
        Check(NefarianBoss.Pool(2, 2).All(id => id == NefarianBoss.Cleave7 || id == NefarianBoss.Runes || id == NefarianBoss.Missiles10
            || id == NefarianBoss.Immolate7) && !NefarianBoss.Pool(0, 2).Contains(NefarianBoss.Bamboozle), "late pools");
    }

    private static void Spells()
    {
        // His spells play the effects his own card holds: each hit of Flame Missiles lands directly in his trigger block that
        // names the missile effect, so the client's effect finds its targets there (no attribution block per hit).
        Game visual = Brawl(health: 300);
        Summon(visual.Player1, "CS2_182");
        var nefarian = Boss(visual);
        int mark = visual.PowerHistory.Full.Count;
        Cast(visual, visual.Player1, NefarianBoss.Missiles5);
        var entries = visual.PowerHistory.Full.Skip(mark).ToList();
        int open = entries.FindIndex(e => e is SabberStoneCore.Kettle.PowerHistoryBlockStart b && b.BlockType == BlockType.TRIGGER
            && b.Source == nefarian.Id && b.EffectIndex == NefarianBoss.SpellEffect(NefarianBoss.Missiles5));
        int shut = open < 0 ? -1 : entries.FindIndex(open + 1, e => e is SabberStoneCore.Kettle.PowerHistoryBlockStart
            || e is SabberStoneCore.Kettle.PowerHistoryBlockEnd);
        int hits = open < 0 || shut < 0 ? 0 : entries.Skip(open + 1).Take(shut - open - 1).Count(e => e is SabberStoneCore.Kettle.PowerHistoryTagChange t
            && t.Tag == GameTag.DAMAGE);
        Check(open >= 0 && shut > open && entries[shut] is SabberStoneCore.Kettle.PowerHistoryBlockEnd && hits == 5,
            "Flame Missiles play his missile effect with all 5 hits inside (block " + open + ", end " + shut + ", hits " + hits + ")");
        Check(NefarianBoss.SpellEffect(NefarianBoss.DontPush) == 0 && NefarianBoss.SpellEffect(NefarianBoss.Glorious) == 0,
            "Don't Push Me! and Glorious Finale have no effect");
        // Spells whose resolution names no target of its own still give his effect its targets (live 2026-11-23: the Rune's
        // effect, given none, never played).
        Game runeAim = Brawl(health: 300);
        int runeMark = runeAim.PowerHistory.Full.Count;
        Cast(runeAim, runeAim.Player1, NefarianBoss.Rune);
        var runeIds = runeAim.Player1.BoardZone.Where(m => m.Card.Id == NefarianBoss.RuneMinion).Select(m => m.Id).ToList();
        Check(runeIds.Count == 1 && Aimed(runeAim, runeMark, NefarianBoss.Rune).SetEquals(runeIds), "Explosive Rune aims his effect at the Rune");
        Game hands = Brawl(health: 300);
        int handsMark = hands.PowerHistory.Full.Count;
        Cast(hands, hands.Player1, NefarianBoss.Bamboozle);
        Check(Aimed(hands, handsMark, NefarianBoss.Bamboozle).SetEquals(new[] { hands.Player1.Hero.Id, hands.Player2.Hero.Id }),
            "Bamboozle aims his effect at both heroes");
        Game light = Brawl(health: 300);
        var lit = Summon(light.Player1, "CS2_182");
        Boss(light).Damage = 50;
        int lightMark = light.PowerHistory.Full.Count;
        Cast(light, light.Player1, NefarianBoss.TwistedLight);
        Check(Aimed(light, lightMark, NefarianBoss.TwistedLight).IsSupersetOf(new[] { lit.Id, Boss(light).Id }),
            "Twisted Light aims his effect at himself and every other minion");

        // Bamboozle: the hands swap.
        Game swap = Brawl(boss: false);
        var first = swap.Player1.HandZone.Select(p => p.Id).ToList();
        var second = swap.Player2.HandZone.Select(p => p.Id).ToList();
        Cast(swap, swap.Player1, NefarianBoss.Bamboozle);
        Check(swap.Player2.HandZone.Select(p => p.Id).OrderBy(i => i).SequenceEqual(first.OrderBy(i => i))
            && swap.Player1.HandZone.Select(p => p.Id).OrderBy(i => i).SequenceEqual(second.OrderBy(i => i)), "Bamboozle swaps hands");
        Check(swap.Player2.HandZone.All(p => p.Controller == swap.Player2), "Bamboozle: new owners");
        // Each Bamboozle he casts says its line, the second one too.
        for (int seed = 1; ; seed++)
        {
            Check(seed < 40, "a seed with two Bamboozles in 24 turns");
            Game talk = Brawl(seed: seed, health: 300);
            for (int turn = 0; turn < 24 && talk.State == State.RUNNING; turn++) End(talk);
            int casts = Graveyards(talk).Count(id => id == NefarianBoss.Bamboozle);
            if (casts < 2) continue;
            int lines = Voices(talk).Count(v => v == NefarianBoss.VoiceManipulated);
            Check(lines == casts, "Bamboozle: a voice line per cast (" + lines + " for " + casts + ", seed " + seed + ")");
            break;
        }

        // Uneven and full hands swap completely (live 2026-11-22: 6 and 7 cards left 3 behind).
        foreach (var (left, right) in new[] { (6, 7), (2, 9), (10, 10), (0, 5) })
        {
            Game uneven = Brawl(boss: false);
            foreach (var player in new[] { uneven.Player1, uneven.Player2 })
                foreach (var card in player.HandZone.ToList()) player.HandZone.Remove(card);
            for (int i = 0; i < left; i++) Add(uneven.Player1, "CS2_182");
            for (int i = 0; i < right; i++) Add(uneven.Player2, "CS2_120");
            var leftIds = uneven.Player1.HandZone.Select(p => p.Id).ToList();
            var rightIds = uneven.Player2.HandZone.Select(p => p.Id).ToList();
            var bamboozle = Cards.FromId(NefarianBoss.Bamboozle);
            var spell = (Spell)Entity.FromCard(uneven.Player2, bamboozle);
            new SabberStoneCore.EffectSystem.EffectContext(uneven, uneven.Player2.Id, spell.Id).CastSpell(spell.Id, HistoryCastKind.Effect);
            Check(uneven.Player1.HandZone.Select(p => p.Id).SequenceEqual(rightIds) && uneven.Player2.HandZone.Select(p => p.Id).SequenceEqual(leftIds),
                "Bamboozle swaps " + left + " and " + right + " cards completely, in order (" + uneven.Player1.HandZone.Count + "/" + uneven.Player2.HandZone.Count + ")");
            Check(uneven.Player1.HandZone.All(p => p.Controller == uneven.Player1 && p[GameTag.CONTROLLER] == 1)
                && uneven.Player2.HandZone.All(p => p.Controller == uneven.Player2 && p[GameTag.CONTROLLER] == 2), "Bamboozle: owners after " + left + "/" + right);
        }

        // Cleave: 4 to a minion and its owner.
        Game cleave = Brawl(boss: false);
        var yeti = Summon(cleave.Player2, "CS2_182");
        Cast(cleave, cleave.Player1, NefarianBoss.Cleave4);
        Check(yeti.Damage == 4 && cleave.Player2.Hero.Damage == 4, "Cleave: minion and owner");

        // Immolate: each hero.
        Game immolate = Brawl(boss: false);
        Cast(immolate, immolate.Player1, NefarianBoss.Immolate7);
        Check(immolate.Player1.Hero.Damage == 7 && immolate.Player2.Hero.Damage == 7, "Immolate: 7 to each hero");

        // Explosive Rune: lands on the caster's side and explodes at the start of its owner's turn for 9.
        Game rune = Brawl(boss: false);
        Cast(rune, rune.Player1, NefarianBoss.Rune);
        // untouchable-ok: proof reads the board.
        var runeMinion = rune.Player1.BoardZone.Single(m => m.Card.Id == NefarianBoss.RuneMinion);
        Check(runeMinion.HasTaunt && runeMinion.Health == 3, "Explosive Rune: 0/3 Taunt on the caster's side");
        // Flame Missiles never hit it.
        Cast(rune, rune.Player1, NefarianBoss.Missiles10);
        Check(runeMinion.Damage == 0 && rune.Player1.Hero.Damage + rune.Player2.Hero.Damage == 10, "Flame Missiles: 10 on heroes, never a Rune");
        // A hero brought to 0 takes no more missiles (playtest 5): the rest go to the living.
        Game dying = Brawl(boss: false);
        dying.Player2.Hero.Damage = dying.Player2.Hero.BaseHealth - 1;
        Cast(dying, dying.Player1, NefarianBoss.Missiles10);
        Check(dying.Player2.Hero.Health == 0 && dying.Player1.Hero.Damage == 9, "Flame Missiles: none wasted on a dead hero (P2 hp "
            + dying.Player2.Hero.Health + ", P1 damage " + dying.Player1.Hero.Damage + ")");
        int before = rune.Player1.Hero.Damage;
        End(rune); End(rune);
        Check(rune.Player1.Hero.Damage == before + 9 && runeMinion.IsDead, "Explosive Rune: 9 to its owner at the start of the turn");

        // In a co-op game a Rune on the teammate's side can be attacked (it is boss-side), the teammate's hero cannot.
        Game runeAttack = Brawl(boss: false);
        Summon(runeAttack.Player2, NefarianBoss.RuneMinion);
        var attacker = Summon(runeAttack.Player1, "CS2_182");
        attacker.IsExhausted = false;
        // untouchable-ok: proof reads the board.
        var enemyRune = runeAttack.Player2.BoardZone.Single(m => m.Card.Id == NefarianBoss.RuneMinion);
        Check(attacker.ValidAttackTargets.SequenceEqual(new ICharacter[] { enemyRune }), "co-op: a Rune is attackable, the teammate's hero is not");
        // A teammate's Taunt minion next to a Rune: the options offer the Rune only.
        Summon(runeAttack.Player2, "CS2_179");
        enemyRune.HasTaunt = false;
        Check(attacker.ValidAttackTargets.Contains(enemyRune), "friendly Taunt cannot mask a non-Taunt boss-side target");
        var runeOptions = runeAttack.Player1.Options().Where(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK).Select(t => t.Target).ToList();
        Check(runeOptions.Count == 1 && runeOptions[0] == enemyRune, "co-op options: a teammate Taunt minion is not attackable ("
            + string.Join(",", runeOptions.Select(t => t.Card.Id)) + ")");
        Attack(runeAttack, attacker, enemyRune);
        Check(enemyRune.Damage == 3 || enemyRune.IsDead, "co-op: the Rune takes the hit");

        // Explosive Runes: one per side.
        Game runes = Brawl(boss: false);
        Cast(runes, runes.Player1, NefarianBoss.Runes);
        // untouchable-ok: proof reads the boards.
        Check(runes.Player1.BoardZone.Count(m => m.Card.Id == NefarianBoss.RuneMinion) == 1
            && runes.Player2.BoardZone.Count(m => m.Card.Id == NefarianBoss.RuneMinion) == 1, "Explosive Runes: one per side");
        int incomingDamage = runes.Player2.Hero.Damage;
        End(runes);
        Check(runes.Player2.Hero.Damage == incomingDamage + 9 && runes.Player1.BoardZone.Interactable.Any(m => m.Card.Id == NefarianBoss.RuneMinion), "incoming Rune explodes before actions, outgoing Rune remains");

        // Elemental Eruption: 4-6 to every other minion, not Nefarian.
        Game eruption = Brawl();
        var a = Summon(eruption.Player1, "CS2_182"); var b = Summon(eruption.Player2, "CS2_182");
        Cast(eruption, eruption.Player1, NefarianBoss.Eruption);
        Check(a.Damage >= 4 && a.Damage <= 6 && b.Damage >= 4 && b.Damage <= 6 && Boss(eruption).Damage == 0, "Elemental Eruption: 4-6, not Nefarian");
    }

    // data/coop/nefarian-rises-v1.json: both seats hold 30 cards, every card plays in this engine, the boss is Nefarian.
    private static void Content([System.Runtime.CompilerServices.CallerFilePath] string here = "")
    {
        string file = null;
        foreach (string start in new[] { System.IO.Path.GetDirectoryName(here), System.IO.Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var dir = string.IsNullOrEmpty(start) ? null : new System.IO.DirectoryInfo(start); dir != null && file == null; dir = dir.Parent)
            {
                string candidate = System.IO.Path.Combine(dir.FullName, "data", "coop", "nefarian-rises-v1.json");
                if (System.IO.File.Exists(candidate)) file = candidate;
            }
        Check(file != null, "data/coop/nefarian-rises-v1.json not found");
        using var json = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(file));
        var root = json.RootElement;
        Check(root.GetProperty("schema").GetString() == "solostone.coop/1", "content: schema");
        Check(root.GetProperty("boss").GetString() == NefarianBoss.BossId, "content: the boss is Nefarian");
        Check(root.GetProperty("client").GetProperty("scenario").GetInt32() == 1865, "content: scenario 1865 (TB_COOPV3)");
        Check(root.TryGetProperty("handoverScreen", out var handover) && handover.ValueKind == System.Text.Json.JsonValueKind.False,
            "content: a team shares the screen, no handover screen");
        var seats = root.GetProperty("seats").EnumerateArray().ToList();
        Check(seats.Count == 2, "content: two seats");
        foreach (var seat in seats)
        {
            string hero = seat.GetProperty("hero").GetString();
            Check(Cards.FromId(hero)?.Type == CardType.HERO, "content: hero " + hero);
            if (seat.TryGetProperty("skin", out var skin)) Check(Cards.FromId(skin.GetString()) != null, "content: skin " + skin.GetString());
            var deck = seat.GetProperty("deck").EnumerateArray().Select(id => id.GetString()).ToList();
            Check(deck.Count == 30, "content: " + hero + " deck has 30 cards (" + deck.Count + ")");
            var missing = deck.Where(id => { var card = Cards.FromId(id); return card == null || !card.Implemented; }).Distinct().ToList();
            Check(missing.Count == 0, "content: unimplemented cards in " + hero + "'s deck: " + string.Join(", ", missing));
        }
    }

    private static void UpdatedPrintings()
    {
        Game game = Brawl();
        var player = game.Player1;
        var target = Summon(game.Player2, "CS2_182");
        var convert = Add(player, "AT_015");
        Check(convert.Cost == 3 && Add(player, "EX1_339").Cost == 2, "co-op Priest spell costs");
        PlayEntity(game, player, convert, target);
        Check(player.HandZone.Any(c => c.Card.Id == target.Card.Id && c.Cost == 1), "Convert sets the copy to one mana");
        var golem = (Minion)Play(game, player, "EX1_089");
        Check(golem.AttackDamage == 4 && golem.Health == 2 && golem.HasCharge, "Arcane Golem has Charge");
        var mukla = (Minion)Play(game, player, "EX1_014");
        Check(mukla.AttackDamage == 5 && mukla.Health == 6, "updated King Mukla");
        var cairne = (Minion)Play(game, player, "EX1_110");
        Check(cairne.AttackDamage == 5 && cairne.Health == 5 && cairne.HasTaunt, "updated Cairne");
        cairne.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(player.BoardZone.Any(m => m.Card.Id == "EX1_110t" && m.AttackDamage == 5 && m.Health == 5), "updated Baine");
        var ordinary = Brawl(coop: false, boss: false).Player1;
        Check(Add(ordinary, "AT_015").Cost == 2 && Add(ordinary, "EX1_339").Cost == 3
            && !Add(ordinary, "EX1_089").Card.Charge && Add(ordinary, "EX1_014").Card.Health == 5
            && !Add(ordinary, "EX1_110").Card.Taunt, "co-op leaves shared definitions unchanged");
    }

    private static void PlayerCards()
    {
        // Main Tank: +2/+2 to every other minion on both sides, not the Boss.
        Game tank = Brawl();
        var mine = Summon(tank.Player1, "CS2_120"); var theirs = Summon(tank.Player2, "CS2_120");
        var played = (Minion)Play(tank, tank.Player1, "TB_Coopv3_104");
        Check(mine.AttackDamage == 4 && mine.Health == 5 && theirs.AttackDamage == 4 && theirs.Health == 5, "Main Tank: both sides +2/+2");
        Check(Boss(tank).AttackDamage == 0 && Boss(tank).Health == 200 && played.AttackDamage == 4, "Main Tank: not the Boss, not itself");

        // Raid Healer: healing your hero heals the teammate as much; two Raid Healers don't echo forever.
        Game raid = Brawl(boss: false);
        Summon(raid.Player1, "TB_Coopv3_105"); Summon(raid.Player2, "TB_Coopv3_105");
        raid.Player1.Hero.Damage = 10; raid.Player2.Hero.Damage = 10;
        Play(raid, raid.Player1, "CS2_007", raid.Player1.Hero);
        Check(raid.Player1.Hero.Damage == 2 && raid.Player2.Hero.Damage == 2, "Raid Healer: teammate healed 8, once ("
            + raid.Player1.Hero.Damage + "," + raid.Player2.Hero.Damage + ")");

        // Dragonscale Warrior: the player who targets it with a spell draws.
        Game scale = Brawl(boss: false);
        var warrior = Summon(scale.Player2, "TB_Coopv3_100");
        int hand = scale.Player1.HandZone.Count;
        Play(scale, scale.Player1, "CS2_236", warrior);
        Check(scale.Player1.HandZone.Count == hand + 1, "Dragonscale Warrior: the targeting player draws");
        // A hero power or an attack on it is no spell: the trigger stays silent (a fired trigger flashes the card on screen).
        Game quiet = Brawl(boss: false);
        var quietWarrior = Summon(quiet.Player2, "TB_Coopv3_100");
        quiet.Player1.BaseMana = 10; quiet.Player1.UsedMana = 0;
        int quietHand = quiet.Player1.HandZone.Count;
        Check(quiet.Process(HeroPowerTask.Any(quiet.Player1, quietWarrior)), "Lesser Heal on Dragonscale Warrior accepted");
        Check(quiet.Player1.HandZone.Count == quietHand && !quiet.PowerHistory.Full.OfType<SabberStoneCore.Kettle.PowerHistoryBlockStart>()
            .Any(b => b.BlockType == BlockType.TRIGGER && b.Source == quietWarrior.Id), "Dragonscale Warrior: no trigger on a hero power");

        // Freewheeling Skulker: switches sides at the end of its owner's turn and becomes a Team Player.
        Game skulk = Brawl(boss: false);
        var skulker = Summon(skulk.Player1, "TB_Coopv3_101");
        End(skulk);
        Check(skulker.Controller == skulk.Player2 && skulker[GameTag.IMMUNE_WHILE_ATTACKING] == 1, "Freewheeling Skulker: switched, Immune while attacking");

        End(skulk);
        Check(skulker.Controller == skulk.Player1 && skulker[GameTag.IMMUNE_WHILE_ATTACKING] == 0, "return to original side removes Team Player");

        // Intrepid Dragonstalker: +1/+1 whenever any player plays a card.
        Game stalk = Brawl(boss: false);
        var stalker = Summon(stalk.Player1, "TB_Coopv3_103");
        Play(stalk, stalk.Player1, "CS2_236", stalker);
        Check(stalker.Health == 8, "Dragonstalker buffs before Divine Spirit doubles Health");
        End(stalk);
        Play(stalk, stalk.Player2, "CS2_120");
        Check(stalker.AttackDamage == 5 && stalker.Health == 9, "Intrepid Dragonstalker: +1/+1 for each player's card ("
            + stalker.AttackDamage + "/" + stalker.Health + ")");
    }
}
