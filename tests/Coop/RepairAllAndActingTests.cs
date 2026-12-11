using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

/// <summary>CHEATS > REPAIR ALL on the ship, and acting as the impersonated Player 2 on the ship.</summary>
public class RepairAllAndActingTests
{
    [Test]
    public void ShipCheatsOfferRepairAll()
    {
        Assert.That(CoopRules.ShipCheatsText(true, false), Does.Contain("REPAIR ALL").And.Contain("In battle"));
        Assert.That(CoopRules.ShipCheatsText(true, true), Does.Contain("host's game"));
        Assert.That(CoopRules.ShipCheatsText(false, true), Does.Contain("full control"));
    }

    [Test]
    public void RepairedCount()
    {
        Assert.That(CoopRules.RepairedText(1), Is.EqualTo("1 Mech repaired."));
        Assert.That(CoopRules.RepairedText(6), Is.EqualTo("6 Mechs repaired."));
    }

    [Test]
    public void ActingAsNamesThePlayer()
    {
        Assert.That(CoopRules.ActingAsText(1), Does.Contain("Player 1"));
        Assert.That(CoopRules.ActingAsText(2), Does.Contain("Player 2 (impersonated)"));
    }
}
