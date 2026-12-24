using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-boss-treasure-edges")]
    internal static void VerifyBossTreasureEdges()
    {
        foreach (bool withMinions in new[] { false, true })
        {
            var game = HeroFight("GILA_400h", startingBoard: new[] { "CS2_142" }, p1Hand: new[] { "GILA_BOSS_23t", "CS2_023" },
                p1Deck: Enumerable.Repeat("CS2_008", 12).ToArray());
            var owner = game.Player1;
            var minions = withMinions ? new[] { (Minion)PlayToHand(owner, "CS2_182"), (Minion)PlayToHand(owner, "EX1_556") } : Array.Empty<Minion>();
            if (withMinions) minions[0].AttackDamage = 7;
            var spells = owner.HandZone.Where(c => c is Spell && c.Card.Id != "GILA_BOSS_23t").Select(c => c.Id).ToArray();
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_BOSS_23t"));
            Check(owner.HandZone.Select(c => c.Id).SequenceEqual(spells) && owner.Opponent.Hero.Damage == (withMinions ? 9 : 0) &&
                minions.All(m => m.Zone == owner.GraveyardZone), "Chuck uses discarded minions' effective Attack and does not scale with Spell Damage");
        }
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_23t: discards only minions, uses their current Attack, and handles a spell-only hand");

        var infestation = HeroFight("GILA_400h", startingBoard: new[] { "GILA_601", "CS2_182", "CS2_182" },
            p2Board: new[] { "CS2_182" }, p1Hand: new[] { "GILA_BOSS_37t", "EX1_332", "EX1_302", "EX1_302" },
            loadout: new[] { "GILA_415" });
        var hunter = infestation.Player1;
        var marked = hunter.BoardZone.Skip(1).ToArray();
        PlayCard(infestation, hunter, hunter.HandZone.Single(c => c.Card.Id == "GILA_BOSS_37t"));
        Check(marked.All(m => m.AppliedEnchantments.Single().Card.Id == "GILA_BOSS_37e2") &&
            hunter.BoardZone[0].AppliedEnchantments?.Count is null or 0 && hunter.Opponent.BoardZone[0].AppliedEnchantments?.Count is null or 0,
            "Infestation marks only friendly interactable minions, excluding the Cannon");
        PlayCard(infestation, hunter, hunter.HandZone.Single(c => c.Card.Id == "EX1_332"), marked[0]);
        foreach (var target in marked)
        {
            target.Damage = target.BaseHealth - 1;
            PlayCard(infestation, hunter, hunter.HandZone.First(c => c.Card.Id == "EX1_302"), target);
        }
        var murlocs = hunter.BoardZone.Where(m => m.Card.Id != "GILA_601").ToArray();
        Check(murlocs.Length == 1 && murlocs.All(m => m.Card.IsRace(Race.MURLOC) && m.Card.Collectible && m.Card.Implemented),
            "one unsilenced Infestation Deathrattle creates a Murloc, and Lunar Signet applies only when playing minions");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_37t GILA_BOSS_37e2: exact granted Deathrattle, Silence, friendly filter, and distinct timing with Lunar Signet");

        var tools = HeroFight("GILA_500h3", p1Hand: new[] { "GILA_510" });
        var tess = tools.Player1;
        PlayCard(tools, tess, tess.HandZone.Single(c => c.Card.Id == "GILA_510"));
        var choice = tess.Choice.Choices.Single(id => tools.IdEntityDic[id].Card.Id == "GILA_500t2");
        Check(tools.Process(ChooseTask.Pick(tess, choice)), "Tools of the Trade accepts the Handgonne choice");
        var weapon = tess.Hero.Weapon;
        Check(weapon.Card.Id == "GILA_500t2" && weapon.AttackDamage == 4 && weapon.Durability == 2 &&
            tools.Process(HeroAttackTask.Any(tess, tess.Opponent.Hero)) && weapon.Durability == 1 && tess.Opponent.Hero.Damage == 4,
            "Handgonne equips directly and a hero attack spends one durability and deals four damage");
        Console.WriteLine("PASS M7 mechanic GILA_500t2: exact Tools of the Trade choice, equip, damage and durability");

        var healing = HeroFight("GILA_400h", p1Hand: new[] { "GILA_BOSS_99t3" });
        var player = healing.Player1;
        var deck = player.DeckZone.Select(c => c.Id).ToHashSet();
        PlayCard(healing, player, player.HandZone.Single(c => c.Card.Id == "GILA_BOSS_99t3"));
        Check(player.Hero.Armor == 10 && player.DeckZone.Count == deck.Count - 3 && player.HandZone.Count(c => deck.Contains(c.Id)) == 3,
            "the final Witchwood's Touch form draws three actual deck actors and gains ten Armor");
        Console.WriteLine("PASS M7 mechanic GILA_BOSS_99t3: three exact deck draws and ten Armor");
    }

    [GroupProof("monster-hunt-treasure-spells")]
    internal static void VerifyTreasureSpells()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { TreasureDiscoveryAndCoins, RoyalGiftAndGhosts, RicochetShot,
            ChaosTheoryCasts, ClassSpellsAndEcho, PuzzleBoxTransforms })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void TreasureDiscoveryAndCoins()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "GILA_802", "GILA_803" },
            p2Board: new[] { "GILA_601", "CS2_182" });
        var toki = game.Player1;
        var cartographer = toki.HandZone.Single(c => c.Card.Id == "GILA_802");
        PlayCard(game, toki, cartographer);
        var offers = toki.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
        Check(offers.Length == 3 && offers.Select(c => c.Card.Id).Distinct().Count() == 3 &&
            offers.All(c => c.Card.Set == cartographer.Card.Set && c.Card.Type is CardType.MINION or CardType.SPELL or CardType.WEAPON) &&
            offers.All(c => c.Card.Id is not "GILA_604" and not "GILA_610" and not "GILA_612"),
            "Cartographer discovers three distinct treasures from its own pool");
        ChooseFirst(game);
        Check(toki.Choice == null && toki.HandZone.Any(c => c.Card.Id == offers[0].Card.Id),
            "the chosen treasure enters hand");
        while (toki.HandZone.Count < 10) PlayToHand(toki, "CS2_106");
        var vigilante = toki.HandZone.Single(c => c.Card.Id == "GILA_803");
        var victim = toki.Opponent.BoardZone.Single(m => m.Card.Id == "CS2_182");
        GiveMana(toki);
        Check(!PlayOptions(vigilante).Any(t => t.Target?.Card.Id == "GILA_601"), "Vigilante cannot target a Cannon");
        PlayCard(game, toki, vigilante, victim);
        Check(victim.Zone == toki.Opponent.GraveyardZone && toki.HandZone.Count == 10 &&
            toki.HandZone.Count(c => c.Card.Id == "GAME_005") == 1, "Vigilante replaces itself with the one Coin that fits");
        var empty = HeroFight("GILA_400h", p1Hand: new[] { "GILA_803" }, p2Board: new[] { "GILA_601" });
        PlayCard(empty, empty.Player1, empty.Player1.HandZone.Single(c => c.Card.Id == "GILA_803"));
        Check(empty.Player1.HandZone.IsFull && empty.Player1.HandZone.Any(c => c.Card.Id == "GAME_005"),
            "Vigilante can generate Coins without an eligible target");
        Console.WriteLine("PASS M7 mechanic GILA_802 GILA_803: distinct treasure choice, legal destruction and Coin hand capacity");
    }

    private static void RoyalGiftAndGhosts()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "GILA_601", "CS2_182", "CS2_171" },
            p1Hand: new[] { "GILA_824", "GILA_819" });
        var owner = game.Player1;
        var recipient = owner.BoardZone.Single(m => m.Card.Id == "CS2_182");
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_824"), recipient);
        Check(recipient.AttackDamage == 8 && recipient.Health == 9 &&
            recipient.AppliedEnchantments.Single().Card.Id == "GILA_824e" &&
            owner.BoardZone.Single(m => m.Card.Id == "CS2_171").AttackDamage == 1,
            "Royal Gift buffs only its target using its controller's two eligible minions");
        int deck = owner.DeckZone.Count;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_819"));
        var ghosts = owner.BoardZone.Where(m => m.Card.Id == "GILA_819t").ToArray();
        Check(ghosts.Length == 3 && ghosts.All(m => m.AttackDamage == 3 && m.Health == 3 && m.HasLifeSteal) &&
            owner.DeckZone.Count == deck && recipient.AttackDamage == 8, "Cursed Curio creates the final Ghosts without another upgrade");
        Console.WriteLine("PASS M7 mechanic GILA_824 GILA_824e GILA_819 GILA_819t: fixed board-size buff and final Curio form");
    }

    private static void RicochetShot()
    {
        var game = HeroFight("GILA_500h3", startingBoard: new[] { "GILA_601", "CS2_142" },
            p1Hand: new[] { "GILA_820" }, p2Board: new[] { "GILA_601", "CS2_200" }, playerHealth: 60);
        var owner = game.Player1;
        var enemy = owner.Opponent;
        var ordinary = owner.BoardZone.Interactable.Concat(enemy.BoardZone.Interactable).ToArray();
        foreach (var minion in ordinary) minion[GameTag.HEALTH] = 100;
        PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "GILA_820"));
        Check(owner.Hero.Damage + enemy.Hero.Damage + ordinary.Sum(m => m.Damage) == 48 &&
            owner.BoardZone.Concat(enemy.BoardZone).Where(m => m.Untouchable).All(m => m.Damage == 0),
            "Ricochet fires twelve 3-damage shots with Spell Damage +1 and never hits a Cannon");
        var lethal = HeroFight("GILA_500h3", startingBoard: new[] { "GILA_601" },
            p1Hand: new[] { "GILA_820" }, p2Board: new[] { "GILA_601" });
        var tess = lethal.Player1;
        tess.Hero.Damage = tess.Hero.BaseHealth - 1;
        tess.Opponent.Hero.Damage = tess.Opponent.Hero.BaseHealth - 1;
        PlayCard(lethal, tess, tess.HandZone.Single(c => c.Card.Id == "GILA_820"));
        Check(tess.Hero.IsDead != tess.Opponent.Hero.IsDead && lethal.State == State.COMPLETE,
            "Ricochet stops after the first lethal shot");
        Console.WriteLine("PASS M7 mechanic GILA_820: all twelve hits, Spell Damage, Cannon exclusion and lethal stop");
    }

    private static void ChaosTheoryCasts()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "GILA_901", "EX1_606" },
            p1Deck: Enumerable.Repeat("GAME_005", 16).ToArray());
        var toki = game.Player1;
        foreach (var card in toki.HandZone.Where(c => c.Card.Id == "GAME_005").ToArray()) toki.HandZone.Remove(card);
        var opposingSpell = PlayToHand(toki.Opponent, "EX1_606");
        var friendlySpell = toki.HandZone.Single(c => c.Card.Id == "EX1_606");
        var drawn = toki.DeckZone.TopCard;
        var opposingMinions = toki.Opponent.HandZone.OfType<Minion>().ToArray();
        PlayCard(game, toki, toki.HandZone.Single(c => c.Card.Id == "GILA_901"));
        var cast = game.HistoryFacts.Query.Casts().Where(f => f.Outcome == HistoryCastOutcome.Started).ToArray();
        Check(toki.Hero.Armor == 5 && toki.Opponent.Hero.Armor == 5 &&
            cast.Where(f => f.CasterKind == HistoryCastKind.Effect).Select(f => (f.EntityId, f.ControllerId))
                .SequenceEqual(new[] { (friendlySpell.Id, toki.Id), (opposingSpell.Id, toki.Opponent.Id) }) &&
            drawn.Zone == toki.HandZone && opposingMinions.All(c => c.Zone == toki.Opponent.HandZone),
            "Chaos Theory casts the starting spells on each side under their owner and leaves later draws and minions in hand");
        Console.WriteLine("PASS M7 mechanic GILA_901: both controllers cast their original hand spells, later draws stay in hand");
    }

    private static void ClassSpellsAndEcho()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "GILA_903" });
        var toki = game.Player1;
        var spell = toki.HandZone.Single(c => c.Card.Id == "GILA_903");
        foreach (var other in toki.HandZone.Where(c => c.Id != spell.Id).ToArray()) toki.HandZone.Remove(other);
        PlayCard(game, toki, spell);
        var classes = new[] { CardClass.DRUID, CardClass.HUNTER, CardClass.MAGE, CardClass.PALADIN, CardClass.PRIEST,
            CardClass.ROGUE, CardClass.SHAMAN, CardClass.WARLOCK, CardClass.WARRIOR };
        Check(toki.HandZone.All(c => c is Spell) && toki.HandZone.Select(c => c.Card.Class).ToHashSet().SetEquals(classes) &&
            toki.HandZone.Count == 9, "Enhance-a-matic supplies one spell for each of the nine Witchwood classes");
        var echo = HeroFight("GILA_900h", p1Hand: new[] { "GILA_904" }, p2Board: new[] { "GILA_601", "CS2_182", "CS2_200" });
        toki = echo.Player1;
        for (int i = 0; i < 2; i++)
        {
            PlayCard(echo, toki, toki.HandZone.Single(c => c.Card.Id == "GILA_904"));
            Check(toki.Opponent.BoardZone.Count == 2 - i && toki.Opponent.BoardZone.Any(m => m.Untouchable),
                "each Stroke kills one random eligible minion and skips the Cannon");
        }
        Check(echo.Process(EndTurnTask.Any(toki)) && toki.HandZone.All(c => c.Card.Id != "GILA_904"),
            "unused Stroke of Midnight Echo expires");
        Console.WriteLine("PASS M7 mechanic GILA_903 GILA_904: Witchwood classes, random destruction, Cannon exclusion and Echo");
    }

    private static void PuzzleBoxTransforms()
    {
        var game = HeroFight("GILA_900h", startingBoard: new[] { "GILA_601", "CS2_182", "EX1_620" },
            p1Hand: new[] { "GILA_910" }, p2Board: new[] { "CS2_120" });
        var toki = game.Player1;
        var old = toki.BoardZone.Concat(toki.Opponent.BoardZone).ToArray();
        var definitions = old.Select(minion => minion.Card).ToArray();
        old[1].Cost = 9;
        PlayCard(game, toki, toki.HandZone.Single(c => c.Card.Id == "GILA_910"));
        var forms = old.Select(minion => game.IdEntityDic[minion.Id]).ToArray();
        Check(forms[0].Card.Id == definitions[0].Id && forms[2].Card.Id == definitions[2].Id &&
            forms[1].Card.Cost == definitions[1].Cost + 3 && forms[3].Card.Cost == definitions[3].Cost + 3 &&
            forms.Select(c => c.Controller.Id).SequenceEqual(old.Select(c => c.Controller.Id)),
            "Puzzle Box uses each base cost on both sides, skips the Cannon and keeps minions with no valid result");
        Console.WriteLine("PASS M7 mechanic GILA_910: public actors transform on both sides by printed cost, missing-form and Cannon controls");
    }
}
