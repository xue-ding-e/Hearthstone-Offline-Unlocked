using SabberStoneCore.Enums;
using SabberStoneCore.Actions;
using SabberStoneCore.Kettle;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-deck-summons")]
    internal static void VerifyWildDeckSummons()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { WitchingHour, FilteredRecruitDeaths, DragonlordHandSummon,
            AlannaDragons, ArsenalReveal, EndStepDraw })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void WitchingHour()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "GIL_571" }, startingBoard: new[] { "CS2_182" },
            p2Board: new[] { "CS2_120" }, wildPool: true);
        var owner = game.Player1;
        var opponent = owner.Opponent;
        var spell = owner.HandZone.Single(c => c.Card.Id == "GIL_571");
        owner.BoardZone.Single().Destroy();
        opponent.BoardZone.Single().Destroy();
        game.DeathProcessingAndAuraUpdate();
        var discarded = PlayToHand(owner, "CS2_120");
        Generic.DiscardBlock(owner, discarded);
        GiveMana(owner);
        Check(discarded.Zone == owner.GraveyardZone && PlayOptions(spell).Length == 0,
            "an opposing Beast death, a friendly non-Beast death and a discarded Beast do not qualify");

        var beast = (Minion)PlayToHand(owner, "GIL_623");
        PlayCard(game, owner, beast);
        Check(beast.Health < beast.Card.Health && beast.HasTaunt, "Witchwood Grizzly was reduced by its hand-based Battlecry");
        beast.Destroy();
        game.DeathProcessingAndAuraUpdate();
        while (!owner.BoardZone.IsFull) PutOnBoard(owner, "CS2_231");
        GiveMana(owner);
        Check(PlayOptions(spell).Length == 0, "a full board denies Witching Hour");
        owner.BoardZone.Last().Destroy();
        game.DeathProcessingAndAuraUpdate();
        PlayCard(game, owner, spell);
        var returned = owner.BoardZone.Single(c => c.Card.Id == "GIL_623");
        Check(returned.Id != beast.Id && beast.Zone == owner.GraveyardZone && returned.Health == beast.Card.Health && returned.HasTaunt,
            "Witching Hour summons a fresh, full-health Grizzly without replaying the Battlecry");
        Console.WriteLine("PASS M7 mechanic GIL_571: friendly Beast ownership, target availability, full-board denial, fresh summon without Battlecry");
    }

    private static void FilteredRecruitDeaths()
    {
        foreach (var (sourceId, qualifying, excluded) in new[] {
            ("LOOT_306", new[] { "EX1_301" }, "CS2_182"),
            ("LOOT_314", new[] { "ICC_025", "CS2_182" }, "CS2_200"),
            ("LOOT_511", new[] { "GIL_623", "CS2_120" }, "CS2_182")
        })
        {
            var game = HeroFight("GILA_400h", p1Hand: new[] { sourceId }, wildPool: true,
                p1Deck: Enumerable.Repeat("CS2_106", 12).ToArray());
            var owner = game.Player1;
            var candidates = StageDraws(owner, qualifying.Append(excluded).ToArray());
            var source = (Minion)owner.HandZone.Single(c => c.Card.Id == sourceId);
            PlayCard(game, owner, source);
            int recruitedOnPlay = sourceId == "LOOT_511" ? 1 : 0;
            Check(candidates.Take(qualifying.Length).Count(c => c.Zone == owner.BoardZone) == recruitedOnPlay,
                sourceId + " recruits immediately only if it has a Battlecry");
            source.Destroy();
            game.DeathProcessingAndAuraUpdate();
            Check(candidates.Take(qualifying.Length).All(c => c.Zone == owner.BoardZone) &&
                candidates.Last().Zone == owner.DeckZone && owner.BoardZone.Count == qualifying.Length &&
                owner.BoardZone.All(c => c.Card.Id != "GIL_623" || c.Health == c.Card.Health) &&
                owner.BoardZone.All(c => c.Card.Id != "ICC_025t"),
                sourceId + " moves the exact eligible deck actors and never plays their Battlecries");
            Console.WriteLine($"PASS M7 mechanic {sourceId}: exact deck actors, type or cost filter, Battlecry versus Deathrattle timing");
        }
    }

    private static void DragonlordHandSummon()
    {
        var game = HeroFight("GILA_400h", p1Hand: new[] { "OG_317", "NEW1_023", "EX1_284", "CS2_029" },
            startingBoard: Enumerable.Repeat("CS2_231", 5).ToArray(), wildPool: true);
        var owner = game.Player1;
        var deathwing = (Minion)owner.HandZone.Single(c => c.Card.Id == "OG_317");
        var dragons = owner.HandZone.Where(c => c.Id != deathwing.Id && c.Card.IsRace(Race.DRAGON)).ToArray();
        PlayCard(game, owner, deathwing);
        deathwing.Destroy();
        game.DeathProcessingAndAuraUpdate();
        Check(dragons.All(c => c.Zone == owner.BoardZone) && owner.HandZone.Any(c => c.Card.Id == "CS2_029") &&
            owner.BoardZone.IsFull, "Dragonlord moves both original held Dragons into the two slots and keeps the spell");
        Console.WriteLine("PASS M7 mechanic OG_317: original Dragon actors cross from hand to board within capacity");
    }

    private static void AlannaDragons()
    {
        foreach (int count in new[] { 0, 1, 2, 3 })
        foreach (int capacity in new[] { 0, 2, 6 })
        {
            var game = HeroFight("GILA_900h", p1Hand: new[] { "LOOT_535", "CS2_008" },
                startingBoard: Enumerable.Repeat("CS2_231", 6 - capacity).ToArray(), wildPool: true);
            var owner = game.Player1;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_008"), owner.Opponent.Hero);
            for (int i = 0; i < count; i++)
            {
                var spell = PlayToHand(owner, "CS2_028");
                if (i == 0) spell.Cost = 4;
                PlayCard(game, owner, spell);
            }
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "LOOT_535"));
            var dragons = owner.BoardZone.Where(c => c.Card.Id == "LOOT_535t").ToArray();
            int expected = Math.Min(capacity, count);
            Check(dragons.Length == expected && dragons.All(c => c.AttackDamage == 5 && c.Health == 5 && c.Card.IsRace(Race.DRAGON)),
                $"Alanna should summon exactly {expected} Dragons with {capacity} open slots, got {dragons.Length}");
        }
        Console.WriteLine("PASS M7 mechanic LOOT_535 LOOT_535t: exact odd and even counts, board capacity, low-cost control and printed Dragon stats");
    }

    private static void ArsenalReveal()
    {
        foreach (bool armed in new[] { false, true })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "GIL_537" }, startingBoard: new[] { "CS2_142", "CS2_200", "GILA_601" },
                p2Board: new[] { "CS2_200", "GILA_601" }, wildPool: true);
            var owner = game.Player1;
            var weapon = armed ? StageDraws(owner, "CS2_106").Single() : null;
            var spell = owner.HandZone.Single(c => c.Card.Id == "GIL_537");
            PlayCard(game, owner, spell);
            var history = game.PowerHistory.Full.ToList();
            var reveals = history.OfType<PowerHistoryBlockStart>().Where(row => row.BlockType == BlockType.REVEAL_CARD && row.Source == spell.Id).ToArray();
            Check(reveals.Length == (armed ? 1 : 0), "Arsenal reveals a weapon only when one is in the deck");
            if (armed)
            {
                var start = history.IndexOf(reveals.Single());
                Check(reveals[0].Target == weapon.Id && history.Skip(start + 1).Take(4).OfType<PowerHistoryShowEntity>()
                    .Any(row => row.Entity.Id == weapon.Id && row.Entity.Name == "CS2_106") &&
                    history.Skip(start + 1).Take(4).OfType<PowerHistoryHideEntity>().Any(row => row.EntityID == weapon.Id) &&
                    weapon.Zone == owner.DeckZone, "the exact revealed actor is hidden again inside the deck");
            }
            Check(owner.BoardZone.Concat(owner.Opponent.BoardZone).Where(c => c.Card.Id == "CS2_200")
                .All(c => c.Damage == (armed ? weapon.Card.ATK + 1 : 0)) &&
                owner.BoardZone.Concat(owner.Opponent.BoardZone).Where(c => c.Card.Id == "GILA_601").All(c => c.Health == 3),
                "Arsenal applies the revealed Attack plus Spell Damage to ordinary minions on both sides");
        }
        Console.WriteLine("PASS M7 mechanic GIL_537: exact deck reveal and rehide, both sides, no-weapon and Cannon controls");
    }

    private static void EndStepDraw()
    {
        var game = HeroFight("GILA_900h", p1Hand: new[] { "LOOT_108" }, wildPool: true);
        var owner = game.Player1;
        var source = owner.HandZone.Single(c => c.Card.Id == "LOOT_108");
        var staged = StageDraws(owner, "CS2_029", "CS2_120", "CS2_200", "CS2_182");
        PlayCard(game, owner, source);
        Check(owner.Hero.Weapon == source && staged.All(c => c.Zone == owner.DeckZone), "Aluneth does not draw when equipped");
        Check(game.Process(EndTurnTask.Any(owner)) && staged.Take(3).All(c => c.Zone == owner.HandZone) &&
            staged.Last().Zone == owner.DeckZone, "Aluneth draws three exact actors at the owner's end step");
        Check(game.Process(EndTurnTask.Any(owner.Opponent)) && staged.Last().Zone == owner.HandZone &&
            owner.DeckZone.Count == 8, "the following friendly turn starts with only its natural draw");
        Console.WriteLine("PASS M7 mechanic LOOT_108: equip, exact three-card owner end-step draw and opposing end-step control");
    }
}
