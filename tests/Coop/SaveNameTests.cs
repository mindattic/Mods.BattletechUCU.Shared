using System.Linq;
using System.Collections.Generic;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class SaveNameTests
{
    [TestCase("Manual: Panzyr", false, "Campaign Coop: Manual: Panzyr")]
    [TestCase("Auto: Arrival, Weldry", true, "Career Coop: Auto: Arrival, Weldry")]
    [TestCase("Campaign Coop: asdf", false, "Campaign Coop: asdf")]
    [TestCase("Campaign Coop: Campaign Coop: Campaign Coop: asdf", false, "Campaign Coop: asdf")]
    [TestCase("campaign coop:Career Coop:  COOP: asdf", false, "Campaign Coop: asdf")]
    [TestCase("Campaign Coop: asdf", true, "Career Coop: asdf")]
    [TestCase("COOP: Manual: Panzyr", false, "Campaign Coop: Manual: Panzyr")]
    [TestCase("  my run  ", true, "Career Coop: my run")]
    [TestCase("", false, "Campaign Coop:")]
    [TestCase(null, true, "Career Coop:")]
    public void PrefixedExactlyOnce(string name, bool career, string expected) => Assert.That(CoopRules.CoopSaveName(name, career), Is.EqualTo(expected));

    [Test] public void APrefixLaterInTheNameStays() =>
        Assert.That(CoopRules.CoopSaveName("Raid on Campaign Coop: base", false), Is.EqualTo("Campaign Coop: Raid on Campaign Coop: base"));

    [Test] public void SavingAgainChangesNothing()
    {
        string once = CoopRules.CoopSaveName("asdf", false);
        Assert.That(CoopRules.CoopSaveName(CoopRules.CoopSaveName(once, false), false), Is.EqualTo(once));
    }
}
