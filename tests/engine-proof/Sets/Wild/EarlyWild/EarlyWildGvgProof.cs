using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

internal static class EarlyWildGvgProof
{
    private static void Check(bool condition, string message) => Core2026Proof.Check(condition, message);

    public static void Run()
    {
        Definitions();
        GoblinBlastmage();
        FlameLeviathan();
        Shrinkmeister();
        Darkbomb();
        MalGanis();
        KingOfBeasts();
        IronJuggernaut();
        ForgetfulAttacks();
        SteamwheedleSniper("DS1h_292", 2);
        SteamwheedleSniper("AT_132_HUNTER", 3);
        WeeSpellstopper();
    }

    private static void Definitions()
    {
        foreach (var (id, cost, attack, health) in new[]
        {
            ("GVG_004", 4, 5, 4), ("GVG_007", 7, 7, 7), ("GVG_011", 2, 3, 2),
            ("GVG_021", 9, 9, 7), ("GVG_046", 5, 2, 6), ("GVG_056", 6, 6, 5),
            ("GVG_065", 3, 4, 4), ("GVG_066", 4, 5, 4), ("GVG_087", 2, 2, 3),
            ("GVG_088", 5, 6, 6), ("GVG_122", 4, 2, 5)
        })
        {
            var card = Cards.FromId(id);
            Check(card.Implemented && card.Type == CardType.MINION && card.Cost == cost
                && card.ATK == attack && card.Health == health, $"{id}: implemented with pinned minion stats");
        }

        var bomb = Cards.FromId("GVG_015");
        Check(bomb.Implemented && bomb.Type == CardType.SPELL && bomb.Cost == 2, "Darkbomb is a 2-cost spell");
        var warmaul = Cards.FromId("GVG_054");
        Check(warmaul.Implemented && warmaul.Type == CardType.WEAPON && warmaul.Cost == 3
            && warmaul.ATK == 4 && warmaul[GameTag.DURABILITY] == 2, "Ogre Warmaul is a 3-cost 4/2 weapon");
    }

    private static Game Fresh(CardClass hero = CardClass.MAGE)
    {
        var game = new Game(new GameConfig
        {
            StartPlayer = 1, RandomSeed = 42, SkipMulligan = true, Shuffle = false,
            Player1HeroClass = hero, Player2HeroClass = CardClass.MAGE,
            Player1Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            Player2Deck = Enumerable.Repeat(Cards.FromId("CS2_182"), 15).ToList(),
            FormatType = FormatType.FT_WILD, History = true
        });
        game.StartGame();
        return game;
    }

    private static void GoblinBlastmage()
    {
        var g = Fresh();
        var p = g.Player1;
        var sleeper = Summon(p, "GVG_044");
        sleeper[GameTag.DORMANT] = 1;
        var enemyMech = Summon(p.Opponent, "GVG_044");
        Play(g, p, "GVG_004");
        Check(enemyMech.Damage == 0 && p.Opponent.Hero.Damage == 0, "Blastmage needs an interactable friendly Mech");

        var friendlyMech = Summon(p, "GVG_044");
        Play(g, p, "GVG_004");
        Check(enemyMech.Damage + p.Opponent.Hero.Damage == 4 && friendlyMech.Damage == 0
            && p.Hero.Damage == 0, "Blastmage splits four damage among enemy characters only");
    }

    private static void FlameLeviathan()
    {
        var g = Fresh();
        var p = g.Player1;
        var friendlyMech = Summon(p, "GVG_044");
        var enemyMech = Summon(p.Opponent, "GVG_044");
        var other = Summon(p.Opponent, "CS2_182");
        var sleeper = Summon(p, "CS2_182");
        sleeper[GameTag.DORMANT] = 1;
        Summon(p, "CS2_142"); // Spell Damage does not modify the draw effect.
        var leviathan = Entity.FromCard(p, Cards.FromId("GVG_007"), zone: p.DeckZone);
        Check(Generic.Draw(p, leviathan) == leviathan && leviathan.Zone == p.HandZone,
            "Flame Leviathan stays in hand after its draw effect");
        Check(p.Hero.Damage == 2 && p.Opponent.Hero.Damage == 2 && friendlyMech.Damage == 2
            && enemyMech.Damage == 2 && other.Damage == 2 && sleeper.Damage == 0,
            "Flame Leviathan deals two to both heroes and all interactable minions, including Mechs");
        PlayEntity(g, p, leviathan);
        Check(p.Hero.Damage == 2 && other.Damage == 2 && leviathan[GameTag.RUSH] == 0,
            "Flame Leviathan deals damage on draw and has no Rush");
    }

