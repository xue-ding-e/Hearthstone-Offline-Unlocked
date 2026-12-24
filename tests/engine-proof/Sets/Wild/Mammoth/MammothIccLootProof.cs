using System.Text.Json;
using SabberStoneCore.Actions;
using SabberStoneCore.Config;
using SabberStoneCore.Kettle;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;
using static Core2026Proof;

internal static class MammothIccLootProof
{
    private static readonly string[] DeathKnightCards = Enumerable.Range(1, 8).Select(i => "ICC_314t" + i).ToArray();

    public static void Run()
    {
        using var facts = JsonDocument.Parse(File.ReadAllText("facts/violet-hold-2026-09.json"));
        var rows = facts.RootElement.GetProperty("cards").EnumerateArray().ToDictionary(row => row.GetProperty("id").GetString());
        void Definition(string id)
        {
            var card = Cards.FromId(id);
            var row = rows[id];
            var tags = row.GetProperty("tags").EnumerateArray().ToDictionary(tag => tag[0].GetInt32(), tag => tag[1].GetInt32());
            int Tag(GameTag tag) => tags.GetValueOrDefault((int)tag);
            Core2026Proof.Check(card != null && card.Implemented && card.AssetId == row.GetProperty("dbf").GetInt32(), id + " implemented identity");
            Core2026Proof.Check(card.Name == row.GetProperty("name").GetString(), id + " pinned name");
            if (id != "LOOT_392" && row.TryGetProperty("text", out var text))
                Core2026Proof.Check(card.Text == text.GetString() || card.Text == text.GetString() + " @spelldmg", id + " pinned text");
            Core2026Proof.Check(card.Cost == Tag(GameTag.COST) && card.ATK == Tag(GameTag.ATK) && card.Health == Tag(GameTag.HEALTH) &&
                card[GameTag.DURABILITY] == Tag(GameTag.DURABILITY), id + " pinned cost and stats");
        }

        void Case(string id, Action<Game, Controller, string> scenario)
        {
            Definition(id);
            for (int seed = 1; seed <= 3; seed++)
            {
                var game = WildSetsProof.CreateGame(seed, GenerationFormat.Wild);
                scenario(game, game.Player1, id);
                Core2026Proof.Check(HsSim.Canonical.State(game) == HsSim.Canonical.State(game.CloneExact(history: true)), id + " exact clone after scenario");
                Core2026Proof.Check(HsSim.Canonical.State(game) == HsSim.Canonical.State(Game.LoadSnapshotWithPools(game.SaveSnapshot(), game.OfflinePools)), id + " snapshot after scenario");
            }
            Console.WriteLine("PASS Mammoth ICC/LOOT " + id + "; seeds=3; clone/snapshot");
        }

        foreach (string token in DeathKnightCards.Concat(new[]
        {
            "ICC_028e", "ICC_314t1e", "ICC_314t7e", "ICC_904e", "LOOT_104e", "LOOT_134e",
            "LOOT_187e", "LOOT_504t", "LOOT_526d", "LOOT_526et", "LOOT_526t"
        }))
            Definition(token);

        Case("ICC_028", Valkyr);
        Case("ICC_090", Snowfury);
        Case("ICC_213", Servitude);
        Case("ICC_236", IceBreaker);
        Case("ICC_314", LichKing);
        Case("ICC_466", ChainGang);
        Case("ICC_854", Arfus);
        Case("ICC_904", Skeleton);
        Case("ICC_910", Pillager);

        Case("LOOT_017", DarkPact);
        Case("LOOT_078", Hydra);
        Case("LOOT_104", Scroll);
        Case("LOOT_134", Chest);
        Case("LOOT_187", Twilight);
        Case("LOOT_193", Courser);
        Case("LOOT_368", Voidlord);
        Case("LOOT_382", Monk);
        Case("LOOT_392", Twig);
        Case("LOOT_413", (g, p, id) =>
        {
            Kill(g, (Minion)Play(g, p, id));
            Core2026Proof.Check(p.Hero.Armor == 3 && p.Opponent.Hero.Armor == 0, "Plated Beetle grants its owner 3 Armor");
        });
        Case("LOOT_417", Cataclysm);
        Case("LOOT_504", Evolution);
        Case("LOOT_526", Darkness);

        TwilightKhadgar();
        UntimelyRhyssa();
    }

