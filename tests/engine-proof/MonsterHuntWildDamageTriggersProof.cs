using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-damage-triggers")]
    internal static void VerifyWildDamageTriggers()
    {
        var failures = new List<string>();
        foreach (Action proof in new Action[] { SurvivalSummons, OnDamageSummons, OnDamageHeroEffects, OnDamageStatEffects, ArmorsmithCombat })
        {
            try { proof(); }
            catch (Exception error) { failures.Add(proof.Method.Name + ": " + error.Message); }
        }
        Check(failures.Count == 0, string.Join("\n", failures));
    }

    private static void SurvivalSummons()
    {
        foreach (var (sourceId, resultId) in new[] { ("BRM_019", "BRM_019"), ("ICC_405", ""), ("ICC_408", "ICC_900t") })
        foreach (string outcome in new[] { "room", "full", "lethal", "shield" })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "CS2_008" }, startingBoard: new[] { sourceId }.Concat(
                Enumerable.Repeat("GILA_601", outcome == "full" ? 6 : 5)).ToArray(), wildPool: true);
            var owner = game.Player1;
            var source = owner.BoardZone[0];
            if (outcome == "lethal") source.Damage = source.Health - 1;
            if (outcome == "shield") source.HasDivineShield = true;
            var originalIds = owner.BoardZone.Select(m => m.Id).ToHashSet();
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_008"), source);
            var adds = owner.BoardZone.Where(m => !originalIds.Contains(m.Id)).ToArray();
            Check(adds.Length == (outcome == "room" ? 1 : 0) &&
                (outcome == "lethal" ? source.Zone == owner.GraveyardZone : source.Zone == owner.BoardZone) && !source.HasDivineShield,
                sourceId + " summons only after surviving damage with an open slot: " + outcome);
            if (adds.Length == 1)
            {
                var created = adds[0];
                Check((resultId.Length == 0 ? created.Card.Rarity == Rarity.LEGENDARY : created.Card.Id == resultId) &&
                    created.Health == created.Card.Health && created.AttackDamage == created.Card.ATK,
                    sourceId + " creates the intended minion at its full printed stats");
            }
            if (outcome == "shield")
            {
                string identities = resultId.Length > 0 && resultId != sourceId ? $"{sourceId} {resultId}" : sourceId;
                Console.WriteLine($"PASS M7 mechanic {identities}: exact summon, lethal hit, full board and Divine Shield controls");
            }
        }
    }

    private static void OnDamageSummons()
    {
        foreach (var (sourceId, token, attack, health) in new[] { ("BRM_022", "BRM_022t", 2, 1), ("OG_318", "OG_318t", 2, 2) })
        foreach (bool lethal in new[] { false, true })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "CS2_008" }, startingBoard: new[] { "GILA_601", sourceId, "CS2_182" });
            var owner = game.Player1;
            var source = owner.BoardZone[1];
            if (lethal) source.Damage = source.Health - 1;
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_008"), source);
            var created = owner.BoardZone.Single(m => m.Card.Id == token);
            Check(created.AttackDamage == attack && created.Health == health && (token != "OG_318t" || created.HasTaunt) &&
                owner.BoardZone[lethal ? 1 : 2].Id == created.Id,
                $"{sourceId} creates its token next to the source, lethal {lethal}: {created.AttackDamage}/{created.Health}, board {string.Join(", ", owner.BoardZone.Select(m => m.Card.Id))}");
            if (lethal) Console.WriteLine($"PASS M7 mechanic {sourceId} {token}: exact token on nonlethal and lethal damage with adjacency");
        }
    }

    private static void OnDamageHeroEffects()
    {
        foreach (var (id, faceDamage, ownDamage, draws) in new[] { ("BRM_016", 2, 0, 0), ("UNG_087", 0, 3, 0),
            ("GIL_152", 3, 0, 0), ("EX1_007", 0, 0, 1) })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "CS2_008", "CS2_008", "CS2_008" }, startingBoard: new[] { id },
                p2Board: new[] { "GILA_601" });
            var owner = game.Player1;
            var source = owner.BoardZone.Single();
            source.HasDivineShield = true;
            var cards = owner.HandZone.Where(c => c.Card.Id == "CS2_008").ToArray();
            int deck = owner.DeckZone.Count;
            PlayCard(game, owner, cards[0], source);
            Check(owner.Hero.Damage == 0 && game.Player2.Hero.Damage == 0 && owner.DeckZone.Count == deck && !source.HasDivineShield,
                id + " ignores absorbed damage");
            PlayCard(game, owner, cards[1], source);
            source.Damage = source.BaseHealth - 1;
            PlayCard(game, owner, cards[2], source);
            Check(source.Zone == owner.GraveyardZone && owner.Hero.Damage == ownDamage * 2 && game.Player2.Hero.Damage == faceDamage * 2 &&
                owner.DeckZone.Count == deck - draws * 2 && game.Player2.BoardZone.Single().Damage == 0,
                id + " triggers once for nonlethal and once for lethal damage, excluding the Cannon");
            Console.WriteLine($"PASS M7 mechanic {id}: damage trigger, shield control, lethal damage and exact side effects");
        }
    }

    private static void OnDamageStatEffects()
    {
        foreach (var (id, gain, keep, enchantment) in new[] { ("ICC_031", 2, true, "ICC_031e"), ("EX1_399", 3, true, "EX1_399e"),
            ("GIL_155", 3, false, "GIL_155e"), ("OG_218", 3, false, "OG_218e"), ("EX1_414", 6, false, "EX1_414e"),
            ("EX1_009", 5, false, "EX1_009e"), ("EX1_390", 3, false, "EX1_390e"), ("EX1_393", 3, false, "EX1_393e"),
            ("EX1_412", 1, false, "EX1_412e") })
        {
            var game = HeroFight("GILA_600h", p1Hand: new[] { "CS2_008", "CS2_008", "CS2_007" }, startingBoard: new[] { id });
            var owner = game.Player1;
            var source = owner.BoardZone.Single();
            if (id == "EX1_009")
                PlayCard(game, owner, PlayToHand(owner, "CS2_004"), source);
            int attack = source.AttackDamage;
            PlayCard(game, owner, owner.HandZone.First(c => c.Card.Id == "CS2_008"), source);
            Check(source.AttackDamage == attack + gain && HasAttachment(source, enchantment) &&
                source.HasWindfury == (id == "EX1_412"), id + " applies its first damage-based Attack gain");
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_008"), source);
            Check(source.AttackDamage == attack + (keep ? 2 : 1) * gain &&
                HasAttachment(source, enchantment),
                $"{id} distinguishes repeated damage triggers from one conditional buff: base {attack}, now {source.AttackDamage}, enchants {source.AppliedEnchantments?.Count ?? 0}");
            PlayCard(game, owner, owner.HandZone.Single(c => c.Card.Id == "CS2_007"), source);
            Check(source.Damage == 0 && source.AttackDamage == attack + (keep ? 2 : 0) * gain &&
                HasAttachment(source, enchantment) == keep && !source.HasWindfury,
                id + " shows whether its Attack is retained or reset after healing");
            Console.WriteLine($"PASS M7 mechanic {id} {enchantment}: repeated damage, exact attachment, Attack scaling and healing control");
        }

        var weaponGame = HeroFight("GILA_600h", p1Hand: new[] { "CS2_106", "CS2_008", "CS2_007" }, startingBoard: new[] { "CS2_221" });
        var warrior = weaponGame.Player1;
        var smith = warrior.BoardZone.Single();
        PlayCard(weaponGame, warrior, warrior.HandZone.Single(c => c.Card.Id == "CS2_106"));
        var weapon = warrior.Hero.Weapon;
        int baseAttack = weapon.AttackDamage;
        PlayCard(weaponGame, warrior, warrior.HandZone.Single(c => c.Card.Id == "CS2_008"), smith);
        Check(weapon.AttackDamage == baseAttack + 2 && warrior.Hero.AttackDamage == baseAttack + 2 && HasAttachment(weapon, "CS2_221e"),
            "Spiteful Smith increases the equipped weapon and hero Attack while injured");
        PlayCard(weaponGame, warrior, warrior.HandZone.Single(c => c.Card.Id == "CS2_007"), smith);
        Check(weapon.AttackDamage == baseAttack && warrior.Hero.AttackDamage == baseAttack && !HasAttachment(weapon, "CS2_221e"),
            "healing Smith removes the weapon buff");
        Console.WriteLine("PASS M7 mechanic CS2_221 CS2_221e: wound enables weapon and hero Attack, healing removes both");
    }

    private static void ArmorsmithCombat()
    {
        var game = HeroFight("GILA_600h", startingBoard: new[] { "CFM_756" }, p2Board: new[] { "EX1_020", "CS2_120" });
        var owner = game.Player1;
        var enemy = game.Player2;
        var smith = owner.BoardZone.Single();
        var shielded = enemy.BoardZone[0];
        var crocolisk = enemy.BoardZone[1];
        smith.IsExhausted = false;
        Check(game.Process(MinionAttackTask.Any(owner, smith, shielded)) && owner.Hero.Armor == 0 && !shielded.HasDivineShield,
            "absorbed damage grants no Armor");
        Check(game.Process(EndTurnTask.Any(owner)) && game.Process(MinionAttackTask.Any(enemy, crocolisk, smith)) &&
            owner.Hero.Armor == smith.AttackDamage && crocolisk.Damage == smith.AttackDamage,
            "damage while retaliating grants equal Armor to the Armorsmith's owner");
        Console.WriteLine("PASS M7 mechanic CFM_756: shield absorption and Armor from retaliating damage");
    }
}
