using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

/// <summary>The guest's ship requests (spending, alliances, heraldry) as UCU's request channel carries them.</summary>
public class ShipRequestTests
{
    [Test]
    public void RoundTripsAwkwardText()
    {
        string args = CoopRules.EncodeShipRequest("heraldry", "Wolf's Dragoons | 3;rd", "crest_01", "", "c2", "c3");
        Assert.That(args, Does.Not.Contain("|"), "UCU splits its payload on '|'");
        Assert.That(CoopRules.TryDecodeShipRequest(args, out string op, out string[] f), Is.True);
        Assert.That(op, Is.EqualTo("heraldry"));
        Assert.That(f, Is.EqualTo(new[] { "Wolf's Dragoons | 3;rd", "crest_01", "", "c2", "c3" }));
    }

    [Test]
    public void OpWithoutFields()
    {
        Assert.That(CoopRules.TryDecodeShipRequest(CoopRules.EncodeShipRequest("expenditure"), out string op, out string[] f), Is.True);
        Assert.That(op, Is.EqualTo("expenditure"));
        Assert.That(f, Is.Empty);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(";x")]
    public void BadTextIsRefused(string args) => Assert.That(CoopRules.TryDecodeShipRequest(args, out _, out _), Is.False);

    [Test] public void NeedsFullControl() => Assert.That(CoopRules.MayUseShipRequests(0x1 | 0x4 | 0x100), Is.False);
    [Test] public void FullControlMayRequest() => Assert.That(CoopRules.MayUseShipRequests(CoopRules.GuestShipGrant), Is.True);
}