    private static bool OffersPlay(Controller p, IPlayable card, IEntity target = null) =>
        p.Options().Any(option => option.PlayerTaskType == PlayerTaskType.PLAY_CARD &&
            option.Source?.Id == card.Id && (target == null || option.Target?.Id == target.Id));

    private static void Swing(Game g, Controller p, ICharacter target)
    {
        p.Hero.IsExhausted = false;
        Core2026Proof.Check(g.Process(HeroAttackTask.Any(p, target)), "hero attack accepted");
    }

    private static void Valkyr(Game g, Controller p, string id)
    {
        var left = Summon(p, "CS2_182");
        var right = Summon(p, "CS2_182");
        var distant = Summon(p, "CS2_182");
        var enemy = Summon(p.Opponent, "CS2_182");
        var card = Add(p, id);
        var play = p.Options().OfType<PlayCardTask>().Single(task => task.Source?.Id == card.Id && task.ZonePosition == 1);
        Core2026Proof.Check(g.Process(play), "Val'kyr plays between two minions");
        Core2026Proof.Check(left.Health == 7 && right.Health == 7 && left.AttackDamage == 4 && right.AttackDamage == 4 &&
            distant.Health == 5 && enemy.Health == 5 && ((Minion)card).Health == 4, "only adjacent minions gain 2 Health");
    }

    private static void Snowfury(Game g, Controller p, string id)
    {
        var held = Add(p, id);
        Core2026Proof.Check(held.Cost == 11, "Snowfury starts at 11");
        Play(g, p, "EX1_241", p.Opponent.Hero);
        Core2026Proof.Check(p.OverloadThisGame == 2 && held.Cost == 9, "two Overload crystals reduce the held copy by two");
        End(g);
        Play(g, p.Opponent, "EX1_248");
        End(g);
        var drawn = Add(p, id);
        Core2026Proof.Check(held.Cost == 9 && drawn.Cost == 9, "opponent Overload is ignored and newly drawn copies get the accumulated discount");
        Play(g, p, "CS2_171");
        Play(g, p, "END_032");
        Core2026Proof.Check(p.OverloadThisGame == 4, "Winged Aberration's Combo overloads without a printed OVERLOAD tag");
        Core2026Proof.Check(held.Cost == 7 && drawn.Cost == 7, "conditional Overload discounts held and drawn Snowfury alike");
        for (int i = 0; i < 5; i++) Play(g, p, "EX1_241", p.Hero);
        Core2026Proof.Check(held.Cost == 0 && drawn.Cost == 0, "Snowfury's payable cost floors at zero");
    }

    private static void Servitude(Game g, Controller p, string id)
    {
        var card = Add(p, id);
        Kill(g, Summon(p.Opponent, "CS2_200"));
        Core2026Proof.Check(!OffersPlay(p, card), "enemy deaths do not enable Servitude");
        var dead = Summon(p, "CS2_182");
        Generic.AddEnchantmentBlock(g, Cards.FromId("AT_045e"), dead, dead);
        Kill(g, dead);
        Kill(g, Summon(p, "CS2_182"));
        Kill(g, Summon(p, "CS2_120"));
        PlayEntity(g, p, card);
        var offers = p.Choice.Choices.Select(entityId => g.IdEntityDic[entityId]).ToArray();
        Core2026Proof.Check(offers.Select(o => o.Card.Id).ToHashSet().SetEquals(new[] { "CS2_182", "CS2_120" }) && offers.Length == 2,
            "Servitude discovers distinct friendly casualties");
        CoreCostProof.Answer(g, offers.Single(o => o.Card.Id == dead.Card.Id).Id);
        Core2026Proof.Check(p.BoardZone.Single().Health == 5 && p.BoardZone.Single().Id != dead.Id, "Servitude summons a fresh, unbuffed minion");
    }

