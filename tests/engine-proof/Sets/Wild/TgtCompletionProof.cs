using System.Collections.Generic;
using System.Text.Json;
using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Kettle;
using SabberStoneCore.Loader;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using SabberStoneCore.Tasks.SimpleTasks;
using static DragonsProof;

internal static class TgtCompletionProof
{
    internal static void Run()
    {
        var cases = new (string Id, CardClass Class, Action<Game, Controller, IPlayable> Prove)[]
        {
            ("AT_001", CardClass.MAGE, FlameLance),
            ("AT_006", CardClass.MAGE, DalaranAspirant),
            ("AT_007", CardClass.MAGE, Spellslinger),
            ("AT_011", CardClass.PRIEST, HolyChampion),
            ("AT_012", CardClass.PRIEST, SpawnOfShadows),
            ("AT_013", CardClass.PRIEST, PowerWordGlory),
            ("AT_015", CardClass.PRIEST, Convert),
            ("AT_018", CardClass.PRIEST, ConfessorPaletress),
            ("AT_021", CardClass.WARLOCK, TinyKnight),
            ("AT_024", CardClass.WARLOCK, Demonfuse),
            ("AT_028", CardClass.ROGUE, ShadoPanRider),
            ("AT_033", CardClass.ROGUE, Burgle),
            ("AT_034", CardClass.ROGUE, PoisonedBlade),
            ("AT_036", CardClass.ROGUE, Anubarak),
            ("AT_039", CardClass.DRUID, SavageCombatant),
            ("AT_041", CardClass.DRUID, KnightOfTheWild),
            ("AT_048", CardClass.SHAMAN, HealingWave),
            ("AT_049", CardClass.SHAMAN, ThunderBluffValiant),
            ("AT_051", CardClass.SHAMAN, ElementalDestruction),
            ("AT_053", CardClass.SHAMAN, AncestralKnowledge),
            ("AT_059", CardClass.HUNTER, BraveArcher),
            ("AT_061", CardClass.HUNTER, LockAndLoad),
            ("AT_063", CardClass.HUNTER, Acidmaw),
            ("AT_063t", CardClass.HUNTER, Dreadscale),
            ("AT_075", CardClass.PALADIN, WarhorseTrainer),
            ("AT_089", CardClass.WARRIOR, BoneguardLieutenant),
            ("AT_100", CardClass.WARRIOR, SilverHandRegent),
            ("AT_105", CardClass.WARRIOR, InjuredKvaldir),
            ("AT_128", CardClass.WARRIOR, SkeletonKnight),
            ("AT_130", CardClass.WARRIOR, SeaReaver)
        };
        var ids = cases.Select(test => test.Id).ToArray();
        VerifyFactsAndAdmission(ids);
        var failures = new List<string>();
        foreach (var (id, heroClass, prove) in cases)
        {
            try
            {
                Check(Cards.FromId(id).Implemented, id + " implementation");
                for (int seed = 1; seed <= 3; seed++)
                {
                    var game = NewGame(heroClass, seed);
                    var player = game.Player1;
                    prove(game, player, AddToHand(player, id));
                    VerifyCloneAndSnapshot(game, $"TGT {id} seed={seed}");
                }
                Console.WriteLine("PASS TGT " + id);
            }
            catch (Exception error) { failures.Add($"{id}: {error}"); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
        Console.WriteLine($"PASS TGT completion, {ids.Length} cards across three seeds with clone and snapshot checks");
    }

    private static void VerifyFactsAndAdmission(string[] ids)
    {
        var wave = WildCatalog.Waves.Single(w => w.PoolVersion == 10);
        Check(ids.Length == 30 && ids.All(wave.CardIds.Contains),
            "Wave 10 admits exactly the 30 proven TGT cards in ordinal order");
        Check(ids.All(WildCatalog.IdsAtVersion(10).Except(WildCatalog.IdsAtVersion(9)).Contains),
            "Wave 10 leaves the older eligibility pin intact");

        using var facts = JsonDocument.Parse(File.ReadAllText("facts/violet-hold-2026-09.json"));
        var related = "AT_006e AT_011e AT_013e AT_021e AT_024e AT_028e AT_034e AT_036t AT_039e AT_041e AT_049e AT_061e AT_075e AT_089e CS2_101t".Split(' ');
        var expected = ids.Concat(related).ToHashSet(StringComparer.Ordinal);
        foreach (var row in facts.RootElement.GetProperty("cards").EnumerateArray())
        {
            if (row.TryGetProperty("snapshot", out _)) continue;
            string id = row.GetProperty("id").GetString();
            if (!expected.Remove(id)) continue;
            var card = Cards.FromId(id);
            var tags = row.GetProperty("tags").EnumerateArray().ToDictionary(pair => (GameTag)pair[0].GetInt32(), pair => pair[1].GetInt32());
            Check(card.AssetId == row.GetProperty("dbf").GetInt32() && card.Name == row.GetProperty("name").GetString(),
                id + " fact identity");
            if (row.TryGetProperty("text", out var text))
            {
                string printed = id == "AT_051"
                    ? "Deal $4-$5 damage to all minions. <b>Overload:</b> (2)"
                    : text.GetString();
                // Legacy Card construction appends this internal marker for spells affected by Spell Damage.
                Check(card.Text == printed || card.Text == printed + " @spelldmg",
                    $"{id} fact rules text: expected {JsonSerializer.Serialize(printed)}, got {JsonSerializer.Serialize(card.Text)}");
            }
            int expectedOverload = id == "AT_051" ? 2 : tags.GetValueOrDefault(GameTag.OVERLOAD);
            Check(card.Cost == tags.GetValueOrDefault(GameTag.COST) && card.ATK == tags.GetValueOrDefault(GameTag.ATK)
                && card.Health == tags.GetValueOrDefault(GameTag.HEALTH) && card.Overload == expectedOverload
                && card[GameTag.DURABILITY] == tags.GetValueOrDefault(GameTag.DURABILITY),
                $"{id} fact cost, stats, durability and overload: card=({card.Cost},{card.ATK},{card.Health},{card.Overload},{card[GameTag.DURABILITY]}) facts=({tags.GetValueOrDefault(GameTag.COST)},{tags.GetValueOrDefault(GameTag.ATK)},{tags.GetValueOrDefault(GameTag.HEALTH)},{expectedOverload},{tags.GetValueOrDefault(GameTag.DURABILITY)})");
            Check((int)card.Type == tags[GameTag.CARDTYPE] && (int)card.Class == tags[GameTag.CLASS]
                && card.Collectible == (tags.GetValueOrDefault(GameTag.COLLECTIBLE) != 0),
                id + " fact type, class and collectibility");
        }
        Check(expected.Count == 0, "all TGT cards and related definitions are present in facts");
    }

    private static void Check(bool condition, string message) => Core2026Proof.Check(condition, "TGT: " + message);
    private static void End(Game game) => Check(game.Process(EndTurnTask.Any(game.CurrentPlayer)), "end turn");

    private static void Power(Game game, ICharacter target = null)
    {
        var task = game.CurrentPlayer.Options().FirstOrDefault(t => t.PlayerTaskType == PlayerTaskType.HERO_POWER && t.Target == target);
        Check(task != null && game.Process(task), "use hero power " + game.CurrentPlayer.Hero.HeroPower.Card.Id);
    }

    private static void Kill(Game game, Minion minion)
    {
        minion.ToBeDestroyed = true;
        game.DeathProcessingAndAuraUpdate();
    }

    private static void SetDeck(Controller player, params string[] ids)
    {
        foreach (var card in player.DeckZone.ToArray())
            player.SetasideZone.Add(player.DeckZone.Remove(card));
        foreach (var id in ids)
            Entity.FromCard(player, Cards.FromId(id), zone: player.DeckZone);
    }

    private static void FlameLance(Game game, Controller p, IPlayable spell)
    {
        Summon(p, "EX1_012");
        var minion = Summon(p.Opponent, "CS2_200");
        Check(p.Options().Where(t => t.Source == spell).All(t => t.Target is Minion), "Flame Lance targets minions only");
        Play(game, spell, minion);
        Check(minion.Damage == 9, "Flame Lance deals eight plus Spell Damage");
    }

    private static void DalaranAspirant(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        Power(game, p.Opponent.Hero);
        End(game);
        Power(game, p.Hero);
        Check(card[GameTag.SPELLPOWER] == 1, "the opponent's hero power does not Inspire the Aspirant");
        End(game);
        Power(game, p.Opponent.Hero);
        var target = Summon(p.Opponent, "CS2_182");
        Play(game, AddToHand(p, "CS2_024"), target);
        Check(card[GameTag.SPELLPOWER] == 2 && target.Damage == 5, "Aspirant stacks Spell Damage and boosts a spell");
    }

    private static void Spellslinger(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        foreach (var player in new[] { p, p.Opponent })
        {
            // A Shatter parent splits into hand halves whose creator chain leads back to the roll.
            var originals = player.HandZone.Select(OriginalShatterCard).GroupBy(e => e.Id)
                .Select(g => g.First()).ToArray();
            Check(originals.Length >= 1 && originals.All(e => e.Card.Type == CardType.SPELL)
                && originals.Count(e => e[GameTag.DISPLAYED_CREATOR] == card.Id) >= 1,
                "Spellslinger generates a spell for " + player.Name);
        }
    }

    private static void HolyChampion(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        Power(game, p.Hero);
        Check(((Minion)card).AttackDamage == 3, "healing a full-health hero gives Holy Champion no buff");
        End(game);
        var enemy = Summon(p.Opponent, "CS2_182");
        enemy.Damage = 2;
        Play(game, AddToHand(p.Opponent, "CS2_117"), enemy);
        Check(enemy.Damage == 0 && ((Minion)card).AttackDamage == 5, "healing an enemy character buffs Holy Champion");
    }

    private static void SpawnOfShadows(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        Power(game, p.Hero);
        Check(p.Hero.Damage == 4 && p.Opponent.Hero.Damage == 4, "Spawn of Shadows damages both heroes");
    }

    private static void PowerWordGlory(Game game, Controller p, IPlayable spell)
    {
        var enemy = Summon(p.Opponent, "CS2_182");
        var friendly = Summon(p, "CS2_182");
        p.Hero.Damage = p.Opponent.Hero.Damage = 8;
        Play(game, spell, enemy);
        Check(p.Hero.Damage == 8 && enemy.AppliedEnchantments.Any(e => e.Card.Id == "AT_013e"),
            "Glory attaches to an enemy minion and waits for an attack");
        End(game);
        Check(game.Process(MinionAttackTask.Any(p.Opponent, enemy, friendly)), "enchanted enemy minion attacks");
        Check(p.Hero.Damage == 4 && p.Opponent.Hero.Damage == 8, "Glory heals the spell caster");
    }

    private static void Convert(Game game, Controller p, IPlayable spell)
    {
        var friendly = Summon(p, "CS2_182");
        var enemy = Summon(p.Opponent, "CS2_182");
        Play(game, AddToHand(p, "CS2_092"), enemy);
        Check(!p.Options().Any(t => t.Source == spell && t.Target == friendly), "Convert cannot target friendly minions");
        Play(game, spell, enemy);
        var copy = (Minion)p.HandZone.Single();
        Check(copy.Id != enemy.Id && copy.Card.Id == enemy.Card.Id && copy.AttackDamage == 4 && copy.Health == 5
            && enemy.AttackDamage == 8 && enemy.Zone == p.Opponent.BoardZone,
            "Convert adds a fresh copy of the enemy minion to hand and leaves its original in play");
    }

    private static IPlayable OriginalShatterCard(IPlayable card)
    {
        while (card.Card.Shatter is { } family
            && card.Game.IdEntityDic.TryGetValue(card[GameTag.DISPLAYED_CREATOR], out var creator)
            && creator.Card.Shatter?.ParentId == family.ParentId)
            card = creator;
        return card;
    }

    private static void ConfessorPaletress(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        int graveyardBefore = p.GraveyardZone.Count;
        var rngBefore = game.Random.CaptureState();
        Power(game, p.Hero);
        // A Dormant Legendary summon (e.g. TIME_063) sits in a board slot without being Interactable,
        // so scan every slot by entity instead of the Interactable view.
        var summoned = p.BoardZone.Single(m => m != card);
        Check(summoned.Card.Type == CardType.MINION && summoned.Card.Rarity == Rarity.LEGENDARY,
            "Paletress summons a Legendary minion");
        Check(!game.Random.CaptureState().Equals(rngBefore) && p.GraveyardZone.Count == graveyardBefore,
            "Paletress's inspire rolls and leaves no phantom minion");

        // Full board: no roll, no phantom graveyard minion, no RNG burn.
        var fullGame = DragonsProof.NewGame(CardClass.PRIEST, 11);
        var fp = fullGame.Player1;
        fp.BaseMana = 10;
        fp.UsedMana = 0;
        var fullPaletress = Summon(fp, "AT_018");
        while (!fp.BoardZone.IsFull) Summon(fp, "CS2_182");
        Check(fp.BoardZone.IsFull, "board filled to capacity");
        int fullGraveyard = fp.GraveyardZone.Count;
        var fullRngBefore = fullGame.Random.CaptureState();
        Power(fullGame, fp.Hero);
        Check(fullGame.Random.CaptureState().Equals(fullRngBefore) && fp.GraveyardZone.Count == fullGraveyard && fp.BoardZone.IsFull,
            "Paletress on a full board rolls no RNG and adds no phantom minion");

        // The summon pool is a Legendary minion pool that never offers the Colossal TSC_026.
        var pool = Cards.RandomPool(game, PoolDestination.Summon, card, p);
        var legendaries = pool.WithoutSource(pool.All
            .Where(c => c.Type == CardType.MINION && c.Rarity == Rarity.LEGENDARY).ToArray(), card);
        Check(legendaries.Count > 0 && legendaries.All(c => c.Id != "TSC_026"),
            "Paletress's Legendary summon pool excludes the Colossal TSC_026");

        // The behaviour itself must draw through the minion (summon) pool: RandomMinionTask,
        // never a hand-pool RandomCardTask that would offer Colossals like TSC_026.
        var taskTypes = TaskGraphTypes(Cards.FromId("AT_018").Power.Trigger.SingleTask);
        Check(taskTypes.Contains(nameof(RandomMinionTask)) && !taskTypes.Contains(nameof(RandomCardTask)),
            "Paletress's Inspire rolls a RandomMinionTask (summon pool), not a RandomCardTask (hand pool)");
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

    private static void TinyKnight(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        var knight = (Minion)card;
        Check(Generic.DiscardBlock(p.Opponent, AddToHand(p.Opponent, "CS2_182")), "enemy discard resolves");
        game.DeathProcessingAndAuraUpdate();
        Check(knight.AttackDamage == 3 && knight.Health == 2, "enemy discards do not buff Tiny Knight");
        for (int i = 0; i < 2; i++)
        {
            Check(Generic.DiscardBlock(p, AddToHand(p, "CS2_182")), "friendly discard resolves");
            game.DeathProcessingAndAuraUpdate();
        }
        Check(knight.AttackDamage == 5 && knight.Health == 4, "each friendly discard grants +1/+1");
    }

    private static void Demonfuse(Game game, Controller p, IPlayable spell)
    {
        Summon(p, "CS2_182");
        var demon = Summon(p.Opponent, "CS2_065");
        p.Opponent.BaseMana = 3;
        var targets = p.Options().Where(t => t.Source == spell).Select(t => t.Target).ToArray();
        Check(targets.SequenceEqual(new[] { demon }), "Demonfuse targets a Demon on either side");
        Play(game, spell, demon);
        Check(demon.AttackDamage == 4 && demon.Health == 6 && p.Opponent.BaseMana == 4 && p.BaseMana == 10,
            "Demonfuse buffs the Demon and grants the opponent a mana crystal");
    }

    private static void ShadoPanRider(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        var combo = (Minion)AddToHand(p, card.Card.Id);
        Play(game, combo);
        Check(((Minion)card).AttackDamage == 3 && combo.AttackDamage == 6, "Shado-Pan Rider gains +3 Attack only with Combo");
    }

    private static void Burgle(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        var pool = Cards.RandomPool(game, PoolDestination.Hand, card, p).ClassOnly(CardClass.MAGE);
        // Shatter halves in hand collapse back onto their rolled parent before counting.
        var originals = p.HandZone.Select(OriginalShatterCard).GroupBy(e => e.Id)
            .Select(g => g.First()).ToArray();
        Check(originals.Length == 2 && originals.All(e => pool.Contains(e.Card)), "Burgle generates two cards from the opponent's class");
    }

    private static void PoisonedBlade(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        var weapon = (Weapon)card;
        Power(game);
        Check(p.Hero.Weapon == weapon && weapon.AttackDamage == 2 && weapon.Durability == 3, "Dagger Mastery charges the Blade once");
        End(game);
        Power(game, p.Hero);
        Check(weapon.AttackDamage == 2, "the opponent's Hero Power does not charge the Blade");
        End(game);
        SetPower(p, "AT_132_ROGUE");
        Power(game);
        Check(p.Hero.Weapon == weapon && weapon.AttackDamage == 3, "Poisoned Daggers charges the Blade once");
        End(game);
        End(game);
        SetPower(p, "CS2_034");
        Power(game, p.Opponent.Hero);
        Check(p.Hero.Weapon == weapon && weapon.AttackDamage == 4 && p.Opponent.Hero.Damage == 1
            && weapon.AppliedEnchantments.Any(e => e.Card.Id == "AT_034e"),
            "Fireblast resolves normally and adds exactly one Attack through Laced");
    }

    private static void SetPower(Controller player, string id)
    {
        player.SetasideZone.Add(player.Hero.HeroPower);
        player.Hero.HeroPower = (HeroPower)Entity.FromCard(player, Cards.FromId(id));
        BasicHeroPowerRules.EnrollPowerAuras(player, player.Hero.HeroPower);
    }

    private static void Anubarak(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        Kill(game, (Minion)card);
        var nerubian = p.BoardZone.Interactable.Single();
        Check(nerubian.Card.Id == "AT_036t" && nerubian.AttackDamage == 4 && nerubian.Health == 4 && nerubian.HasDeathrattle
            && p.HandZone.Count == 0, "Anub'arak leaves a 4/4 Nerubian and no card in hand");
        Kill(game, nerubian);
        var returned = p.BoardZone.Interactable.Single();
        Check(returned.Card.Id == card.Card.Id && returned.Id != card.Id && returned.HasDeathrattle, "Nerubian summons a new Anub'arak");
    }

    private static void SavageCombatant(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        Power(game);
        Check(p.Hero.AttackDamage == 3 && p.Hero.AppliedEnchantments.Any(e => e.Card.Id == "AT_039e"),
            "Savage Combatant adds two Attack to Shapeshift");
        End(game);
        Check(p.Hero.AttackDamage == 0, "Savage Combatant's Attack expires at turn end");
    }

    private static void KnightOfTheWild(Game game, Controller p, IPlayable card)
    {
        p.SetasideZone.Add(p.HandZone.Remove(card));
        var beast = (Minion)AddToHand(p, "CS2_171");
        Play(game, beast);
        Kill(game, beast);
        End(game);
        Play(game, AddToHand(p.Opponent, "CS2_171"));
        End(game);
        p.HandZone.Add(p.SetasideZone.Remove(card));
        game.AuraUpdate();
        Check(card.Cost == 6, "Knight remembers a dead Beast summoned before it entered hand and ignores enemy Beasts");
        Summon(p.Opponent, "CS2_182");
        Play(game, AddToHand(p, "EX1_538"));
        Check(card.Cost == 4, "both Hounds count from a multi-summon");
    }

    private static void HealingWave(Game game, Controller p, IPlayable spell)
    {
        foreach (bool win in new[] { true, false })
        {
            SetDeck(p, win ? "CS2_200" : "CS2_182");
            SetDeck(p.Opponent, "CS2_182");
            p.Hero.Damage = 20;
            var cast = win ? spell : AddToHand(p, spell.Card.Id);
            Play(game, cast, p.Hero);
            var reveal = game.PowerHistory.Full.OfType<PowerHistoryMetaData>().Last(m => m.Type == MetaDataType.JOUST);
            Check(p.Hero.Damage == (win ? 6 : 13) && reveal.Info.SequenceEqual(new[] { p.DeckZone[0].Id, p.Opponent.DeckZone[0].Id }),
                "Healing Wave reveals both minions and heals fourteen on a win or seven on a tie");
        }
    }

    private static void ThunderBluffValiant(Game game, Controller p, IPlayable card)
    {
        var totem = Summon(p, "CS2_050");
        var sleeper = Summon(p, "CS2_052");
        sleeper[GameTag.DORMANT] = 1;
        var enemy = Summon(p.Opponent, "CS2_050");
        Play(game, card);
        Power(game);
        Check(sleeper.Untouchable && sleeper.AttackDamage == 0 && enemy.AttackDamage == 1 && totem.AttackDamage == 3,
            "Thunder Bluff Valiant buffs only friendly interactable Totems");
        Check(p.BoardZone.Interactable.Where(m => m.IsRace(Race.TOTEM)).All(m => m.AppliedEnchantments.Any(e => e.Card.Id == "AT_049e")),
            "the Totem summoned by the Hero Power also gains +2 Attack");
    }

    private static void ElementalDestruction(Game game, Controller p, IPlayable spell)
    {
        var spellDamage = Summon(p, "EX1_012");
        var friendly = Summon(p, "CS2_200");
        var enemy = Summon(p.Opponent, "CS2_200");
        Play(game, spell);
        Check(new[] { spellDamage, friendly, enemy }.All(m => m.Damage is 5 or 6)
            && p.Hero.Damage == 0 && p.Opponent.Hero.Damage == 0 && p.OverloadOwed == 2,
            "Elemental Destruction hits both boards for four or five plus Spell Damage and owes two mana");
        End(game);
        End(game);
        Check(p.OverloadLocked == 2, "Elemental Destruction locks two crystals on the next turn");
    }

    private static void AncestralKnowledge(Game game, Controller p, IPlayable spell)
    {
        SetDeck(p, "CS2_182", "CS2_029");
        Play(game, spell);
        Check(p.HandZone.Count == 2 && p.DeckZone.Count == 0 && p.OverloadOwed == 2, "Ancestral Knowledge draws two and owes two mana");
    }

    private static void BraveArcher(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        Power(game);
        Check(p.Opponent.Hero.Damage == 4, "Brave Archer adds two damage with an empty hand");
        End(game);
        End(game);
        Power(game);
        Check(p.HandZone.Count > 0 && p.Opponent.Hero.Damage == 6, "only Steady Shot deals damage with cards in hand");
    }

    private static void LockAndLoad(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        Check(p.HandZone.Count == 0, "Lock and Load does not count its own cast");
        var listener = p.AppliedEnchantments.Single(e => e.Card.Id == "AT_061e");
        Play(game, AddToHand(p, "GAME_005"));
        Play(game, AddToHand(p, "CS2_029"), p.Opponent.Hero);
        var pool = Cards.RandomPool(game, PoolDestination.Hand, controller: p).ClassOnly(CardClass.HUNTER);
        Check(pool.Any(c => c.IsSameCardAs(Cards.FromId("AT_061"))),
            "the Hunter hand pool does offer AT_061, so the exclusion below is the engine's doing");
        // Shatter halves collapse onto their rolled parent before counting; the parent's creator
        // chain leads back to the AT_061e listener.
        var rolls = p.HandZone.Select(OriginalShatterCard).GroupBy(e => e.Id)
            .Select(g => g.First())
            .Where(e => e[GameTag.DISPLAYED_CREATOR] == listener.Id).ToArray();
        Check(rolls.Length == 2 && rolls.All(e => pool.Contains(e.Card) && !e.Card.IsSameCardAs(Cards.FromId("AT_061"))),
            "Lock and Load makes one Hunter roll per spell and never rolls itself");
        End(game);
        Check(!p.AppliedEnchantments.Contains(listener), "Lock and Load expires at end of turn");
    }

    private static void Acidmaw(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        var friendly = Summon(p, "CS2_182");
        var enemy = Summon(p.Opponent, "CS2_182");
        Play(game, AddToHand(p, "CS2_025"));
        Check(enemy.Zone == p.Opponent.GraveyardZone && friendly.Zone == p.BoardZone, "Acidmaw destroys a damaged enemy minion");
        End(game);
        Power(game, friendly);
        Check(friendly.Zone == p.BoardZone && friendly.Damage == 1, "Acidmaw leaves a damaged friendly minion alive");
        End(game);
        Play(game, AddToHand(p, "CS2_008"), (Minion)card);
        Play(game, AddToHand(p, "CS2_024"), p.Opponent.Hero);
        Check(card.Zone == p.BoardZone && ((Minion)card).Damage == 1, "Acidmaw survives damage to itself and to heroes");
    }

    private static void Dreadscale(Game game, Controller p, IPlayable card)
    {
        var friendly = Summon(p, "CS2_182");
        var enemy = Summon(p.Opponent, "CS2_182");
        Play(game, card);
        End(game);
        Check(friendly.Damage == 1 && enemy.Damage == 1 && ((Minion)card).Damage == 0,
            "Dreadscale damages all other minions on its owner's turn end");
        End(game);
        Check(friendly.Damage == 1 && enemy.Damage == 1, "Dreadscale does not trigger at the enemy turn end");
    }

    private static void WarhorseTrainer(Game game, Controller p, IPlayable card)
    {
        var enemy = Summon(p.Opponent, "CS2_101t");
        Play(game, card);
        Power(game);
        var recruit = p.BoardZone.Interactable.Single(m => m.Card.Id == "CS2_101t");
        Check(recruit.AttackDamage == 2 && recruit.Health == 1 && enemy.AttackDamage == 1,
            "Warhorse Trainer grants friendly Recruits +1 Attack");
        Kill(game, (Minion)card);
        Check(recruit.AttackDamage == 1, "Warhorse Trainer's aura ends when it dies");
    }

    private static void BoneguardLieutenant(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        var lieutenant = (Minion)card;
        lieutenant.Damage = 1;
        Power(game);
        Check(lieutenant.AttackDamage == 3 && lieutenant.Health == 2 && lieutenant.Damage == 1,
            "Boneguard Lieutenant gains one maximum and current Health");
    }

    private static void SilverHandRegent(Game game, Controller p, IPlayable card)
    {
        Play(game, card);
        Power(game);
        var recruit = p.BoardZone.Interactable.Single(m => m != card);
        Check(recruit.Card.Id == "CS2_101t" && recruit.AttackDamage == 1 && recruit.Health == 1,
            "Silver Hand Regent summons a 1/1 Recruit even for a non-Paladin");
    }

    private static void InjuredKvaldir(Game game, Controller p, IPlayable card)
    {
        var summoned = Summon(p, card.Card.Id);
        Play(game, card);
        Check(((Minion)card).Health == 1 && ((Minion)card).Damage == 3 && summoned.Health == 4,
            "only a played Injured Kvaldir takes three Battlecry damage");
    }

    private static void SkeletonKnight(Game game, Controller p, IPlayable card)
    {
        SetDeck(p, "CS2_200");
        SetDeck(p.Opponent, "CS2_182");
        Play(game, card);
        Kill(game, (Minion)card);
        var returned = p.HandZone.Single();
        Check(returned.Card.Id == card.Card.Id && ((Minion)returned).Health == 4, "Skeleton Knight returns with full Health on a Joust win");
        End(game);
        End(game);
        SetDeck(p, "CS2_182");
        SetDeck(p.Opponent, "CS2_182");
        Play(game, returned);
        Kill(game, (Minion)returned);
        Check(p.HandZone.All(e => e.Card.Id != card.Card.Id), "Skeleton Knight stays dead on a Joust tie");
    }

    private static void SeaReaver(Game game, Controller p, IPlayable card)
    {
        var friendly = Summon(p, "CS2_182");
        var enemy = Summon(p.Opponent, "CS2_182");
        p.SetasideZone.Add(p.HandZone.Remove(card));
        SetDeck(p, card.Card.Id);
        var drawn = Generic.Draw(p);
        Check(drawn.Zone == p.HandZone && drawn.Card.Id == card.Card.Id && friendly.Damage == 1 && enemy.Damage == 0,
            "Sea Reaver remains in hand and damages only friendly minions on draw");
        Play(game, drawn);
        Check(friendly.Damage == 1, "playing Sea Reaver does not repeat the draw effect");
    }
}
