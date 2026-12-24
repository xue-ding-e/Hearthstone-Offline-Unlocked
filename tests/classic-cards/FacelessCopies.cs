using SabberStoneCore.Enums;
using SabberStoneCore.Model;
using SabberStoneCore.Model.Entities;
using SabberStoneCore.Tasks.PlayerTasks;

internal static partial class ClassicScenarios
{
    private static void ClassicWindfuryAttacks()
    {
        foreach (bool history in new[] { false, true })
        {
            Case("warsong-worgen-windfury-history-" + history, () => {
                var p = Match(CardClass.WARRIOR, history: history).Player1;
                var worgen = PlayEnragedWorgen(p);
                AttackEnemyHero(worgen);
                Check(worgen.NumAttacksThisTurn == 1 && !worgen.IsExhausted, "one Windfury attack remains after the first hit");
                AttackEnemyHero(worgen);
                Check(worgen.NumAttacksThisTurn == 2 && worgen.IsExhausted && p.Opponent.Hero.Damage == 12 &&
                    WorgenAttackOption(worgen) == null, "both Windfury attacks hit and a third is unavailable");
            });

            Case("faceless-worgen-independent-attacks-history-" + history, () => {
                var p = Match(CardClass.WARRIOR, history: history).Player1;
                var worgen = PlayEnragedWorgen(p);
                AttackEnemyHero(worgen);
                var copy = (Minion)Play(p, "EX1_564", worgen);
                Check(copy.HasCharge && copy.HasWindfury && copy.AttackDamage == 6 && copy.Health == 2,
                    "copy has the original's keywords, stats and damage");
                Check(copy.NumAttacksThisTurn == 0, "copy has spent zero attacks");
                if (history)
                    Check(copy[GameTag.NUM_ATTACKS_THIS_TURN] == 0, "client sees zero spent attacks on the copy");
                AttackEnemyHero(copy);
                AttackEnemyHero(copy);
                Check(copy.NumAttacksThisTurn == 2 && copy.IsExhausted && WorgenAttackOption(copy) == null &&
                    worgen.NumAttacksThisTurn == 1 && p.Opponent.Hero.Damage == 18, "copy spent its two independent attacks");
                Play(p, "CS2_089", copy);
                Check(copy.AttackDamage == 5 && copy.Health == 3 && !copy.HasWindfury && copy.IsExhausted &&
                    worgen.HasWindfury && worgen.AttackDamage == 6, "healing clears only the copy's Enrage");
            });
        }
    }

    private static Minion PlayEnragedWorgen(Controller p)
    {
        Play(p, "EX1_084"); // Warsong Commander
        var worgen = (Minion)Play(p, "EX1_412");
        Play(p, "EX1_603", worgen); // Cruel Taskmaster
        Check(worgen.HasCharge && worgen.HasWindfury && worgen.AttackDamage == 6 && worgen.Health == 2,
            "Warsong and Taskmaster give the Worgen Charge, Windfury and 6/2 stats");
        return worgen;
    }

    private static PlayerTask WorgenAttackOption(Minion worgen) => worgen.Controller.Options().SingleOrDefault(task =>
        task.PlayerTaskType == PlayerTaskType.MINION_ATTACK && task.Source.Id == worgen.Id &&
        task.Target.Id == worgen.Controller.Opponent.Hero.Id);

    private static void AttackEnemyHero(Minion worgen)
    {
        var attack = WorgenAttackOption(worgen);
        Check(attack != null && worgen.Game.Process(attack), "Worgen cannot take its next attack");
    }