    private static void IceBreaker(Game g, Controller p, string id)
    {
        var victim = Summon(p.Opponent, "CS2_182");
        var shielded = Summon(p.Opponent, "CS2_182");
        var ordinary = Summon(p.Opponent, "CS2_182");
        victim.IsFrozen = shielded.IsFrozen = true;
        shielded.HasDivineShield = true;
        var weapon = (Weapon)Play(g, p, id);
        Swing(g, p, shielded);
        Core2026Proof.Check(!shielded.HasDivineShield && shielded.Health == 5 && shielded.Zone == p.Opponent.BoardZone, "absorbed hit does not destroy");
        Swing(g, p, ordinary);
        Core2026Proof.Check(ordinary.Health == 4, "unfrozen defender takes only combat damage");
        Swing(g, p, victim);
        Core2026Proof.Check(victim.Zone == p.Opponent.GraveyardZone && weapon.Zone == p.GraveyardZone, "final swing destroys the frozen defender");

        Play(g, p, id);
        p.Opponent.Hero.IsFrozen = true;
        Swing(g, p, p.Opponent.Hero);
        Core2026Proof.Check(p.Opponent.Hero.Health == 29, "a frozen hero takes weapon damage without being destroyed");
    }

    private static void LichKing(Game g, Controller p, string id)
    {
        var king = (Minion)Play(g, p, id);
        Core2026Proof.Check(king.HasTaunt && p.HandZone.IsEmpty && king.Card.Entourage.ToHashSet().SetEquals(DeathKnightCards), "Lich King has the complete Death Knight pool");
        End(g);
        Core2026Proof.Check(DeathKnightCards.Contains(p.HandZone.Single().Card.Id), "Lich King adds a Death Knight card at its owner's turn end");
        int count = p.HandZone.Count;
        End(g);
        Core2026Proof.Check(p.HandZone.Count == count + 1, "opponent turn end only adds the normal draw");

        Frostmourne(g.Random.Next(1, 100));
        DeathKnightSpells(g.Random.Next(1, 100));
    }

    private static void Frostmourne(int seed)
    {
        var g = WildSetsProof.CreateGame(seed, GenerationFormat.Wild);
        var p = g.Player1;
        var weapon = (Weapon)Play(g, p, "ICC_314t1");
        var first = Summon(p.Opponent, "CS2_182");
        var second = Summon(p.Opponent, "CS2_120");
        Swing(g, p, first);
        Kill(g, Summon(p.Opponent, "CS2_172"));
        Swing(g, p, second);
        Swing(g, p, p.Opponent.Hero);
        Core2026Proof.Check(weapon.Zone == p.GraveyardZone && p.BoardZone.Select(m => m.Card.Id).SequenceEqual(new[] { first.Card.Id, second.Card.Id }),
            "Frostmourne releases combat victims in order, ignoring unrelated deaths");
    }

    private static void DeathKnightSpells(int seed)
    {
        var g = WildSetsProof.CreateGame(seed, GenerationFormat.Wild);
        var p = g.Player1;
        var enemy = p.Opponent;
        for (int i = 0; i < 6; i++) Summon(p, "CS2_171");
        var armyRows = new[] { "CS2_029", "CS2_120", "CS2_029", "CS2_182", "CS2_029" }
            .Select(id => Entity.FromCard(p, Cards.FromId(id), zone: p.DeckZone)).ToArray();
        int deck = p.DeckZone.Count;
        Play(g, p, "ICC_314t2");
        Core2026Proof.Check(p.DeckZone.Count == deck - 5 && armyRows[3].Zone == p.BoardZone &&
            armyRows.Where((_, i) => i != 3).All(c => c.Zone == p.GraveyardZone), "Army removes five and summons the first minion that fits");
        Summon(enemy, "LOOT_526");
        var dormant = enemy.BoardZone.Single();
        var enemyMinion = Summon(enemy, "CS2_182");
        deck = p.DeckZone.Count;
        Play(g, p, "ICC_314t3");
        Core2026Proof.Check(p.DeckZone.Count == deck - 8 && p.BoardZone.IsEmpty && enemyMinion.Zone == enemy.GraveyardZone &&
            dormant == enemy.BoardZone.Single(), "Doom Pact removes one card per destroyed minion and leaves the dormant slot");

        Play(g, p, "ICC_314t4");
        var stolen = p.HandZone.Single();
        Core2026Proof.Check(stolen.Card.Id == "CS2_182" && stolen.Controller == p && stolen.Zone == p.HandZone, "Death Grip transfers an enemy deck minion");
        PlayEntity(g, p, stolen);
        var body = p.BoardZone.Single();
        body.Damage = 3;
        Play(g, p, "ICC_314t5", body);
        Play(g, p, "ICC_314t5", enemy.Hero);
        Core2026Proof.Check(body.Health == 5 && enemy.Hero.Damage == 5, "Death Coil heals allies and damages enemies");

        var damaged = Summon(enemy, "CS2_182");
        damaged.Damage = 3;
        Play(g, p, "ICC_314t6", damaged);
        Core2026Proof.Check(damaged.Zone == enemy.GraveyardZone && p.Hero.Damage == 2, "Obliterate uses current Health");

        var other = Summon(enemy, "CS2_182");
        Play(g, p, "ICC_314t7");
        Core2026Proof.Check(body.AttackDamage == 6 && body.Health == 7 && body.CantBeTargetedBySpells &&
            body.CantBeTargetedByHeroPowers && other.Health == 5, "Anti-Magic Shell buffs and protects friendly minions only");
        Play(g, p, "ICC_314t8");
        Core2026Proof.Check(enemy.Hero.Damage == 8 && other.Health == 2 && body.Health == 7 && dormant.Health == 20,
            "Death and Decay damages only interactable enemies");
    }

