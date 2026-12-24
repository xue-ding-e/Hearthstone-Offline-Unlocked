using System.Collections.Generic;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static Core2026Proof;

internal static class KrakenKaraGangsProof
{
    public static void Run()
    {
        Case("KAR_036", 1, 2, 1, ArcaneAnomaly);
        Case("KAR_204", 4, 3, 4, OnyxBishop);
        Case("KAR_711", 12, 8, 8, ArcaneGiant);
        Case("CFM_020", 5, 5, 5, Raza);
        Case("CFM_066", 1, 2, 1, KabalLackey);
        Case("CFM_605", 5, 5, 6, DrakonidOperative);
        Case("CFM_606", 2, 2, 3, ManaGeode);
        Case("CFM_621", 4, 3, 3, Kazakus);
        PotionSpellDamage();
        Case("CFM_643", 2, 2, 2, Hobart);
        Case("CFM_672", 6, 4, 3, MadamGoya);
        Case("CFM_707", 4, 0, 0, JadeLightning);
        Case("CFM_752", 2, 0, 0, StolenGoods);
        Case("CFM_816", 5, 4, 5, VirmenSensei);
        Case("CFM_940", 1, 0, 0, IKnowAGuy);
        KazakusPrivacy();
        IngredientEdges();
        GenerationPools();
        Console.WriteLine("PASS Karazhan and Mean Streets of Gadgetzan Wild card proofs");
    }

    private static void KazakusPrivacy()
    {
        var g = NewGame();
        var p = g.Player1;
        while (p.DeckZone.Count > 0) p.DeckZone.Remove(0);
        Play(g, p, "CFM_621");
        CheckOfferPrivacy(g, p, Offers(g, p).Select(o => o.Id), "Kazakus cost offers are marked private for their owner in the power history");
        var tiers = Offers(g, p);
        Pick(g, p, tiers.Single(o => o.Card.Cost == 5));
        CheckOfferPrivacy(g, p, Offers(g, p).Select(o => o.Id), "Kazakus ingredient offers are marked private for their owner in the power history");
    }

    private static void CheckOfferPrivacy(Game g, Controller owner, IEnumerable<int> offerIds, string message)
    {
        var ids = offerIds.ToHashSet();
        var reveals = g.PowerHistory.Full.OfType<PowerHistoryFullEntity>()
            .Where(f => ids.Contains(f.Entity.Id)).ToArray();
        Check(ids.Count > 0 && reveals.Length == ids.Count &&
              reveals.All(f => f.Entity.Tags.TryGetValue(Generic.PrivateDecisionOfferTag, out int tagOwner) && tagOwner == owner.PlayerId),
            message);
    }

    private static void IngredientEdges()
    {
        foreach (string icecap in new[] { "CFM_621t19", "CFM_621t27" })
        {
            var g = NewGame();
            var p = g.Player1;
            var wounded = new[] { Summon(p.Opponent, "CS2_120"), Summon(p.Opponent, "CS2_120") }; // 2/3s die to 4 dmg
            var healthy = Summon(p.Opponent, "CS2_200"); // 6/7 survives 4 dmg
            // Simulate combined Felbloom + Icecap resolution before death processing clears lethal minions.
            var felbloom = Cards.FromId("CFM_621t18").Power.PowerTask;
            var freeze = Cards.FromId(icecap).Power.PowerTask;
            var potion = Add(p, "CFM_621t10");
            felbloom.Process(g, p, potion, null, new TaskStack());
            Check(wounded.All(m => m.IsDead) && !healthy.IsDead,
                "Felbloom leaves the small minions mortally wounded before death processing");
            freeze.Process(g, p, potion, null, new TaskStack());
            Check(wounded.All(m => !m.IsFrozen) && healthy.IsFrozen,
                icecap + " freezes only living minions after Felbloom");
        }
    }

