using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;

internal static partial class MonsterHuntHeroesProof
{
    [GroupProof("monster-hunt-wild-modes")]
    internal static void VerifyWildModes()
    {
        foreach (var (cardId, first, second) in new[] {
            ("EX1_164", "EX1_164a", "EX1_164b"), ("EX1_154", "EX1_154a", "EX1_154b"),
            ("EX1_160", "EX1_160a", "EX1_160b"), ("EX1_178", "EX1_178a", "EX1_178b") })
        {
            foreach (int branch in new[] { 1, 2 })
            {
                var game = HeroFight("GILA_900h", p1Hand: new[] { cardId },
                    startingBoard: new[] { "CS2_182" }, p2Board: new[] { "GILA_601", "CS2_182" });
                var player = game.Player1;
                var friendly = player.BoardZone.Single();
                var cannon = player.Opponent.BoardZone.First();
                var enemy = player.Opponent.BoardZone.Last();
                var card = player.HandZone.Single(c => c.Card.Id == cardId);
                Check(card.ChooseOnePlayables.Select(c => c.Card.Id).SequenceEqual(new[] { first, second }),
                    cardId + " has its two authored options");
                GiveMana(player, 8);
                int handBefore = player.HandZone.Count;
                int deckBefore = player.DeckZone.Count;
                var options = PlayOptions(card).Where(option => option.ChooseOne == branch).ToArray();
                Check(options.Length > 0 && options.All(option => option.Target?.Id != cannon.Id), cardId + " excludes Cannons");
                var chosen = cardId == "EX1_154" ? options.Single(option => option.Target?.Id == enemy.Id) : options[0];
                Check(game.Process(chosen), cardId + " accepts the selected branch");

                switch (cardId)
                {
                    case "EX1_164":
                        Check(branch == 1 ? player.BaseMana == 10 && player.RemainingMana == 5 && player.DeckZone.Count == deckBefore
                            : player.BaseMana == 8 && player.RemainingMana == 3 && player.DeckZone.Count == deckBefore - 3 &&
                              player.HandZone.Count == handBefore + 2, "Nourish either adds two filled crystals or draws three cards");
                        break;
                    case "EX1_154":
                        Check(enemy.Damage == (branch == 1 ? 3 : 1) && player.DeckZone.Count == deckBefore - (branch == 1 ? 0 : 1),
                            "Wrath either deals three or deals one and draws a card");
                        break;
                    case "EX1_160":
                        Check(branch == 1 ? player.BoardZone.Any(m => m.Card.Id == "EX1_160t" && m.AttackDamage == 3 && m.Health == 2) && friendly.AttackDamage == 4
                            : player.BoardZone.Count == 1 && friendly.AttackDamage == 5 && friendly.Health == 6 &&
                              HasAttachment(friendly, "EX1_160be"),
                            "Power of the Wild either summons the 3/2 Panther or gives friendly minions +1/+1");
                        break;
                    case "EX1_178":
                        var ancient = (Minion)card;
                        Check(branch == 1 ? ancient.Health == 10 && ancient.AttackDamage == 5 && ancient.HasTaunt &&
                                ancient.AppliedEnchantments?.Any(e => e.Card.Id == "EX1_178ae") == true
                            : ancient.Health == 5 && ancient.AttackDamage == 10 && !ancient.HasTaunt &&
                              ancient.AppliedEnchantments?.Any(e => e.Card.Id == "EX1_178be") == true,
                            "Ancient of War keeps the branch's exact stats, Taunt and enchantment");
                        break;
                }
            }
            string fixedOutputs = cardId == "EX1_160" ? " EX1_160t EX1_160be" : cardId == "EX1_178" ? " EX1_178ae EX1_178be" : "";
            Console.WriteLine($"PASS M7 mechanic {cardId} {first} {second}{fixedOutputs}: exact legacy Choose One actors and separate branch outcomes");
        }

        var battle = HeroFight("GILA_900h", p1Hand: new[] { "EX1_277", "AT_064" },
            startingBoard: new[] { "CS2_142" }, p2Board: new[] { "GILA_601", "CS2_200" });
        var caster = battle.Player1;
        var ogre = caster.Opponent.BoardZone.Last();
        var cannonTarget = caster.Opponent.BoardZone.First();
        PlayCard(battle, caster, caster.HandZone.Single(c => c.Card.Id == "EX1_277"));
        Check(ogre.Damage + caster.Opponent.Hero.Damage == 4 && cannonTarget.Damage == 0 && caster.BoardZone.Single().Damage == 0,
            "Arcane Missiles distributes all four Spell Damage-enhanced hits among eligible enemies");
        int heroDamage = caster.Opponent.Hero.Damage;
        PlayCard(battle, caster, caster.HandZone.Single(c => c.Card.Id == "AT_064"), caster.Opponent.Hero);
        Check(caster.Opponent.Hero.Damage == heroDamage + 4 && caster.Hero.Armor == 3,
            "Bash amplifies the damage while giving precisely three Armor");
        Console.WriteLine("PASS M7 mechanic EX1_277 AT_064: Spell Damage on all eligible hits, Cannon exclusion, and unchanged Armor gain");
    }
}
