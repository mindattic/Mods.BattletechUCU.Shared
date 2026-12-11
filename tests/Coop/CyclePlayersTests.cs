using System.Linq;
using System.Collections.Generic;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class CyclePlayersTests
{
    [TestCase(0, 1)]
    [TestCase(1, 1)]
    [TestCase(2, 2)]
    [TestCase(3, 2)]
    [TestCase(-1, 0)]
    public void PretendOwner(int teamIndex, int player) => Assert.That(CoopRules.PretendPlayerOf(teamIndex), Is.EqualTo(player));

    [Test]
    public void AsPlayerOneOnlyMechsOneAndTwoAreYours()
    {
        Assert.That(CoopRules.IsOtherPretendPlayers(0, 1), Is.False);
        Assert.That(CoopRules.IsOtherPretendPlayers(1, 1), Is.False);
        Assert.That(CoopRules.IsOtherPretendPlayers(2, 1), Is.True);
        Assert.That(CoopRules.IsOtherPretendPlayers(3, 1), Is.True);
    }

    [Test]
    public void AsPlayerTwoOnlyMechsThreeAndFourAreYours()
    {
        Assert.That(CoopRules.IsOtherPretendPlayers(0, 2), Is.True);
        Assert.That(CoopRules.IsOtherPretendPlayers(1, 2), Is.True);
        Assert.That(CoopRules.IsOtherPretendPlayers(2, 2), Is.False);
        Assert.That(CoopRules.IsOtherPretendPlayers(3, 2), Is.False);
    }

    [Test] public void NotOnYourTeamIsNeverBlocked() => Assert.That(CoopRules.IsOtherPretendPlayers(-1, 1), Is.False);

    [Test]
    public void SwitchTogglesBetweenOneAndTwo()
    {
        Assert.That(CoopRules.NextPlayer(1, 2), Is.EqualTo(2));
        Assert.That(CoopRules.NextPlayer(2, 2), Is.EqualTo(1));
        Assert.That(CoopRules.NextPlayer(CoopRules.NextPlayer(1, 2), 2), Is.EqualTo(1));
    }
}