    private static void ChainGang(Game g, Controller p, string id)
    {
        var card = Add(p, id);
        Generic.AddEnchantmentBlock(g, Cards.FromId("AT_045e"), card, card);
        PlayEntity(g, p, card);
        var other = p.BoardZone[1];
        Core2026Proof.Check(p.BoardZone.Count == 2 && other.Id != card.Id && other.Card.Id == id && other.AttackDamage == 2 &&
            other.Health == 3 && other.HasTaunt && ((Minion)card).Health == 4, "Saronite summons a fresh base copy beside the buffed original");
    }

    private static void Arfus(Game g, Controller p, string id)
    {
        var dog = (Minion)Play(g, p, id);
        Core2026Proof.Check(p.HandZone.IsEmpty && dog.Card.Entourage.ToHashSet().SetEquals(DeathKnightCards), "Arfus has the complete pool and no Battlecry");
        Kill(g, dog);
        Core2026Proof.Check(DeathKnightCards.Contains(p.HandZone.Single().Card.Id), "Arfus adds one Death Knight card on death");
    }

    private static void Skeleton(Game g, Controller p, string id)
    {
        Kill(g, Summon(p, "CS2_171"));
        End(g);
        End(g);
        Kill(g, Summon(p, "CS2_171"));
        Kill(g, Summon(p.Opponent, "CS2_171"));
        var skeleton = (Minion)Play(g, p, id);
        Core2026Proof.Check(skeleton.AttackDamage == 3 && skeleton.Health == 3, "Wicked Skeleton counts this turn's deaths on both sides");
    }

    private static void Pillager(Game g, Controller p, string id)
    {
        Play(g, p, id);
        Core2026Proof.Check(p.Opponent.Hero.Damage == 0, "Pillager has no damage without Combo");
        Play(g, p, "CS2_171");
        Play(g, p, id, p.Opponent.Hero);
        Core2026Proof.Check(p.Opponent.Hero.Damage == 2, "Pillager counts only the other cards played this turn");
    }

    private static void DarkPact(Game g, Controller p, string id)
    {
        p.Hero.Damage = 10;
        var friendly = Summon(p, "CS2_182");
        var enemy = Summon(p.Opponent, "CS2_182");
        var spell = Add(p, id);
        Core2026Proof.Check(!OffersPlay(p, spell, enemy), "Dark Pact cannot target an enemy minion");
        PlayEntity(g, p, spell, friendly);
        Core2026Proof.Check(friendly.Zone == p.GraveyardZone && p.Hero.Damage == 6 && enemy.Health == 5, "Dark Pact destroys the target and heals for 4");
    }

    private static void Hydra(Game g, Controller p, string id)
    {
        var hydra = Summon(p, id);
        var left = Summon(p.Opponent, "CS2_182");
        var middle = Summon(p.Opponent, "CS2_182");
        var right = Summon(p.Opponent, "CS2_182");
        var distant = Summon(p.Opponent, "CS2_182");
        Attack(g, hydra, middle);
        Core2026Proof.Check(hydra.Zone == p.GraveyardZone && left.Health == 3 && middle.Health == 3 && right.Health == 3 && distant.Health == 5,
            "Cave Hydra cleaves both neighbors even when the defender kills it");
    }

