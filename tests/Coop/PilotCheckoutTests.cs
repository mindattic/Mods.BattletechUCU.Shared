using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class PilotCheckoutTests
{
    static readonly Func<string, bool> Everyone = _ => true;

    [Test]
    public void OnePlayerTrainsAMechWarriorAtATime()
    {
        var p = new PilotCheckouts();
        Assert.That(p.CheckOut("pilot_a", "host", Everyone), Is.Null);
        Assert.That(p.CheckOut("pilot_a", "guest", Everyone), Is.EqualTo("host"));
        Assert.That(p.BlockerFor("pilot_a", "guest", Everyone), Is.EqualTo("host"));
        Assert.That(p.BlockerFor("pilot_a", "host", Everyone), Is.Null);
    }

    [Test]
    public void CheckingInFreesTheMechWarrior()
    {
        var p = new PilotCheckouts();
        p.CheckOut("pilot_a", "host", Everyone);
        Assert.That(p.CheckIn("pilot_a", "guest"), Is.False, "only the holder checks in");
        Assert.That(p.CheckIn("pilot_a", "host"), Is.True);
        Assert.That(p.CheckOut("pilot_a", "guest", Everyone), Is.Null);
    }

    [Test]
    public void APlayerHoldsOneMechWarrior()
    {
        var p = new PilotCheckouts();
        p.CheckOut("pilot_a", "host", Everyone);
        p.CheckOut("pilot_b", "host", Everyone);
        Assert.That(p.HolderOf("pilot_a"), Is.Null);
        Assert.That(p.HolderOf("pilot_b"), Is.EqualTo("host"));
    }

    [Test]
    public void APlayerWhoLeftBlocksNobody()
    {
        var p = new PilotCheckouts();
        p.CheckOut("pilot_a", "guest", Everyone);
        Assert.That(p.CheckOut("pilot_a", "host", id => id == "host"), Is.Null);
    }

    [TestCase("v1;levelup;7;pilot%5Fa;3;1,1,1,1;x", "levelup", "pilot_a")]
    [TestCase("v1;dismiss;7;pilot_b", "dismiss", "pilot_b")]
    [TestCase("v1;customize;7;pilot_c;fl;a;b;c;d;e;f", "customize", "pilot_c")]
    public void ReadsWhichMechWarriorARequestIsAbout(string args, string op, string pilot)
    {
        Assert.That(CoopRules.TryReadPilotRequest(args, out string o, out string id), Is.True);
        Assert.That(o, Is.EqualTo(op));
        Assert.That(id, Is.EqualTo(pilot));
    }

    [TestCase("v1;hire;7;applicant;100")]
    [TestCase("v2;levelup;7;pilot_a")]
    [TestCase("v1;dismiss;7")]
    [TestCase(null)]
    public void IgnoresHiresAndMalformedRequests(string args) =>
        Assert.That(CoopRules.TryReadPilotRequest(args, out _, out _), Is.False);

    [Test]
    public void TheRefusalSaysWhoHasThem() =>
        Assert.That(CoopRules.PilotBusyText("Gun"), Does.StartWith("Gun is training this MechWarrior"));
}