    private static void FacelessCopies()
    {
        Case("faceless-enrage", () => {
            var p = Match().Player1;
            var grommash = (Minion)Play(p, "EX1_414");
            Play(p, "CS2_189", grommash);
            Check(grommash.AttackDamage == 10 && grommash.Health == 8, "one Enrage on the original");
            var copy = (Minion)Play(p, "EX1_564", grommash);
            Check(copy.AttackDamage == 10 && copy.Health == 8, "copy must apply Enrage once");
            Play(p, "CS2_089", copy);
            Check(copy.AttackDamage == 4 && copy.Health == 9 && grommash.AttackDamage == 10, "healing the copy clears only its Enrage");
            copy.Silence();
            Check(copy.AttackDamage == 4, "silencing the healed copy must not remove Enrage twice");
        });

        foreach (var (spell, bonus) in new[] { ("DREAM_05", 5), ("EX1_316", 4) })
            Case("faceless-expiry-" + spell, () => {
                var game = Match();
                var p = game.Player1;
                var ogre = Summon(p, "CS2_200");
                Play(p, spell, ogre);
                var copy = (Minion)Play(p, "EX1_564", ogre);
                Check(copy.AttackDamage == 6 + bonus && copy.Health == 7 + bonus, "copy retains the enchantment stats");
                foreach (var branch in new[] { game, Game.LoadSnapshot(game.SaveSnapshot()) }) {
                    End(branch);
                    if (spell == "DREAM_05") {
                        Check(branch.Player1.BoardZone.Count == 2, "Nightmare must wait for the next friendly turn");
                        End(branch);
                    }
                    Check(branch.Player1.BoardZone.Count == 0, "both enchanted minions must expire");
                }
            });

        Case("faceless-nightmare-keeps-caster-turn", () => {
            var game = Match();
            var p = game.Player1;
            var ogre = Summon(p.Opponent, "CS2_200");
            End(game);
            Play(p.Opponent, "DREAM_05", ogre);
            End(game);
            var copy = (Minion)Play(p, "EX1_564", ogre);
            Check(copy.Health == 12 && ogre.Health == 12, "both Ogres keep Nightmare during the copy turn");
            End(game);
            Check(p.GraveyardZone.Contains(copy) && p.Opponent.GraveyardZone.Contains(ogre),
                "both Nightmare effects expire on their caster's next turn");
        });

        Case("faceless-loses-opposing-health-aura", () => {
            foreach (bool friendlyAura in new[] { false, true }) {
                var p = Match().Player1;
                var defender = Summon(p.Opponent, "CS2_179");
                Summon(p.Opponent, "CS2_222");
                if (friendlyAura) Summon(p, "CS2_222");
                Play(p, "CS2_024", defender);
                Play(p, "DS1_185", defender);
                Check(defender.Health == 1, "opposing Champion keeps the target alive");
                var copy = (Minion)Play(p, "EX1_564", defender);
                Check(friendlyAura ? p.BoardZone.Contains(copy) && copy.Health == 1 : p.GraveyardZone.Contains(copy),
                    "the destination's Health aura determines whether the copy lives");
                Check(p.Opponent.BoardZone.Contains(defender) && defender.Health == 1, "the original must survive");
            }
        });

        foreach (bool shields in new[] { false, true })
            Case("faceless-warsong-frothing-shields-" + shields, () => {
                var p = Match().Player1;
                Summon(p.Opponent, "CS2_200");
                Summon(p.Opponent, "CS2_200");
                Summon(p.Opponent, shields ? "EX1_008" : "CS2_200");
                Summon(p.Opponent, shields ? "EX1_020" : "CS2_200");
                Play(p, "EX1_084");
                var frothing = (Minion)Play(p, "EX1_604");
                Play(p, "EX1_400");
                var copy = (Minion)Play(p, "EX1_564", frothing);
                int attack = shields ? 6 : 8;
                Check(frothing.AttackDamage == attack && frothing.Health == 3, "shield prevention changes the trigger count");
                Check(copy.AttackDamage == attack && copy.Health == 3, "copy retains Frothing's buffs and damage once");
                var attackers = p.Options().Where(t => t.PlayerTaskType == PlayerTaskType.MINION_ATTACK).Select(t => t.Source.Id).ToHashSet();
                Check(attackers.Contains(frothing.Id) && attackers.Contains(copy.Id), "both Berserkers can attack immediately");
            });
    }
}