    private static void Scroll(Game g, Controller p, string id)
    {
        // A Shatter spell roll replaces the Scroll with split halves; re-seed deterministically
        // on a non-Shatter roll (bounded) to prove recurrence and single-removal cleanup.
        bool verified = false;
        for (int seed = 10; seed < 40 && !verified; seed++)
        {
            var clean = WildSetsProof.CreateGame(seed, GenerationFormat.Wild);
            verified = ScrollOnce(clean, clean.Player1, id);
        }
        Core2026Proof.Check(verified, "a non-Shatter Scroll seed proves shift, recurrence and single-removal cleanup");
    }

    private static bool ScrollOnce(Game g, Controller p, string id)
    {
        var scroll = Add(p, id);
        Core2026Proof.Check(!OffersPlay(p, scroll), "the base Scroll is unplayable");
        End(g);
        Core2026Proof.Check(scroll.Card.Id == id, "Scroll does not shift on the opponent's turn");
        End(g);

        IPlayable Held(Controller owner) => owner.HandZone.SingleOrDefault(card =>
            card.AppliedEnchantments?.Any(e => e.Card.Id == "LOOT_104e") == true);
        var shifted = Held(p);
        if (shifted == null)
            return false;
        int mageClass = 1 << ((int)CardClass.MAGE - 1);
        Core2026Proof.Check(shifted.Card.Id != id && shifted.Card.Type == CardType.SPELL &&
            (OfflineCardPools.PrintedClassMask(shifted.Card) & mageClass) != 0 &&
            shifted.AppliedEnchantments.Count(e => e.Card.Id == "LOOT_104e") == 1, "Scroll shifts and installs one recurrence");
        int resBefore = shifted[(GameTag)31140]; // HandProgressRules.Residence
        string prevId = shifted.Card.Id;
        var restored = Game.LoadSnapshotWithPools(g.SaveSnapshot(), g.OfflinePools);
        bool verifiedCleanup = false;
        foreach (var game in new[] { g, restored })
        {
            var owner = game.Player1;
            var form = Held(owner);
            var listener = form.AppliedEnchantments.Single(e => e.Card.Id == "LOOT_104e");
            Core2026Proof.Check(form.Card.Id == prevId && form[(GameTag)31140] == resBefore,
                "residence survives the snapshot restore unchanged");
            End(game);
            form = Held(owner);
            Core2026Proof.Check(form.Card.Id == prevId && form[(GameTag)31140] == resBefore,
                "held form ignores the opponent's turn without advancing residence");
            End(game);
            form = Held(owner);
            if (form == null) continue; // second shift rolled a Shatter spell
            Core2026Proof.Check(form.Card.Type == CardType.SPELL &&
                form[(GameTag)31140] == resBefore + 1 &&
                form.AppliedEnchantments.Single(e => e.Card.Id == "LOOT_104e").Id == listener.Id,
                "owner's turn start shifts the form and increments residence once");

            // Playing the shifted form strips the recurrence exactly once (ExpiresOnHandExit only).
            Summon(owner, "CS2_182");
            Summon(owner.Opponent, "CS2_182");
            owner.BaseMana = 10;
            owner.UsedMana = 0;
            int historyBefore = game.PowerHistory.Full.Count;
            var option = owner.Options().Where(o => o.PlayerTaskType == PlayerTaskType.PLAY_CARD && o.Source?.Id == form.Id)
                .OrderBy(o => o.Target != null).FirstOrDefault();
            if (option != null)
            {
                var play = game.Process(option);
                Core2026Proof.Check(play, "the shifted form is playable");
                int hides = game.PowerHistory.Full.Skip(historyBefore)
                    .Count(entry => entry is PowerHistoryHideEntity hide && hide.EntityID == listener.Id);
                verifiedCleanup = hides == 1 &&
                    form.AppliedEnchantments?.Any(e => e.Card.Id == "LOOT_104e") != true;
                Core2026Proof.Check(verifiedCleanup,
                    $"playing a shifted Scroll removes its recurrence exactly once (hides={hides})");
            }
        }
        // The single-removal cleanup must be proven on every non-Shatter seed, never silently skipped.
        Core2026Proof.Check(verifiedCleanup, "the shifted Scroll's single-removal cleanup was verified");
        return true;
    }

