using System.Linq;
using System.Collections.Generic;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class HelpTextTests
{
    [Test]
    public void HostHelpExplainsSplitColoursAndJoining()
    {
        string t = CoopRules.HelpText(1, true);
        Assert.That(t, Does.Contain("Mechs 1-2")); Assert.That(t, Does.Contain("Mechs 3-4")); Assert.That(t, Does.Contain("You are Player 1"));
        Assert.That(t, Does.Contain("blue = Player 1")); Assert.That(t, Does.Contain("orange"));
        Assert.That(t, Does.Contain("can join this battle now"));
        Assert.That(t, Does.Contain("give Mechs to a player"));
    }

    [Test]
    public void GuestIsNotOfferedTheHostOnlyHandOver()
    {
        string t = CoopRules.HelpText(2, false);
        Assert.That(t, Does.Contain("You are Player 2"));
        Assert.That(t, Does.Not.Contain("give Mechs"));
        Assert.That(t, Does.Not.Contain("can join"));
    }

    [Test]
    public void SoloTestSaysWhereToSwitch() =>
        Assert.That(CoopRules.HelpText(0, false), Does.Contain("PLAY AS").And.Contain("every player"));

    [Test]
    public void NoHelpNamesAKey()
    {
        foreach (int role in new[] { 0, 1, 2 })
            Assert.That(CoopRules.HelpText(role, true), Does.Not.Contain("F1").And.Not.Contain("F5").And.Not.Contain("Ctrl").And.Not.Contain("PageUp").And.Not.Contain("Press"));
    }

    [Test]
    public void AWaitingHostIsToldToInviteFromSteam()
    {
        string t = CoopRules.HelpText(1, true);
        Assert.That(t, Does.Contain("Invite to Game"));
        Assert.That(t, Does.Not.Contain("isn't listed on Steam"), "v1.3 wrongly said a reopened battle has no Steam lobby");
    }

    [Test]
    public void EveryonesHelpPointsToTheCoopMenu()
    {
        foreach (int role in new[] { 0, 1, 2 }) Assert.That(CoopRules.HelpText(role, false), Does.Contain("Esc > COOP"));
    }
}
