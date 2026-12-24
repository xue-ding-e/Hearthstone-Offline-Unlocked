using System;
using System.Collections.Generic;
using System.Linq;
using PegasusGame;
using SabberStoneCore.Enums;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class Program
{
    private static void MonsterHuntLaterAdmission(string onlyCard)
    {
        var fixtures = new (string Suffix, string[] HumanBoard, string[] BossBoard, string Target)[] {
            ("42", new[] { "CS2_182" }, null, null),
            ("30", null, null, null),
            ("41", new[] { "CS2_182" }, new[] { "CS2_182" }, null),
            ("35", null, new[] { "CS2_182" }, "boss"),
            ("52", null, new[] { "CS2_182" }, null),
            ("51", new[] { "CS2_182" }, null, null),
            ("58", new[] { "CS2_182" }, null, "human"),
            ("34", null, null, null),
            ("25", null, null, null),
            ("68", new[] { "CS2_182" }, new[] { "GILA_BOSS_68t" }, "boss"),
            ("67", new[] { "CS2_182", "CS2_231", "CS2_182" }, null, null),
            ("63", null, null, null),
            ("47", null, null, null),
            ("40", new[] { "CS2_182" }, null, "human"),
            ("64", null, null, null),
            ("62", null, new[] { "CS2_231" }, null),
            ("55", null, null, null),
            ("54", null, null, null),
            ("56", new[] { "CS2_182" }, null, "human"),
            ("39", null, new[] { "CS2_182" }, null),
            ("26", new[] { "CS2_182" }, null, "human"),
            ("26", new[] { "CS2_182" }, Enumerable.Repeat("CS2_231", 7).ToArray(), "human"),
            ("24", new[] { "CS2_231" }, null, null),
            ("57", new[] { "CS2_231", "CS2_182" }, null, null),
            ("50", null, null, null),
            ("46", null, new[] { "CS2_182" }, null),
            ("27", null, new[] { "CS2_182" }, "boss"),
            ("33", new[] { "CS2_231" }, new[] { "CS2_182" }, "boss"),
        };
        foreach (var fixture in fixtures)
        {
            string bossId = fixture.Suffix, powerId = "GILA_BOSS_" + bossId + "p";
            if (onlyCard != null && powerId != onlyCard) continue;
            string humanCard = bossId switch {
                "47" => "EX1_015",
                "50" or "63" => "CS2_023",
                "24" or "39" or "67" or "26" => "CS2_029",
                _ => null
            };
            string deckCard = bossId switch {
                "25" => "EX1_610",
                "30" => "GILA_BOSS_99t2",
                "63" => "CS2_024",
                _ => "CS2_182"
            };
            var encounter = new EncounterSpec {
                PlayerHero = "GILA_600h", PlayerStartingHealth = 30, PlayerDeck = MageRunDeck.Split(','),
                PlayerBoard = new[] { "GILA_601" }.Concat(fixture.HumanBoard ?? Array.Empty<string>()).ToArray(),
                PlayerHand = humanCard == null ? null : new[] { humanCard },
                NpcHero = "GILA_BOSS_" + bossId + "h", NpcDeck = Enumerable.Repeat(deckCard, 18).ToArray(),
                NpcBoard = fixture.BossBoard, NpcStartingMana = 3, NpcStartingWeapon = bossId == "33" ? "GILA_BOSS_33t" : null,
                NpcCoin = false, FirstPlayer = 1, MissionId = 2706, BoardId = 64, NpcCardBack = 131,
            };
            var capture = new Capture();
            var match = new NativeMatch(capture.Send, "warrior", "warrior", 4242) {
                Encounter = encounter, DebugScenario = DebugScenario.Parse("humanMana=10"), BotTrace = _ => { },
            };
            match.Start();
            match.SendChoices(capture.Last<EntityChoices>(17).Id, new List<int>());
            var game = match.Game;
            var human = game.Player1;
            var boss = game.Player2;
            bool fullBoardNab = bossId == "26" && boss.BoardZone.IsFull;
            bool exercised;

            void BossAction(PlayerTask task) => match.ActNpc(new GoldenDecision(BotAction.From(task), 0, 1, 1, "Exhausted", null, null));
            void PlayHuman(int target = 0) => SendCardOption(match, capture, human.HandZone.First(card => card.Card.Id == humanCard).Id, target);
            int HumanTarget(string id) => human.BoardZone.First(minion => minion.Card.Id == id).Id;
            void Power(int? target = null) =>
                BossAction(boss.Options().Single(option => option.PlayerTaskType == PlayerTaskType.HERO_POWER && option.Target?.Id == target));

            switch (bossId)
            {
                case "24":
                    PlayHuman(HumanTarget("CS2_231"));
                    exercised = boss.BoardZone.Single().Card.Id == "GILA_BOSS_24t";
                    break;
                case "39":
                    int oldDeck = boss.DeckZone.Count;
                    PlayHuman(boss.BoardZone.Single().Id);
                    exercised = boss.BoardZone.IsEmpty && boss.DeckZone.Count == oldDeck + 1;
                    break;
                case "47":
                    int humanDeck = human.DeckZone.Count;
                    PlayHuman();
                    exercised = human.DeckZone.Count == humanDeck - 2;
                    break;
                case "50":
                    PlayHuman();
                    exercised = human.HandZone.Any(card => card[GameTag.GHOSTLY] != 0);
                    break;
                case "63":
                    int bossDeck = boss.DeckZone.Count;
                    PlayHuman();
                    exercised = boss.DeckZone.Count == bossDeck - 1;
                    break;
                case "67":
                    PlayHuman(HumanTarget("CS2_231"));
                    exercised = human.BoardZone.Count(m => m.Card.Id == "CS2_182" && m.AttackDamage == 5) == 2;
                    break;
                case "46":
                    exercised = boss.BoardZone.Single().AttackDamage == 5;
                    break;
                default:
                    if (bossId == "52") boss.Hero.Damage = 15;
                    if (bossId == "42") boss.Hero.Armor = 3;
                    if (bossId == "33") boss.Hero.Damage = 10;
                    FlushFieldHistory(match);
                    SendEndTurn(match, capture);
                    if (bossId == "30")
                    {
                        int before = boss.Hero.Health;
                        BossAction(boss.Options().First(option => option.Source?.Card.Id == deckCard));
                        exercised = boss.Hero.Health == before - 2 && boss.Hero.Armor == 8;
                        break;
                    }
                    if (bossId == "52")
                    {
                        exercised = boss.Hero.Card.Id == "GILA_BOSS_52h2" && boss.Hero.Armor == 15 && game[GameTag.MISSION_EVENT] == 101;
                        Power();
                        exercised &= boss.BoardZone.Single().AttackDamage == 5;
                        break;
                    }
                    if (bossId == "33")
                        BossAction(boss.Options().Single(option => option.PlayerTaskType == PlayerTaskType.HERO_ATTACK
                            && option.Target?.Id == HumanTarget("CS2_231")));
                    int humanHealth = human.Hero.Health, bossDamage = boss.Hero.Damage, hand = boss.HandZone.Count;
                    int? target = fixture.Target == "human" ? HumanTarget("CS2_182") : fixture.Target == "boss" ? boss.BoardZone.Single().Id : null;
                    int mana = boss.RemainingMana;
                    Power(target);
                    exercised = bossId switch {
                        "25" => boss.SecretZone.Count == 1,
                        "26" when fullBoardNab => boss.RemainingMana == mana - 2 && boss.BoardZone.IsFull &&
                            boss.BoardZone.All(m => m.Card.Id == "CS2_231") &&
                            human.GraveyardZone.Any(m => m.Id == target),
                        "26" => boss.BoardZone.Single().Card.Id == "GILA_BOSS_26t" && human.BoardZone.Count == 1,
                        "27" => boss.BoardZone.IsEmpty && boss.HandZone.Count == hand + 3,
                        "33" => boss.Hero.Weapon.AttackDamage == 2 && boss.Hero.Damage == bossDamage - 8,
                        "34" => human.Hero.Health == humanHealth / 2,
                        "35" => boss.BoardZone.Single().HasLifeSteal,
                        "40" => boss.HandZone.OfType<Minion>().Any(card => card.AttackDamage == 2 && card.Health == 2 && card.Cost == 2),
                        "41" => boss.BoardZone.IsEmpty && human.BoardZone.Count == 1,
                        "42" => boss.Hero.Armor == 0 && human.BoardZone.Any(m => m.Damage == 3),
                        "51" => human.Hero.Health == humanHealth - 1,
                        "54" => boss.HandZone.All(card => card.Cost == 3),
                        "55" => boss.BoardZone.Count == 3,
                        "56" => human.BoardZone.Any(m => m.Card.Cost == 6),
                        "57" => !boss.Hero.HeroPower.IsExhausted && human.BoardZone.All(m => m.Card.Id != "CS2_231"),
                        "58" => human.BoardZone.Count == 1 && human.DeckZone.Any(card => card.Card.Id == "CS2_182" && card.Cost == 0),
                        "62" => boss.BoardZone.IsEmpty,
                        "64" => boss.HandZone.Count == hand && human.HandZone.Count == 4,
                        "68" => boss.BoardZone.Single().Poisonous && human.BoardZone.Any(m => m.Damage == 1),
                        _ => false
                    };
                    if (bossId == "26" && !fullBoardNab && exercised)
                    {
                        BossAction(boss.Options().Single(option => option.PlayerTaskType == PlayerTaskType.END_TURN));
                        PlayHuman(boss.BoardZone.Single().Id);
                        exercised = boss.BoardZone.IsEmpty && human.BoardZone.Any(m => m.Card.Id == "CS2_182");
                    }
                    break;
            }
            Check(exercised && human.BoardZone.Any(minion => minion.Card.Id == "GILA_601"), "native Monster Hunt fixture exercises " + powerId);
            AdmitFixture("monster-hunt", fullBoardNab ? powerId + "-full-board" : powerId,
                human.PlayerId, capture.HistorySnapshots(), game);
        }
    }
}