    private static void Chest(Game g, Controller p, string id)
    {
        var chest = (Minion)Play(g, p, id);
        Generic.AddEnchantmentBlock(g, Cards.FromId("AT_045e"), chest, chest);
        End(g);
        Core2026Proof.Check(chest.AttackDamage == 1, "Chest ignores opponent turn start");
        End(g);
        Core2026Proof.Check(chest.AttackDamage == 4, "Chest sets its Attack rather than adding four");
        Generic.AddEnchantmentBlock(g, Cards.FromId("AT_045e"), chest, chest);
        End(g);
        End(g);
        Core2026Proof.Check(chest.AttackDamage == 4, "Chest resets its Attack on each friendly turn start");
    }

    private static void Twilight(Game g, Controller p, string id)
    {
        Kill(g, Summon(p, "CS2_182"));
        Kill(g, Summon(p, "LOOT_413"));
        Kill(g, Summon(p, "LOOT_413"));
        Kill(g, Summon(p.Opponent, "ICC_854"));
        p.Hero.Armor = 0;
        Play(g, p, id);
        var beetles = p.BoardZone.ToArray();
        Core2026Proof.Check(beetles.Length == 2 && beetles.All(b => b.Card.Id == "LOOT_413" && b.AttackDamage == 1 && b.Health == 1),
            "Twilight's Call summons one 1/1 per eligible friendly death, including repeated printings");
        Kill(g, beetles[0]);
        Core2026Proof.Check(p.Hero.Armor == 3, "the 1/1 copy retains the Deathrattle");
    }

    private static void Courser(Game g, Controller p, string id)
    {
        var courser = (Minion)Play(g, p, id);
        var friendlySpell = Add(p, "CS2_008");
        p.UsedMana = 0;
        Core2026Proof.Check(OffersPlay(p, friendlySpell, courser), "the owner can target Courser with a spell");
        End(g);
        var enemy = p.Opponent;
        enemy.BaseMana = 10;
        var hostileSpell = Add(enemy, "CS2_029");
        Core2026Proof.Check(!OffersPlay(enemy, hostileSpell, courser) &&
            !enemy.Options().Any(option => option.PlayerTaskType == PlayerTaskType.HERO_POWER && option.Target?.Id == courser.Id),
            "enemy spells and Hero Powers cannot target Courser");
        var attacker = Summon(enemy, "CS2_182");
        Attack(g, attacker, courser);
        Core2026Proof.Check(courser.Zone == p.GraveyardZone, "Courser remains attackable");
    }

    // #662: the Shadowy 1/1 must exist before the summon block so Khadgar duplicates 1/1s, not full bodies.
    private static void TwilightKhadgar()
    {
        for (int seed = 1; seed <= 3; seed++)
        {
            var g = WildSetsProof.CreateGame(seed, GenerationFormat.Wild);
            var p = g.Player1;
            Summon(p, "DAL_575");
            Kill(g, Summon(p, "LOOT_413"));
            Kill(g, Summon(p, "LOOT_413"));
            p.Hero.Armor = 0;
            Play(g, p, "LOOT_187");
            var board = p.BoardZone.ToArray();
            var beetles = board.Where(m => m.Card.Id == "LOOT_413").ToArray();
            Core2026Proof.Check(board[0].Card.Id == "DAL_575" && beetles.Length == 4 &&
                beetles.All(b => b.AttackDamage == 1 && b.Health == 1 &&
                    b.AppliedEnchantments?.Any(e => e.Card.Id == "LOOT_187e") == true),
                "Khadgar duplicates Twilight's Call's 1/1 copies as further 1/1 copies");
            Kill(g, beetles[0]);
            Core2026Proof.Check(p.Hero.Armor == 3, "the duplicated 1/1 copies keep the Deathrattle");
        }
        Console.WriteLine("PASS Mammoth ICC/LOOT LOOT_187+DAL_575; Khadgar duplicates 1/1s; seeds=3");
    }

