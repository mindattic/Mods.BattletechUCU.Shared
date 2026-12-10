using System.Linq;
using Mods.BattletechUCU.MechCommander.Coop;
using Mods.BattletechUCU.MechCommander.Shared;
using NUnit.Framework;

/// <summary>v6: popups the same size, partner-change notices.</summary>
/// <summary>Merged from v6: notices of what another player changed on the ship, crew chats for the guests.</summary>
public class V6Tests
{
    static CoopRules.ShipState State() => new CoopRules.ShipState();

    [Test]
    public void ChangesAreDescribed()
    {
        var a = State();
        a.Mechs["m1"] = ("Blackjack", "AC5@LA");
        a.Mechs["m2"] = ("Spider", "ML@CT");
        a.Pilots["p1"] = ("Medusa", "3/3/3/3");
        a.Pilots["p2"] = ("Glitch", "4/4/4/4");
        var b = State();
        b.Mechs["m1"] = ("Blackjack", "AC5@LA,ML@RA");
        b.Mechs["m3"] = ("Griffin", "LRM@LT");
        b.Pilots["p1"] = ("Medusa", "4/3/3/3");
        b.Pilots["p3"] = ("Behemoth", "2/2/2/2");
        var lines = CoopRules.DescribeChanges(a, b, "Gun");
        Assert.That(lines, Does.Contain("Gun refit Blackjack."));
        Assert.That(lines, Does.Contain("Gun added Griffin to the Mech bay."));
        Assert.That(lines, Does.Contain("Gun removed Spider from the Mech bay."));
        Assert.That(lines, Does.Contain("Gun trained Medusa."));
        Assert.That(lines, Does.Contain("Gun hired Behemoth."));
        Assert.That(lines, Does.Contain("Gun dismissed Glitch."));
    }

    [Test]
    public void StorageChangesAreNamedUnlessARefitMovedThem()
    {
        var a = State(); a.Items["Laser MediumLaser"] = 2;
        var b = State(); b.Items["Laser MediumLaser"] = 1; b.Items["Ballistic AC5"] = 1;
        var lines = CoopRules.DescribeChanges(a, b, "Gun");
        Assert.That(lines, Does.Contain("Gun added to storage: 1x Ballistic AC5."));
        Assert.That(lines, Does.Contain("Gun took from storage: 1x Laser MediumLaser."));
        a.Mechs["m"] = ("X", "1"); b.Mechs["m"] = ("X", "2");
        Assert.That(CoopRules.DescribeChanges(a, b, "Gun"), Is.EqualTo(new[] { "Gun refit X." }));
    }

    [Test]
    public void NoChangeNoLines() => Assert.That(CoopRules.DescribeChanges(State(), State(), "Gun"), Is.Empty);

    [TestCase(true, 1, -1, "Gun")]   // host: the guest just asked: it was them
    [TestCase(true, 9, -1, null)]    // host: no recent request: the host did it (not told to themselves)
    [TestCase(true, -1, -1, null)]
    [TestCase(false, -1, 1, null)]   // guest: they just asked: it was them
    [TestCase(false, -1, 9, "Gun")]  // guest: otherwise the host did it
    [TestCase(false, -1, -1, "Gun")]
    public void WhoChangedIt(bool isHost, double partner, double own, string expected) =>
        Assert.That(CoopRules.ChangedBy(isHost, partner, own, "Gun"), Is.EqualTo(expected));

    [TestCase(true, true)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    public void CrewChatsReachTheGuests(bool isGroup, bool setting) =>
        Assert.That(CoopRules.MirrorAsStory(isGroup, setting), Is.EqualTo(isGroup || setting));
}