    private static void Shrinkmeister()
    {
        var g = Fresh();
        var p = g.Player1;
        var enemy = Summon(p.Opponent, "CS2_182");
        var shrink = Add(p, "GVG_011");
        Check(!shrink.IsValidPlayTarget(p.Opponent.Hero) && shrink.IsValidPlayTarget(enemy),
            "Shrinkmeister targets a minion");
        PlayEntity(g, p, shrink, enemy);
        Check(enemy.AttackDamage == 2 && enemy.Health == 5, "Shrinkmeister reduces only Attack by two");
        End(g);
        Check(enemy.AttackDamage == 4, "Shrinkmeister expires at the end of the turn");
    }

    private static void Darkbomb()
    {
        var g = Fresh();
        var p = g.Player1;
        Play(g, p, "GVG_015", p.Opponent.Hero);
        Check(p.Opponent.Hero.Damage == 3, "Darkbomb can hit a hero for three");
        var enemy = Summon(p.Opponent, "CS2_182");
        Summon(p, "CS2_142");
        Play(g, p, "GVG_015", enemy);
        Check(enemy.Damage == 4 && p.Opponent.Hero.Damage == 3, "Spell Damage scales Darkbomb on the selected minion");
    }

    private static void MalGanis()
    {
        var g = Fresh();
        var p = g.Player1;
        var demon = Summon(p, "EX1_306");
        var other = Summon(p, "CS2_182");
        var enemyDemon = Summon(p.Opponent, "EX1_306");
        var malganis = (Minion)Play(g, p, "GVG_021");
        var newDemon = Summon(p, "EX1_306");
        g.AuraUpdate();
        Check(demon.AttackDamage == 6 && demon.Health == 5 && newDemon.AttackDamage == 6 && newDemon.Health == 5,
            "Mal'Ganis buffs existing and entering friendly Demons by +2/+2");
        Check(other.AttackDamage == 4 && other.Health == 5 && enemyDemon.AttackDamage == 4
            && enemyDemon.Health == 3 && malganis.AttackDamage == 9 && malganis.Health == 7,
            "Mal'Ganis excludes himself, non-Demons and opposing Demons");
        Check(p.Hero.IsImmune && !p.Opponent.Hero.IsImmune && p.Hero.TakeDamage(enemyDemon, 3) == 0,
            "Mal'Ganis prevents damage to his controller's hero");
        Kill(g, malganis);
        Check(demon.AttackDamage == 4 && demon.Health == 3 && !p.Hero.IsImmune
            && p.Hero.TakeDamage(enemyDemon, 3) == 3, "Mal'Ganis loses both auras on death");
    }

    private static void KingOfBeasts()
    {
        var g = Fresh();
        var p = g.Player1;
        var beast = Summon(p, "CS2_125");
        Summon(p, "CS2_171");
        Summon(p, "CS2_182");
        Summon(p.Opponent, "CS2_125");
        var dormant = Summon(p, "CS2_125");
        dormant[GameTag.DORMANT] = 1;
        var king = (Minion)Play(g, p, "GVG_046");
        Check(king.HasTaunt && king.AttackDamage == 4 && king.Health == 6,
            "King of Beasts counts only the two other interactable friendly Beasts");
        Kill(g, beast);
        Check(king.AttackDamage == 4, "King of Beasts keeps its Battlecry buff after a Beast dies");
    }