    // #663: a deferred Secret (Untimely Death) must also repeat under Rhyssa, revealing the Secret only once.
    private static void UntimelyRhyssa()
    {
        var g = DeathKnightC1Proof.NewGame(1);
        var p = g.Player1;
        var secret = Play(g, p, "TIME_620");
        Summon(p, "DAL_573");
        var played = (Minion)Play(g, p, "CS2_182");
        End(g);
        Kill(g, played);
        var yetis = p.BoardZone.Where(m => m.Card.Id == "CS2_182").ToArray();
        var d = g.HistoryFacts.Query.Deaths().LastOrDefault(x => x.EntityId == played.Id);
        var playFact = d == null ? null : g.HistoryFacts.Query.Plays().FirstOrDefault(x => x.PlayId == d.FromPlayId);
        Core2026Proof.Check(p.SecretZone.Count == 0 && secret.Zone == p.GraveyardZone &&
            p.GraveyardZone.Count(card => card.Id == secret.Id) == 1,
            $"Untimely Death is revealed and consumed once under Rhyssa (secrets={p.SecretZone.Count}, exh={secret.IsExhausted}, curP={g.CurrentPlayer.PlayerId}, hasTrig={g.Triggers.Any(tr => tr.SourceId == secret.Id)}, playCtrl={playFact?.ControllerId}, ownerId={p.Id}, ownerPId={p.PlayerId}, d={d?.Turn}/{d?.FromPlayId}/{d?.PlayedTurn})");
        Core2026Proof.Check(p.BoardZone.Count(m => m.Card.Id == "DAL_573") == 1 && yetis.Length == 2 &&
            yetis.All(y => y.Id != played.Id && y.Health == 5),
            "Rhyssa repeats the deferred Untimely Death resummon for a second fresh body");
        Console.WriteLine("PASS Mammoth ICC/LOOT DAL_573+TIME_620; deferred Secret resummons twice");
    }

    private static void Voidlord(Game g, Controller p, string id)
    {
        var left = Summon(p, "CS2_182");
        var lord = (Minion)Summon(p, id);
        var right = Summon(p, "CS2_182");
        Kill(g, lord);
        var bodies = p.BoardZone.ToArray();
        Core2026Proof.Check(bodies.Length == 5 && bodies[0] == left && bodies[4] == right &&
            bodies.Skip(1).Take(3).All(m => m.Card.Id == "CS2_065"),
            "Voidwalkers fill the dying Voidlord's slot rightward");

        // Partial board space: 5 surviving allies + Voidlord -> 2 Voidwalkers fit in Voidlord's slot.
        var g2 = WildSetsProof.CreateGame(1, GenerationFormat.Wild);
        var p2 = g2.Player1;
        for (int i = 0; i < 5; i++) Summon(p2, "CS2_182");
        var lord2 = (Minion)Summon(p2, id);
        Kill(g2, lord2);
        Core2026Proof.Check(p2.BoardZone.Count == 7 &&
            p2.BoardZone.Skip(5).All(m => m.Card.Id == "CS2_065") &&
            p2.BoardZone.Take(5).All(m => m.Card.Id == "CS2_182"),
            "only the Voidwalkers that fit summon into the freed slots");
    }

    private static void Monk(Game g, Controller p, string id)
    {
        var monk = (Minion)Play(g, p, id);
        var heal = Add(p, "CS2_007");
        p.Hero.Damage = 2;
        p.UsedMana = 0;
        Core2026Proof.Check(!OffersPlay(p, heal, p.Hero), "Monk protects the hero from friendly spells too");
        End(g);
        var enemy = p.Opponent;
        enemy.BaseMana = 10;
        var fireball = Add(enemy, "CS2_029");
        Core2026Proof.Check(!OffersPlay(enemy, fireball, p.Hero) &&
            !enemy.Options().Any(option => option.PlayerTaskType == PlayerTaskType.HERO_POWER && option.Target?.Id == p.Hero.Id),
            "Monk blocks hostile spells and Hero Powers");
        Kill(g, monk);
        Core2026Proof.Check(OffersPlay(enemy, fireball, p.Hero), "Monk's protection ends when it leaves play");
    }

