using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

namespace Mods.BattletechUCU.Shared.Tests
{
    public class SkirmishTeamsTests
    {
        [Test]
        public void ANewPlanIsEveryoneOnTeamOne()
        {
            var plan = CoopRules.NewTeamPlan();
            Assert.That(Enumerable.Range(1, LanceSplit.MaxPlayers).All(s => CoopRules.TeamOf(plan, s) == 1));
            Assert.That(CoopRules.SkirmishTeamsText(plan, new[] { 1, 2, 3 }), Does.StartWith("CO-OP"));
        }

        [Test]
        public void ThePlanTravelsToTheGuests()
        {
            var plan = CoopRules.NewTeamPlan();
            plan[2] = 2; plan[4] = 2;
            string msg = CoopRules.EncodeTeams(plan);
            Assert.That(msg, Does.EndWith("teams|v1|1,2,1,2"));
            Assert.That(CoopRules.DecodeTeams(msg).Skip(1), Is.EqualTo(new[] { 1, 2, 1, 2 }));
            Assert.That(CoopRules.DecodeTeams("ccoop|seats|v1|x:2"), Is.Null);
        }

        [Test]
        public void BadEntriesAreTeamOne()
        {
            Assert.That(CoopRules.DecodeTeams(CoopRules.EncodeTeams(null).Replace("1,1,1,1", "9,x,2")).Skip(1), Is.EqualTo(new[] { 1, 1, 2, 1 }));
        }

        [Test]
        public void ASplitIsPlayerAgainstPlayer()
        {
            var plan = CoopRules.NewTeamPlan();
            plan[2] = 2;
            Assert.That(CoopRules.SkirmishTeamsText(plan, new[] { 1, 2, 3 }), Is.EqualTo("PVP: Team 1 (Player 1, Player 3) against Team 2 (Player 2)."));
        }
    }
}