    private static void GenerationPools()
    {
        var g = NewGame();
        var p = g.Player1;
        var beasts = Cards.RandomPool(g, PoolDestination.Hand, null, p).All
            .Where(c => c.Type == CardType.MINION && c.IsRace(Race.BEAST)).Select(c => c.Id).ToHashSet();
        var summonBeasts = Cards.RandomPool(g, PoolDestination.Summon, null, p).All
            .Where(c => c.Type == CardType.MINION && c.IsRace(Race.BEAST)).Select(c => c.Id).ToHashSet();
        Check(beasts.Contains("TSC_950") && !summonBeasts.Contains("TSC_950"),
            "the hand Beast pool includes Colossal Beast TSC_950 while summon pool excludes it");
        var demons = Cards.RandomPool(g, PoolDestination.Hand, null, p).All
            .Where(c => c.Type == CardType.MINION && c.IsRace(Race.DEMON)).Select(c => c.Id).ToHashSet();
        var summonDemons = Cards.RandomPool(g, PoolDestination.Summon, null, p).All
            .Where(c => c.Type == CardType.MINION && c.IsRace(Race.DEMON)).Select(c => c.Id).ToHashSet();
        Check(demons.Contains("TSC_219") && !summonDemons.Contains("TSC_219"),
            "the hand Demon pool includes Colossal Demon TSC_219 while summon pool excludes it");

        var hunter = NewGame(CardClass.HUNTER);
        var h = hunter.Player1;
        int hand = h.HandZone.Count;
        var spinner = Summon(h, "FP1_011");
        Kill(hunter, spinner);
        Check(h.HandZone.Count == hand + 1 && h.HandZone.Last() is Minion && h.HandZone.Last().Card.IsRace(Race.BEAST),
            "Webspinner adds a Beast minion card to the hand");

        // The card-adders roll through the hand pool by design (RandomCardTask); only true
        // summons must use the summon pool. Pin the behaviour via the task graph.
        Check(TaskGraphTypes(Cards.FromId("FP1_011").Power.DeathrattleTask).Contains(nameof(RandomCardTask)),
            "Webspinner's Deathrattle rolls a RandomCardTask (hand pool Beast card)");
        foreach (var potion in new[] { "CFM_621t23", "CFM_621t31" })
            Check(TaskGraphTypes(Cards.FromId(potion).Power.PowerTask).Contains(nameof(RandomCardTask)),
                potion + " rolls a RandomCardTask (hand pool Demon cards)");
    }

    private static HashSet<string> TaskGraphTypes(SabberStoneCore.Tasks.ISimpleTask root)
    {
        var types = new HashSet<string>();
        var visited = new HashSet<SabberStoneCore.Tasks.ISimpleTask>();
        void Walk(SabberStoneCore.Tasks.ISimpleTask task)
        {
            if (task == null || !visited.Add(task)) return;
            types.Add(task.GetType().Name);
            foreach (var field in task.GetType().GetFields(System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance))
            {
                if (typeof(SabberStoneCore.Tasks.ISimpleTask).IsAssignableFrom(field.FieldType))
                    Walk((SabberStoneCore.Tasks.ISimpleTask)field.GetValue(task));
                else if (field.FieldType == typeof(SabberStoneCore.Tasks.ISimpleTask[]) &&
                    field.GetValue(task) is SabberStoneCore.Tasks.ISimpleTask[] list)
                    foreach (var child in list) Walk(child);
            }
        }
        Walk(root);
        return types;
    }

    private static void Check(bool result, string message) => Core2026Proof.Check(result, message);

    private static void Case(string id, int cost, int attack, int health, Action<string> proof)
    {
        var card = Cards.FromId(id);
        Check(card.Implemented && card.Cost == cost && card.ATK == attack && card.Health == health, id + " printed stats and implementation");
        proof(id);
        PoolProofEvidence.Passed(id, nameof(KrakenKaraGangsProof) + "." + nameof(Run));
    }

    private static Game NewGame(CardClass hero = CardClass.MAGE, int seed = 31) => DragonsProof.NewGame(hero, seed);

    private static void ClearDeck(Controller owner)
    {
        foreach (var card in owner.DeckZone.ToArray()) owner.DeckZone.Remove(card);
    }

    private static IPlayable PutInDeck(Controller owner, string id) =>
        Entity.FromCard(owner, Cards.FromId(id), zone: owner.DeckZone);