    private static void Twig(Game g, Controller p, string id)
    {
        var twig = (Weapon)Play(g, p, id);
        p.BaseMana = 4;
        p.UsedMana = 2;
        var weapon = Add(p, "LOOT_542");
        var play = p.Options().Single(option => option.PlayerTaskType == PlayerTaskType.PLAY_CARD && option.Source?.Id == weapon.Id);
        Core2026Proof.Check(g.Process(play) && twig.Zone == p.GraveyardZone && p.Hero.Weapon == weapon, "weapon replacement triggers Twig");
        Core2026Proof.Check(p.BaseMana == 4 && p.RemainingMana == 4, "Twig refreshes the existing crystals per TwigReplaceProof");
    }

    private static void Cataclysm(Game g, Controller p, string id)
    {
        var friendly = Summon(p, "LOOT_413");
        var enemy = Summon(p.Opponent, "CS2_182");
        Summon(p.Opponent, "LOOT_526");
        var dormant = p.Opponent.BoardZone.Last();
        var discarded = Add(p, "CS2_182");
        Play(g, p, id);
        Core2026Proof.Check(p.HandZone.IsEmpty && discarded.Zone == p.GraveyardZone && p.DiscardedEntities.Contains(discarded.Id),
            "Cataclysm discards the remaining hand");
        Core2026Proof.Check(friendly.Zone == p.GraveyardZone && enemy.Zone == p.Opponent.GraveyardZone &&
            p.Hero.Armor == 3 && p.Opponent.BoardZone.Single() == dormant, "Cataclysm destroys both boards' interactable minions");
    }

    private static void Evolution(Game g, Controller p, string id)
    {
        var body = Summon(p, "CS2_231");
        var enemy = Summon(p.Opponent, "CS2_231");
        var spell = Add(p, id);
        Core2026Proof.Check(!OffersPlay(p, spell, enemy), "Unstable Evolution cannot target enemy minions");
        PlayEntity(g, p, spell, body);
        Core2026Proof.Check(p.BoardZone.Single().Card.Cost == 1 && p.HandZone.Single().Card.Id == "LOOT_504t", "Unstable Evolution transforms a 0-drop and adds the repeat spell");
        PlayEntity(g, p, p.HandZone.Single(), p.BoardZone.Single());
        var repeat = p.HandZone.Single();
        Core2026Proof.Check(p.BoardZone.Single().Card.Cost == 2 && repeat.Card.Id == "LOOT_504t", "repeat spell evolves again and renews itself");
        End(g);
        Core2026Proof.Check(repeat.Zone == p.SetasideZone, "the unused repeat spell expires at turn end");
    }

    private static void Darkness(Game g, Controller p, string id)
    {
        var enemy = p.Opponent;
        Summon(p, id);
        Core2026Proof.Check(p.BoardZone.Single().Card.Id == "LOOT_526d" && !enemy.DeckZone.Any(c => c.Card.Id == "LOOT_526t"),
            "summoning Darkness starts it dormant without playing its Battlecry");
        Play(g, p, id);
        var sleepers = p.BoardZone.ToArray();
        var candles = enemy.DeckZone.Where(c => c.Card.Id == "LOOT_526t").ToArray();
        Core2026Proof.Check(sleepers.Length == 2 && sleepers.All(m => m.Untouchable && m.Card.Id == "LOOT_526d") &&
            candles.Length == 3 && candles.All(c => c.Card[GameTag.CASTSWHENDRAWN] == 1),
            "Darkness starts untouchable and its Battlecry shuffles three Casts When Drawn Candles");
        for (int i = 0; i < candles.Length; i++)
        {
            var replacement = Entity.FromCard(enemy, Cards.FromId("CS2_182"), zone: enemy.DeckZone);
            Generic.Draw(enemy, candles[i]);
            Core2026Proof.Check(candles[i].Zone == enemy.SetasideZone && replacement.Zone == enemy.HandZone &&
                g.HistoryFacts.Query.Casts().Any(cast => cast.EntityId == candles[i].Id && cast.CasterKind == HistoryCastKind.Drawn),
                "Candle casts from the draw and draws a replacement");
            Core2026Proof.Check(sleepers.All(m => i < 2 ? m.Untouchable && m.Card.Id == "LOOT_526d" :
                !m.Untouchable && m.Card.Id == id && m.AttackDamage == 20 && m.Health == 20),
                "only the third Candle awakens the dormant 20/20s in place");
        }
    }
}
