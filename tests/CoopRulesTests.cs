using System.Linq;
using System.Collections.Generic;
using Mods.BattletechUCU.MechCommander.Coop;
using Mods.BattletechUCU.MechCommander.Shared;
using NUnit.Framework;

public class GuestForSplitTests
{
    const string Sim = "SIMULATED-PLAYER-2";

    [Test] public void OneRealGuestIsUsed() => Assert.That(CoopRules.GuestForSplit(new[] { "friend" }, false, Sim), Is.EqualTo("friend"));
    [Test] public void RealGuestWinsOverTestMode() => Assert.That(CoopRules.GuestForSplit(new[] { "friend" }, true, Sim), Is.EqualTo("friend"));
    [Test] public void AloneNoSplit() => Assert.That(CoopRules.GuestForSplit(new string[0], false, Sim), Is.Null);
    [Test] public void AloneInTestModeUsesSimulatedGuest() => Assert.That(CoopRules.GuestForSplit(new string[0], true, Sim), Is.EqualTo(Sim));
    [Test] public void ThreePlayersLeftToUcu() => Assert.That(CoopRules.GuestForSplit(new[] { "a", "b" }, true, Sim), Is.Null);
    [Test] public void GuestWithoutIdIgnored() => Assert.That(CoopRules.GuestForSplit(new[] { "" }, false, Sim), Is.Null);
    [Test] public void NullListIsAlone() => Assert.That(CoopRules.GuestForSplit(null, false, Sim), Is.Null);
}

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

public class BattleSaveTests
{
    [TestCase(null, null, "c1", "host", true)]          // single-player battle save: no record
    [TestCase("c0", "host", "c1", "host", true)]        // record is for another battle
    [TestCase("c1", "friend", "c1", "host", true)]      // the guest loads their own save: they're the host now
    [TestCase("c1", "host", "c1", "host", false)]       // UCU's own record for this battle: keep it
    public void RecordWrittenWhenMissingOrForAnotherBattle(string recContract, string recHost, string contract, string host, bool expected) =>
        Assert.That(CoopRules.NeedsCoopRecord(recContract, recHost, contract, host), Is.EqualTo(expected));

    [Test]
    public void HostOwnsEveryMechUntilPlayer2Joins() =>
        Assert.That(CoopRules.HostOwnsAll("h", 2), Is.EqualTo(new[] { "h", "h", "h", "h" }));
    [TestCase(4, new[] { 2, 3 })]
    [TestCase(2, new[] { 2, 3 })]
    [TestCase(6, new[] { 2, 3, 4, 5 })]
    public void Player2TakesThirdMechOn(int slots, int[] expected) => Assert.That(CoopRules.GuestSlots(slots), Is.EqualTo(expected));
    [TestCase("friend", "host", null, 0, false, true)]     // first to join takes the seat
    [TestCase("friend", "host", "friend", 1, false, true)] // the same player again (reconnect)
    [TestCase("other", "host", "friend", 1, false, false)] // seat taken by someone connected
    [TestCase("other", "host", "friend", 0, false, true)]  // seat holder left: someone else may take it
    [TestCase("host", "host", null, 0, false, false)]      // never the host
    [TestCase("friend", "host", null, 0, true, false)]     // never a banned player
    [TestCase("", "host", null, 0, false, false)]
    public void WhoBecomesPlayer2(string player, string host, string current, int connected, bool banned, bool expected) =>
        Assert.That(CoopRules.CanTakePlayer2Seat(player, host, current, connected, banned), Is.EqualTo(expected));
}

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
        Assert.That(CoopRules.NextPlayer(1), Is.EqualTo(2));
        Assert.That(CoopRules.NextPlayer(2), Is.EqualTo(1));
        Assert.That(CoopRules.NextPlayer(CoopRules.NextPlayer(1)), Is.EqualTo(1));
    }
}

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