    private static IPlayable[] Offers(Game game, Controller owner)
    {
        Check(owner.Choice != null, "choice prompt exists");
        return owner.Choice.Choices.Select(id => game.IdEntityDic[id]).ToArray();
    }

    private static void Pick(Game game, Controller owner, IPlayable offer) =>
        Check(game.Process(ChooseTask.Pick(owner, offer.Id)), "choice accepted: " + offer.Card.Id);

    private static void ArcaneAnomaly(string id)
    {
        var g = NewGame();
        var p = g.Player1;
        var anomaly = (Minion)Play(g, p, id);
        Play(g, p, "CS2_171");
        Check(anomaly.AttackDamage == 2 && anomaly.Health == 1, "Arcane Anomaly ignores a friendly minion play");
        Play(g, p, "CS2_008", p.Opponent.Hero);
        Check(anomaly.AttackDamage == 2 && anomaly.Health == 2, "own spell adds one Health only");
        End(g);
        Play(g, p.Opponent, "CS2_008", p.Hero);
        Check(anomaly.Health == 2, "Arcane Anomaly ignores an opponent's spell");
        End(g);
        Play(g, p, "CS2_008", p.Opponent.Hero);
        Check(anomaly.Health == 3, "Arcane Anomaly keeps growing");
        anomaly.Silence();
        Play(g, p, "CS2_008", p.Opponent.Hero);
        Check(anomaly.Health == 1, "silence removes Arcane Anomaly's buffs and trigger");
    }

