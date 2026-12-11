using System.Linq;
using System.Collections.Generic;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class ApplySplitTests
{
    [Test]
    public void EmptyOwnersBecomeHostHostGuestGuest()
    {
        var owners = new List<string>();
        var unready = CoopRules.ApplySplit(owners, 4, "friend");
        Assert.That(owners, Is.EqualTo(new[] { "", "", "friend", "friend" }));
        Assert.That(unready, Is.Not.Empty);
    }

    [Test]
    public void HostReassignmentIsUndone()
    {
        // The host gave slot 1 to the friend and slot 3 back to themselves on the lance screen.
        var owners = new List<string> { "friend", "", "", "friend" };
        var unready = CoopRules.ApplySplit(owners, 4, "friend");
        Assert.That(owners, Is.EqualTo(new[] { "", "", "friend", "friend" }));
        Assert.That(unready, Does.Contain("friend")); // the friend's "ready" is taken back, as UCU does on an owner change
    }

    [Test]
    public void AlreadyCorrectChangesNothing()
    {
        var owners = new List<string> { "", "", "friend", "friend" };
        Assert.That(CoopRules.ApplySplit(owners, 4, "friend"), Is.Empty);
        Assert.That(owners, Is.EqualTo(new[] { "", "", "friend", "friend" }));
    }

    [Test]
    public void AtLeastFourSlotsEvenWhenTheScreenReportsFewer()
    {
        var owners = new List<string>();
        CoopRules.ApplySplit(owners, 2, "friend");
        Assert.That(owners.Count, Is.EqualTo(4));
        Assert.That(owners[3], Is.EqualTo("friend"));
    }

    [Test]
    public void BiggerLanceGivesTheGuestEverythingFromSlotThree()
    {
        var owners = new List<string>();
        CoopRules.ApplySplit(owners, 6, "friend");
        Assert.That(owners, Is.EqualTo(new[] { "", "", "friend", "friend", "friend", "friend" }));
    }

    [Test]
    public void ADifferentFriendTakesOverSlotsThreeAndFour()
    {
        var owners = new List<string> { "", "", "old", "old" };
        var unready = CoopRules.ApplySplit(owners, 4, "new");
        Assert.That(owners, Is.EqualTo(new[] { "", "", "new", "new" }));
        Assert.That(unready, Does.Contain("old"));
        Assert.That(unready, Does.Contain("new"));
    }

    [Test]
    public void NoGuestChangesNothing()
    {
        var owners = new List<string> { "x" };
        Assert.That(CoopRules.ApplySplit(owners, 4, (string)null), Is.Empty);
        Assert.That(owners, Is.EqualTo(new[] { "x" }));
    }
}
