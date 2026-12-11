using System.Linq;
using System.Collections.Generic;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class RewriteOwnersByRoleTests
{
    [Test]
    public void SaveWithSwappedOwnersLoadsAsHostHostGuestGuest()
    {
        var owners = new List<string> { "friend", "host", "host", "friend" };
        Assert.That(CoopRules.RewriteOwnersByRole(owners, new[] { "friend", "host" }, "host"), Is.True);
        Assert.That(owners, Is.EqualTo(new[] { "host", "host", "friend", "friend" }));
    }

    [Test]
    public void ThreeMechLanceGivesTheGuestTheThird()
    {
        var owners = new List<string> { "host", "host", "host" };
        Assert.That(CoopRules.RewriteOwnersByRole(owners, new[] { "host", "friend" }, "host"), Is.True);
        Assert.That(owners, Is.EqualTo(new[] { "host", "host", "friend" }));
    }

    [Test]
    public void TwoGuestsAreLeftAsSaved()
    {
        var owners = new List<string> { "host", "a", "b", "a" };
        Assert.That(CoopRules.RewriteOwnersByRole(owners, new[] { "host", "a", "b" }, "host"), Is.False);
        Assert.That(owners, Is.EqualTo(new[] { "host", "a", "b", "a" }));
    }

    [Test]
    public void NoGuestOnTheRosterIsLeftAsSaved()
    {
        var owners = new List<string> { "host", "host" };
        Assert.That(CoopRules.RewriteOwnersByRole(owners, new[] { "host" }, "host"), Is.False);
    }

    [Test]
    public void MissingDataIsLeftAlone()
    {
        Assert.That(CoopRules.RewriteOwnersByRole(null, new[] { "host", "f" }, "host"), Is.False);
        Assert.That(CoopRules.RewriteOwnersByRole(new List<string>(), null, "host"), Is.False);
        Assert.That(CoopRules.RewriteOwnersByRole(new List<string> { "a" }, new[] { "a", "b" }, ""), Is.False);
    }
}