    private static void OnyxBishop(string id)
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.Player1;
        Kill(g, Summon(p.Opponent, "CS2_200"));
        Play(g, p, id);
        Check(p.BoardZone.Count == 1, "Onyx Bishop ignores opposing deaths");
        var dead = Summon(p, "CS2_182");
        Play(g, p, "CS2_004", dead);
        Kill(g, dead);
        var bishop = (Minion)Play(g, p, id);
        var risen = p.BoardZone.Single(m => m.Card.Id == dead.Card.Id);
        Check(risen.Id != dead.Id && risen.Health == risen.Card.Health && risen.Damage == 0 &&
            bishop.AttackDamage == 3 && bishop.Health == 4, "Onyx Bishop summons a fresh, unbuffed copy");
    }

    private static void ArcaneGiant(string id)
    {
        var g = NewGame();
        var p = g.Player1;
        var giant = Add(p, id);
        Check(giant.Cost == 12, "Arcane Giant starts at 12");
        Play(g, p, "CS2_171");
        End(g);
        Play(g, p.Opponent, "CS2_008", p.Hero);
        End(g);
        Check(giant.Cost == 12, "other plays and opposing spells give no discount");
        for (int count = 1; count <= 13; count++)
        {
            Play(g, p, "CS2_008", p.Opponent.Hero);
            Check(giant.Cost == Math.Max(0, 12 - count), "Arcane Giant discounts once per spell and floors at zero");
        }
        Check(Add(p, id).Cost == 0, "Arcane Giant counts spells cast before it enters the hand");
        PlayEntity(g, p, giant);
        Check(p.UsedMana == 0, "Arcane Giant can be played for zero");
    }

    private static void Raza(string id)
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.Player1;
        Play(g, p, id);
        Check(p.Hero.HeroPower.Cost == 2, "duplicate deck blocks Raza");
        ClearDeck(p);
        PutInDeck(p, "CS2_171");
        PutInDeck(p, "CS2_182");
        Add(p, "CS2_171");
        Add(p, "CS2_171");
        Play(g, p, id);
        Check(p.Hero.HeroPower.Cost == 1 && p.Opponent.Hero.HeroPower.Cost == 2,
            "Raza sets only its owner's Hero Power cost to one, with duplicates in hand allowed");
        PutInDeck(p, "CS2_182");
        End(g);
        End(g);
        new ReplaceHeroPower(Cards.FromId("CS2_034")).Process(g, p, p.Hero, null);
        g.AuraUpdate();
        p.UsedMana = 0;
        var option = p.Options().Single(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER && t.Target?.Id == p.Opponent.Hero.Id);
        Check(p.Hero.HeroPower.Cost == 1 && g.Process(option) && p.UsedMana == 1,
            "Raza persists through a turn, newly added duplicates, and a replacement Hero Power");
    }

    private static void KabalLackey(string id)
    {
        var g = NewGame();
        var p = g.Player1;
        var first = Add(p, "EX1_287");
        var second = Add(p, "EX1_289");
        Play(g, p, id);
        Check(first.Cost == 0 && second.Cost == 0, "Kabal Lackey sets Secret costs to zero");
        Play(g, p, "CS2_008", p.Opponent.Hero);
        Check(first.Cost == 0, "a non-Secret spell does not consume Kabal Lackey");
        PlayEntity(g, p, first);
        Check(second.Cost == second.Card.Cost && p.SecretZone.Any(s => s.Id == first.Id),
            "playing one Secret consumes the discount");
        Play(g, p, id);
        Check(second.Cost == 0, "Kabal Lackey can grant another discount");
        End(g);
        End(g);
        Check(second.Cost == second.Card.Cost, "unused discount expires that turn");
    }

    private static void DrakonidOperative(string id)
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.Player1;
        var enemy = p.Opponent;
        ClearDeck(enemy);
        var inDeck = new[] { PutInDeck(enemy, "CS2_029"), PutInDeck(enemy, "CS2_182"), PutInDeck(enemy, "CS2_171") };
        Add(enemy, "CS2_200");
        var operative = Add(p, id);
        Check(!PoweredUp.IsMet(operative), "Drakonid Operative does not count itself as a held Dragon");
        PlayEntity(g, p, operative);
        Check(p.Choice == null, "Drakonid Operative does not Discover without another Dragon");
        operative = Add(p, id);
        var dragon = Add(p, "EX1_284");
        Check(PoweredUp.IsMet(operative), "another held Dragon turns on Drakonid Operative's glow");
        PlayEntity(g, p, operative);
        var offers = Offers(g, p);
        Check(offers.Length == 3 && offers.Select(o => o.Card.Id).ToHashSet().SetEquals(inDeck.Select(c => c.Card.Id)),
            "Drakonid Operative offers cards from the opponent's current deck");
        Pick(g, p, offers[0]);
        Check(offers[0].Zone == p.HandZone && inDeck.All(c => c.Zone == enemy.DeckZone) && dragon.Zone == p.HandZone,
            "Drakonid Operative copies its selection and leaves the original in the opponent's deck");
        ClearDeck(enemy);
        Play(g, p, id);
        Check(p.Choice == null, "Drakonid Operative leaves no choice when the opponent's deck is empty");
    }

    private static void ManaGeode(string id)
    {
        var g = NewGame(CardClass.PRIEST);
        var p = g.Player1;
        var geode = (Minion)Play(g, p, id);
        var other = Summon(p, "CS2_182");
        other.Damage = 2;
        Play(g, p, "CS2_007", other);
        Play(g, p, "CS2_007", geode);
        Check(p.BoardZone.Count == 2, "healing someone else or an undamaged Geode makes no Crystal");
        for (int i = 0; i < 2; i++)
        {
            geode.Damage = 1;
            Play(g, p, "CS2_007", geode);
        }
        var crystals = p.BoardZone.Where(m => m.Card.Id == "CFM_606t").ToArray();
        Check(crystals.Length == 2 && crystals.All(m => m.Card.Implemented && m.Cost == 2 && m.Health == 2 && m.AttackDamage == 2) &&
              p.BoardZone[geode.ZonePosition + 1].Card.Id == "CFM_606t", "Mana Geode summons a 2/2 Crystal to its right on each heal");
    }

    private static void PotionSpellDamage()
    {
        var g = NewGame();
        var p = g.Player1;
        ClearDeck(p);
        Play(g, p, "CFM_621");
        foreach (var id in new[] { "CFM_621t12", "CFM_621t18", "CFM_621t16" })
            Pick(g, p, Offers(g, p).Single(o => o.Card.Id == id));
        g = Game.LoadSnapshot(g.SaveSnapshot());
        p = g.Player1;
        var potion = (Spell)p.HandZone.Single();
        var show = PowerHistoryBuilder.ShowEntity(potion).Entity.Tags;
        Check(potion.IsAffectedBySpellpower && potion.Card.IsAffectedBySpellDamage &&
            show.TryGetValue(GameTag.AFFECTED_BY_SPELL_POWER, out var bonus) && bonus == 1,
            "Felbloom and Heart of Fire retain Spell Damage on the potion and its reveal");
        Summon(p, "EX1_563"); // Malygos
        var enemy = Summon(p.Opponent, "CS2_200");
        PlayEntity(g, p, potion, p.Opponent.Hero);
        Check(enemy.Damage == 9 && p.Opponent.Hero.Damage == 10,
            "each damage ingredient gains Spell Damage exactly once");
    }

    private static void Kazakus(string id)
    {
        var blocked = NewGame();
        Play(blocked, blocked.Player1, id);
        Check(blocked.Player1.Choice == null && blocked.Player1.HandZone.Count == 0, "duplicate deck blocks Kazakus");

        foreach (var (cost, template, ingredients) in new[]
        {
            (1, "CFM_621t", new[] { 2, 3, 4, 5, 6, 8, 9, 10, 37 }),
            (5, "CFM_621t14", new[] { 16, 17, 18, 19, 20, 21, 22, 23, 24, 38 }),
            (10, "CFM_621t15", new[] { 25, 26, 33, 27, 32, 30, 31, 28, 29, 39 })
        })
        {
            Check(Cards.FromId(template).Implemented, template + " implemented");
            ProvePotionChain(id, cost, template, ingredients);
            foreach (int ingredient in ingredients)
                ProveIngredient(cost, ingredient);
        }
    }

    private static void ProvePotionChain(string id, int cost, string template, int[] ingredients)
    {
        var g = NewGame();
        var p = g.Player1;
        ClearDeck(p);
        foreach (string filler in new[] { "CS2_171", "CS2_182", "CS2_120", "CS2_200" }) PutInDeck(p, filler);
        foreach (string dead in new[] { "CS2_171", "CS2_182", "CS2_120" }) Kill(g, Summon(p, dead));
        if (cost == 5) Summon(p.Opponent, "CS2_200");
        Play(g, p, id);
        var tiers = Offers(g, p);
        Check(tiers.Select(o => o.Card.Cost).SequenceEqual(new[] { 1, 5, 10 }) &&
              tiers.All(o => o.Card.Implemented), "Kazakus offers the three implemented cost options");
        Pick(g, p, tiers.Single(o => o.Card.Cost == cost));

        var allowed = ingredients.Select(i => "CFM_621t" + i).ToHashSet();
        var first = Offers(g, p);
        Check(first.Length == 3 && first.Select(o => o.Card.Id).Distinct().Count() == 3 &&
              first.All(o => allowed.Contains(o.Card.Id)), "Kazakus offers three distinct ingredients of the chosen tier");
        Pick(g, p, first[0]);
        g = Game.LoadSnapshot(g.SaveSnapshot());
        p = g.Player1;
        var second = Offers(g, p);
        Check(second.Length == 3 && second.Select(o => o.Card.Id).Distinct().Count() == 3 &&
              second.All(o => allowed.Contains(o.Card.Id) && o.Card.Id != first[0].Card.Id),
            "Kazakus excludes the first selection from the second prompt, including after reload");
        Pick(g, p, second[0]);
        var potion = p.HandZone.Single();
        var parts = new[] { potion.Card[GameTag.MODULAR_ENTITY_PART_1], potion.Card[GameTag.MODULAR_ENTITY_PART_2] };
        Check(p.Choice == null && potion.Card.Id == template && potion.Cost == cost && potion.Card.Implemented &&
              parts.ToHashSet().SetEquals(new[] { first[0].Card.AssetId, second[0].Card.AssetId }),
            "Kazakus delivers one correctly priced custom spell with both selected components");
        var show = PowerHistoryBuilder.ShowEntity(potion).Entity.Tags;
        Check(!((Spell)potion).IsAffectedBySpellpower && !show.ContainsKey(GameTag.AFFECTED_BY_SPELL_POWER),
            "non-damaging potions do not advertise Spell Damage");
        Check(show[GameTag.MODULAR_ENTITY_PART_1] == parts[0] && show[GameTag.MODULAR_ENTITY_PART_2] == parts[1] &&
              show[GameTag.OVERRIDECARDTEXTBUILDER] == 3, "the potion reveal carries both components and the text builder");
        g = Game.LoadSnapshot(g.SaveSnapshot());
        p = g.Player1;
        potion = p.HandZone.Single();
        PlayEntity(g, p, potion, potion.Card.MustHaveTargetToPlay ? p.Opponent.Hero : null);
        Check(potion.Zone == p.GraveyardZone, "the crafted potion can be cast after snapshot reload");
        int tier = cost == 1 ? 1 : cost == 5 ? 2 : 3;
        Check(p.BoardZone.Count == tier + 1, "Ichor of Undeath in the finished potion summons one minion per tier");
        if (cost == 5)
            Check(p.Opponent.BoardZone.Single().Card.Id == "CFM_621_m5", "Greater Potion also Polymorphs the opposing minion");
        else
            Check(p.HandZone.Count == tier, "Kingsblood in the finished potion also draws one card per tier");
    }

    private static void ProveIngredient(int cost, int ingredient)
    {
        var g = NewGame();
        var p = g.Player1;
        string id = "CFM_621t" + ingredient;
        var definition = Cards.FromId(id);
        Check(definition.Implemented && definition.Cost == cost, id + " ingredient identity and tier");
        int tier = cost == 1 ? 0 : cost == 5 ? 1 : 2;
        var ally = Summon(p, "CS2_200");
        var enemies = Enumerable.Range(0, 3).Select(_ => Summon(p.Opponent, "CS2_200")).ToArray();
        string[] deadIds = { "CS2_171", "CS2_182", "CS2_120" };
        foreach (string dead in deadIds) Kill(g, Summon(p, dead));
        int deckCount = p.DeckZone.Count;
        Play(g, p, id, definition.MustHaveTargetToPlay ? p.Opponent.Hero : null);
        switch (ingredient)
        {
            case 2: case 16: case 25:
                Check(p.Opponent.Hero.Damage == new[] { 3, 5, 8 }[tier], id + " targeted damage");
                break;
            case 3: case 17: case 26:
                Check(p.Hero.Armor == new[] { 4, 7, 10 }[tier], id + " Armor");
                break;
            case 4: case 18: case 33:
                Check(enemies.Append(ally).All(m => m.Damage == 2 * (tier + 1)) && p.Opponent.Hero.Damage == 0,
                    id + " damage to both boards");
                break;
            case 5: case 19: case 27:
                Check(enemies.Count(m => m.IsFrozen) == tier + 1 && !p.Opponent.Hero.IsFrozen && !ally.IsFrozen,
                    id + " freezes enemy minions only");
                break;
            case 6: case 24: case 32:
                Check(ally.Health == ally.Card.Health + 2 * (tier + 1) && enemies.All(m => m.Health == m.Card.Health),
                    id + " Health for friendly minions only");
                break;
            case 8: case 22: case 30:
                Check(deckCount - p.DeckZone.Count == tier + 1 && p.HandZone.Count == tier + 1, id + " draws cards");
                break;
            case 9: case 23: case 31:
                Check(p.HandZone.Count == tier + 1 && p.HandZone.All(m => m is Minion && m.Card.IsRace(Race.DEMON)),
                    id + " adds Demon minions");
                break;
            case 10: case 20: case 28:
                var demon = p.BoardZone.Single(m => m.Id != ally.Id);
                int size = new[] { 2, 5, 8 }[tier];
                Check(demon.Card.Implemented && demon.Card.IsRace(Race.DEMON) && demon.AttackDamage == size && demon.Health == size,
                    id + " summons its Demon token");
                break;
            case 21: case 29:
                var sheep = p.BoardZone.Concat(p.Opponent.BoardZone).Where(m => m.Card.Id == "CFM_621_m5").ToArray();
                Check(sheep.Length == (tier == 1 ? 1 : 4) &&
                    sheep.All(m => m.Card.Implemented && m.Health == 1 && m.AttackDamage == 1) &&
                    (tier != 1 || sheep[0].Controller == p.Opponent), id + " Polymorph scope and token");
                break;
            case 37: case 38: case 39:
                var raised = p.BoardZone.Where(m => m.Id != ally.Id).ToArray();
                Check(raised.Length == tier + 1 && raised.All(m => deadIds.Contains(m.Card.Id)), id + " summons friendly dead minions");
                break;
            default:
                throw new InvalidOperationException("Unhandled Kazakus ingredient " + id);
        }
    }

    private static void Hobart(string id)
    {
        var g = NewGame(CardClass.WARRIOR);
        var p = g.Player1;
        Play(g, p, "CS2_106");
        var equipped = p.Hero.Weapon;
        var hand = (Weapon)Add(p, "CS2_106");
        var deck = (Weapon)PutInDeck(p, "CS2_112");
        var opponent = (Weapon)PutInDeck(p.Opponent, "CS2_112");
        var minion = (Minion)Add(p, "CS2_182");
        Play(g, p, id);
        Check(hand.AttackDamage == hand.Card.ATK + 1 && deck.AttackDamage == deck.Card.ATK + 1 &&
              hand.Durability == hand.Card[GameTag.DURABILITY] && deck.Durability == deck.Card[GameTag.DURABILITY],
            "Hobart gives both stored weapons +1 Attack and the same durability");
        Check(equipped.AttackDamage == equipped.Card.ATK && opponent.AttackDamage == opponent.Card.ATK &&
              minion.AttackDamage == minion.Card.ATK, "Hobart skips equipped weapons, the opponent, and non-weapons");
        PlayEntity(g, p, hand);
        Check(p.Hero.Weapon.AttackDamage == hand.Card.ATK + 1, "Hobart's enchantment persists when equipped");
    }

    private static void MadamGoya(string id)
    {
        var g = NewGame();
        var p = g.Player1;
        var target = Summon(p, "CS2_182");
        var neighbor = Summon(p, "CS2_171");
        Summon(p.Opponent, "CS2_200");
        Play(g, p, "CS2_004", target);
        target.Damage = 1;
        ClearDeck(p);
        var spell = PutInDeck(p, "CS2_029");
        var incoming = PutInDeck(p, "EX1_019");
        var goya = Add(p, id);
        var options = p.Options().Where(t => t.Source?.Id == goya.Id).ToArray();
        Check(options.Length > 0 && options.All(t => t.Target?.Controller == p && t.Target.Id != goya.Id),
            "Madam Goya only targets other friendly minions");
        PlayEntity(g, p, goya, target);
        Check(p.BoardZone.Where(m => m.Id != goya.Id).Select(m => m.Id).SequenceEqual(new[] { incoming.Id, neighbor.Id }) &&
              p.DeckZone.Count == 2 && spell.Zone == p.DeckZone && target.Zone == p.DeckZone &&
              target.Damage == 0 && target.Health == target.Card.Health,
            "Madam Goya swaps actual entities in the chosen slot, resets the departing minion and skips spells");
        Check(neighbor.Health == neighbor.Card.Health && neighbor.AttackDamage == neighbor.Card.ATK,
            "the incoming Shattered Sun Cleric does not fire its Battlecry");

        foreach (bool spellsOnly in new[] { false, true })
        {
            g = NewGame();
            p = g.Player1;
            target = Summon(p, "CS2_182");
            ClearDeck(p);
            if (spellsOnly) PutInDeck(p, "CS2_029");
            Play(g, p, id);
            Check(target.Zone == p.BoardZone && p.BoardZone.Count == 2 && p.DeckZone.Count == (spellsOnly ? 1 : 0),
                "Madam Goya plays without a target and leaves zones intact when the deck has no minion");
        }

        g = NewGame();
        p = g.Player1;
        Summon(p.Opponent, "CS2_182");
        int before = p.DeckZone.Count;
        Play(g, p, id);
        Check(p.BoardZone.Count == 1 && p.DeckZone.Count == before, "Madam Goya does nothing without a friendly target");
    }

    private static void JadeLightning(string id)
    {
        var g = NewGame(CardClass.SHAMAN);
        var p = g.Player1;
        Summon(p, "CS2_142");
        Play(g, p, id, p.Opponent.Hero);
        var victim = Summon(p.Opponent, "CS2_182");
        Play(g, p, id, victim);
        Check(p.Opponent.Hero.Damage == 5 && victim.Zone == p.Opponent.GraveyardZone &&
              p.BoardZone.Any(m => m.Card.Id == "CFM_712_t01") && p.BoardZone.Any(m => m.Card.Id == "CFM_712_t02"),
            "Jade Lightning applies spell damage to its target and summons successive Jade Golems");
        for (int size = 1; size <= 30; size++)
        {
            var jade = Cards.FromId($"CFM_712_t{size:00}");
            Check(jade.Implemented && jade.ATK == size && jade.Health == size && jade.Cost == Math.Min(10, size),
                "Jade Golem token stats and implementation: " + jade.Id);
        }
        while (!p.BoardZone.IsFull) Summon(p, "CS2_171");
        Play(g, p, id, p.Opponent.Hero);
        Check(p.Opponent.Hero.Damage == 10 && p.BoardZone.All(m => m.Card.Id != "CFM_712_t03"),
            "Jade Lightning still deals damage when a full board prevents the summon");
    }

    private static void StolenGoods(string id)
    {
        var g = NewGame(CardClass.WARRIOR);
        var p = g.Player1;
        var plain = (Minion)Add(p, "CS2_182");
        var boardTaunt = Summon(p, "CS2_179");
        Play(g, p, id);
        Check(plain.AttackDamage == plain.Card.ATK && boardTaunt.AttackDamage == boardTaunt.Card.ATK,
            "Stolen Goods has no effect without a Taunt minion in hand");
        var taunts = new[] { (Minion)Add(p, "CS2_179"), (Minion)Add(p, "CS2_127") };
        Play(g, p, id);
        var buffed = taunts.Single(m => m.AttackDamage == m.Card.ATK + 3);
        var other = taunts.Single(m => m != buffed);
        Check(buffed.Health == buffed.Card.Health + 3 && other.Health == other.Card.Health && other.AttackDamage == other.Card.ATK &&
              plain.Health == plain.Card.Health && boardTaunt.Health == boardTaunt.Card.Health,
            "Stolen Goods gives exactly one held Taunt minion +3/+3");
    }

    private static void VirmenSensei(string id)
    {
        var g = NewGame(CardClass.DRUID);
        var p = g.Player1;
        var plain = Summon(p, "CS2_182");
        var enemy = Summon(p.Opponent, "CS2_171");
        Play(g, p, id);
        Check(plain.Health == plain.Card.Health && enemy.Health == enemy.Card.Health,
            "Virmen Sensei has no legal target without a friendly Beast");
        var beast = Summon(p, "CS2_171");
        var sensei = Add(p, id);
        var targets = p.Options().Where(t => t.Source?.Id == sensei.Id).Select(t => t.Target?.Id).Distinct();
        Check(targets.SequenceEqual(new int?[] { beast.Id }), "Virmen Sensei can only target the friendly Beast");
        PlayEntity(g, p, sensei, beast);
        Check(beast.AttackDamage == beast.Card.ATK + 2 && beast.Health == beast.Card.Health + 2,
            "Virmen Sensei gives the Beast +2/+2");
    }

    private static void IKnowAGuy(string id)
    {
        var g = NewGame(CardClass.WARRIOR);
        var p = g.Player1;
        Play(g, p, id);
        var offers = Offers(g, p);
        Check(offers.Length == 3 && offers.Select(o => o.Card.Id).Distinct().Count() == 3 &&
            offers.All(o => o is Minion && o.Card.Taunt && CardClassRules.IsAllowedInDeck(o.Card, CardClass.WARRIOR)),
            "I Know a Guy offers distinct Taunt minions within the Discover class pool");
        Pick(g, p, offers[1]);
        Check(p.Choice == null && p.HandZone.Single().Id == offers[1].Id, "I Know a Guy delivers the selected minion only");
    }
}
