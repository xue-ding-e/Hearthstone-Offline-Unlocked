using SabberStoneCore.Actions;
using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-summon-triggers")]
    internal static void VerifyWildSummonTriggers()
    {
        var game = HeroFight("GILA_400h", startingBoard: new[] { "CS2_237", "ICC_808", "OG_313" },
            p1Hand: new[] { "EX1_366", "CS2_120", "CS2_182" });
        var shaw = game.Player1;
        var knight = Entity.FromCard(shaw, Cards.FromId("AT_041"));
        shaw.DeckZone.Add(knight, 1);
        var crypt = shaw.BoardZone.Single(m => m.Card.Id == "ICC_808");
        PlayCard(game, shaw, shaw.HandZone.Single(c => c.Card.Id == "EX1_366"));
        var sword = shaw.Hero.Weapon;
        sword.Damage = sword.Durability - 2;
        int deckCount = shaw.DeckZone.Count;
        var crocolisk = (Minion)shaw.HandZone.Single(c => c.Card.Id == "CS2_120");
        PlayCard(game, shaw, crocolisk);
        Check(shaw.DeckZone.Count == deckCount - 1 && knight.Zone == shaw.DeckZone &&
            crypt.Health == 7 && HasAttachment(crypt, "ICC_808e") && sword.Durability == 1 &&
            crocolisk.AttackDamage == 4 && crocolisk.Health == 5 && HasAttachment(crocolisk, "EX1_366e") &&
            HasAttachment(crocolisk, "OG_313e"),
            "a friendly Beast draws a card and gets both summon buffs; Sword spends one durability");
        Check(Generic.Draw(shaw, knight) == knight, "draw the actual Knight from the deck");
        game.AuraUpdate();
        int costAfterBeast = knight.Card.Cost - game.HistoryFacts.Query.Summons().Count(f =>
            f.ControllerId == shaw.Id && f.Definition.ReadDefinition().IsRace(Race.BEAST));
        Check(costAfterBeast < knight.Card.Cost && knight.Cost == costAfterBeast,
            $"Knight of the Wild includes Beasts summoned before the draw, expected {costAfterBeast}, actual {knight.Cost}");
        deckCount = shaw.DeckZone.Count;
        var yeti = (Minion)shaw.HandZone.First(c => c.Card.Id == "CS2_182");
        PlayCard(game, shaw, yeti);
        Check(knight.Cost == costAfterBeast && shaw.DeckZone.Count == deckCount && crypt.Health == 8 &&
            sword.Zone == shaw.GraveyardZone && yeti.AttackDamage == 5 && yeti.Health == 6 && !HasAttachment(yeti, "OG_313e"),
            "the last durability buffs a non-Beast before breaking while Beast listeners ignore it");
        UseHeroPower(game, shaw);
        var bloodhound = shaw.BoardZone.Single(m => m.Card.Id == "GILA_400t");
        Check(knight.Cost == costAfterBeast - 1 &&
            shaw.DeckZone.Count == deckCount - 1 && crypt.Health == 9 &&
            bloodhound.AttackDamage == 2 && bloodhound.Health == 2,
            "a non-played friendly Bloodhound triggers the draw, hand discount and surviving summon buffs");
        Check(game.Process(EndTurnTask.Any(shaw)), "begin opposing turn");
        var enemy = shaw.Opponent;
        var opposingBeast = (Minion)PlayToHand(enemy, "CS2_120");
        PlayCard(game, enemy, opposingBeast);
        Check(knight.Cost == costAfterBeast - 1 && shaw.DeckZone.Count == deckCount - 1 && crypt.Health == 9 &&
            opposingBeast.AttackDamage == 2 && opposingBeast.Health == 3,
            "the opposing Beast never triggers friendly summon effects");
        Console.WriteLine("PASS M7 mechanic AT_041 CS2_237 EX1_366 EX1_366e ICC_808 ICC_808e OG_313 OG_313e: game-long Beast count, summoned Beast and non-Beast, final weapon durability, opposing side");
    }
}
