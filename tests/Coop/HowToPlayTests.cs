using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class HowToPlayTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void CoversStartTeamMechsSpectatorsShipSavingAndStuck(bool career)
    {
        var steps = CoopRules.HowToPlay(career);
        string all = string.Join("\n", steps.Select(s => s.title + " " + s.text));
        foreach (string topic in new[] { "START", "TEAM", "ASSIGN MECHS", "SPECTATOR", "SHIP", "SAVING", "STUCK" })
            Assert.That(all, Does.Contain(topic));
        Assert.That(all, Does.Contain("writes nothing into them"), "saves stay the game's own");
        Assert.That(all, Does.Contain(career ? "NEW CAREER" : "NEW CAMPAIGN"));
    }

    [Test]
    public void NamesNoKeys()
    {
        string all = string.Join("\n", CoopRules.HowToPlay(false).Select(s => s.text));
        Assert.That(all, Does.Not.Contain("F1").And.Not.Contain("F2").And.Not.Contain("F5").And.Not.Contain("Ctrl").And.Not.Contain("PageUp"));
    }

    [Test]
    public void APlayerWithNoMechsIsSpectating() =>
        Assert.That(CoopRules.MechsText(new int[0]), Is.EqualTo(CoopRules.Spectating));
}