    private static void IronJuggernaut()
    {
        var g = Fresh();
        var p = g.Player1;
        var enemy = p.Opponent;
        IPlayable[] Mines() => enemy.DeckZone.Where(card => card.Card.Id == "GVG_056t").ToArray();
        var juggernaut = (Minion)Play(g, p, "GVG_056");
        Check(juggernaut.HasBattleCry && juggernaut.HasDeathrattle && Mines().Length == 1,
            "Iron Juggernaut's Battlecry shuffles a Mine into the enemy deck");
        Kill(g, juggernaut);
        var mines = Mines();
        Check(mines.Length == 2 && p.DeckZone.All(card => card.Card.Id != "GVG_056t"),
            "Iron Juggernaut's Deathrattle shuffles a second Mine into the enemy deck");

        // Isolate the draw so its replacement cannot hit the second Mine by chance.
        enemy.SetasideZone.Add(enemy.DeckZone.Remove(mines[1]));
        Summon(enemy, "CS2_142");
        int draws = enemy.NumCardsDrawnThisTurn, hand = enemy.HandZone.Count;
        Check(mines[0].Card[GameTag.CASTSWHENDRAWN] == 1 && Generic.Draw(enemy, mines[0]) == mines[0],
            "Burrowing Mine has Casts When Drawn");
        Check(enemy.Hero.Damage == 10 && p.Hero.Damage == 0 && mines[0].Zone == enemy.GraveyardZone,
            "Burrowing Mine casts onto its drawer for exactly ten damage");
        Check(enemy.NumCardsDrawnThisTurn == draws + 2 && enemy.HandZone.Count == hand + 1,
            "The player draws exactly one replacement for the Mine");
        Check(g.HistoryFacts.Query.Casts().Any(cast => cast.EntityId == mines[0].Id && cast.CasterKind == HistoryCastKind.Drawn),
            "Burrowing Mine is recorded as a drawn spell cast");
    }

    private static void ForgetfulAttacks()
    {
        foreach (var (id, damage) in new[] { ("GVG_054", 4), ("GVG_065", 4), ("GVG_066", 5), ("GVG_088", 6) })
        {
            foreach (var (seed, hit) in new[] { (1, "taunt"), (3, "hero"), (10, "stealth") })
            {
                var g = Fresh();
                var p = g.Player1;
                var enemy = p.Opponent;
                var intended = Summon(enemy, "CS2_125");
                intended[GameTag.ATK] = 0;
                intended[GameTag.HEALTH] = 20;
                var alternate = Summon(enemy, "CS2_182");
                alternate[GameTag.ATK] = 0;
                alternate[GameTag.HEALTH] = 20;
                alternate.HasStealth = true;
                var dormant = Summon(enemy, "CS2_182");
                dormant[GameTag.DORMANT] = 1;
                var card = Play(g, p, id);
                var attacker = card as ICharacter ?? p.Hero;
                if (card is Minion minion)
                {
                    Check(minion[GameTag.FORGETFUL] == 1, $"{id} has the Forgetful tag");
                    if (id == "GVG_088") Check(minion.HasStealth, "Ogre Ninja starts in Stealth");
                    minion.IsExhausted = false;
                }

                Check(attacker.ValidAttackTargets.SequenceEqual(new ICharacter[] { intended }),
                    $"{id}: Taunt still restricts the declared target");
                g.SetRandomSeed(seed);
                var task = card is Minion
                    ? (PlayerTask)MinionAttackTask.Any(p, card, intended)
                    : HeroAttackTask.Any(p, intended);
                Check(g.Process(task), $"{id}: attack accepted");
                Check(intended.Damage == (hit == "taunt" ? damage : 0)
                    && enemy.Hero.Damage == (hit == "hero" ? damage : 0)
                    && alternate.Damage == (hit == "stealth" ? damage : 0) && dormant.Damage == 0,
                    $"{id}: seed {seed} hits the expected target despite Taunt or Stealth");

                if (card is Weapon weapon)
                    Check(weapon.Durability == 1, "Ogre Warmaul uses one durability per swing");
                if (id == "GVG_088")
                    Check(!attacker.HasStealth, "Ogre Ninja loses Stealth when it attacks");
                if (id == "GVG_066")
                {
                    Check(p.OverloadOwed == 1 && attacker[GameTag.WINDFURY] == 1 && !attacker.IsExhausted,
                        "Dunemaul Shaman has Overload (1) and a second Windfury swing");
                    Kill(g, intended);
                    Kill(g, alternate);
                    enemy.Hero.Damage = 0;
                    g.SetRandomSeed(10);
                    Check(g.Process(MinionAttackTask.Any(p, card, enemy.Hero)) && enemy.Hero.Damage == damage
                        && attacker.IsExhausted, "Windfury's second swing stays on the sole enemy even on a redirect seed");
                }
            }
        }
    }

