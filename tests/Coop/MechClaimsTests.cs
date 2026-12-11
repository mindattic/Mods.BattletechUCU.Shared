using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

/// <summary>One editor per Mech on the ship: the first player to refit or repair a Mech keeps it while they're here.</summary>
public class MechClaimsTests
{
    static readonly Func<string, bool> Everyone = _ => true;
    static readonly Func<string, bool> GuestLeft = id => id == "host";

    [Test]
    public void UnclaimedMechIsFreeForBoth()
    {
        var c = new MechClaims();
        Assert.That(c.BlockerFor("mech", "host", Everyone), Is.Null);
        Assert.That(c.BlockerFor("mech", "guest", Everyone), Is.Null);
    }

    [Test]
    public void FirstEditorBlocksTheOther()
    {
        var c = new MechClaims();
        Assert.That(c.Claim("mech", "guest", Everyone), Is.True);
        Assert.That(c.BlockerFor("mech", "host", Everyone), Is.EqualTo("guest"));
        Assert.That(c.BlockerFor("mech", "guest", Everyone), Is.Null, "the claimant keeps editing");
    }

    [Test]
    public void SecondPlayerCannotTakeAClaim()
    {
        var c = new MechClaims();
        c.Claim("mech", "host", Everyone);
        Assert.That(c.Claim("mech", "guest", Everyone), Is.False);
        Assert.That(c.ClaimantOf("mech"), Is.EqualTo("host"));
    }

    [Test]
    public void OtherMechsStayFree()
    {
        var c = new MechClaims();
        c.Claim("mech-a", "guest", Everyone);
        Assert.That(c.BlockerFor("mech-b", "host", Everyone), Is.Null);
    }

    [Test]
    public void ClaimOfAPlayerWhoLeftDoesNotBlock()
    {
        var c = new MechClaims();
        c.Claim("mech", "guest", Everyone);
        Assert.That(c.BlockerFor("mech", "host", GuestLeft), Is.Null);
        Assert.That(c.Claim("mech", "host", GuestLeft), Is.True, "the host takes it over");
        Assert.That(c.ClaimantOf("mech"), Is.EqualTo("host"));
    }

    [Test]
    public void ClearFreesEverything()
    {
        var c = new MechClaims();
        c.Claim("mech", "guest", Everyone);
        c.Clear();
        Assert.That(c.Count, Is.EqualTo(0));
        Assert.That(c.BlockerFor("mech", "host", Everyone), Is.Null);
    }

    [Test]
    public void EmptyIdsAreIgnored()
    {
        var c = new MechClaims();
        Assert.That(c.Claim("", "guest", Everyone), Is.False);
        Assert.That(c.Claim("mech", null, Everyone), Is.False);
        Assert.That(c.Count, Is.EqualTo(0));
    }

    [Test]
    public void ClaimedTextNamesThePlayer() =>
        Assert.That(CoopRules.ClaimedText("Gideonkain"), Is.EqualTo("Gideonkain has already worked on this Mech, so only they can change it."));

    [Test]
    public void ClaimedTextSaysWhenItEnds() =>
        Assert.That(CoopRules.ClaimedText("Gideonkain", untilNextContract: true), Does.EndWith("until the next contract."));
}