    private static void SteamwheedleSniper(string powerId, int damage)
    {
        var g = Fresh(CardClass.HUNTER);
        var p = g.Player1;
        if (p.Hero.HeroPower.Card.Id != powerId)
            new ReplaceHeroPower(Cards.FromId(powerId)).Process(g, p, p.Hero, null);
        var power = p.Hero.HeroPower;
        var friendly = Summon(p, "CS2_182");
        var enemy = Summon(p.Opponent, "CS2_182");
        var hidden = Summon(p.Opponent, "EX1_010");
        Check(power.IsValidPlayTarget(null) && !power.IsValidPlayTarget(enemy), $"{powerId}: starts untargeted");
        var sniper = (Minion)Play(g, p, "GVG_087");
        var second = (Minion)Play(g, p, "GVG_087");
        Kill(g, sniper);
        var targets = p.Options().Where(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER).Select(t => t.Target).ToArray();
        Check(targets.Contains(friendly) && targets.Contains(enemy) && targets.Contains(p.Opponent.Hero)
            && !targets.Contains(hidden) && !targets.Contains(p.Hero) && !targets.Contains(null),
            $"{powerId}: the remaining Sniper enables friendly and enemy minion targets and the enemy hero");
        Check(g.Process(HeroPowerTask.Any(p, enemy)) && enemy.Damage == damage && p.Opponent.Hero.Damage == 0,
            $"{powerId}: damages the selected minion");
        Kill(g, second);
        End(g);
        End(g);
        p.BaseMana = 10;
        Check(!g.Process(HeroPowerTask.Any(p, enemy)) && g.Process(HeroPowerTask.Any(p))
            && enemy.Damage == damage && p.Opponent.Hero.Damage == damage,
            $"{powerId}: the last Sniper's death restores the untargeted power");
    }

    private static void WeeSpellstopper()
    {
        var g = Fresh();
        var p = g.Player1;
        var far = Summon(p, "CS2_182");
        var left = Summon(p, "CS2_182");
        var stopper = (Minion)Add(p, "GVG_122");
        p.BaseMana = 10;
        Check(g.Process(PlayCardTask.Any(p, stopper, zonePosition: p.BoardZone.Count)), "Wee Spellstopper played right of its left neighbor");
        var right = Summon(p, "CS2_182");
        var spell = Add(p, "GVG_015");
        var power = p.Hero.HeroPower;
        bool Protected(Minion m) => BonusEffects.Active(m, BonusEffects.Elusive)
            && !spell.IsValidPlayTarget(m) && !power.IsValidPlayTarget(m);
        bool Targetable(Minion m) => !BonusEffects.Active(m, BonusEffects.Elusive)
            && spell.IsValidPlayTarget(m) && power.IsValidPlayTarget(m);
        Check(Protected(left) && Protected(right) && Targetable(stopper) && Targetable(far),
            "Wee Spellstopper grants Elusive targeting rules to its immediate neighbors");
        var shrink = Add(p, "GVG_011");
        Check(g.Process(PlayCardTask.Any(p, shrink, right, zonePosition: p.BoardZone.Count)) && right.AttackDamage == 2,
            "Wee Spellstopper still allows targeted Battlecries");
        Kill(g, left);
        Check(Protected(far) && Protected(right), "Wee Spellstopper updates as adjacency changes");
        Kill(g, stopper);
        Check(Targetable(far) && Targetable(right), "Wee Spellstopper loses its aura on death");
    }
}
