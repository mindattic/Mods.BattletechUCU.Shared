using System.Linq;
using Mods.BattletechUCU.Coop;
using NUnit.Framework;

/// <summary>SeatGear: a seat owns bay Mechs and MechWarriors, and the lance follows them. The tag form (Tags/ReadTags) is no longer written to saves.</summary>
public class SeatGearTests
{
    [Test]
    public void GiveAndTakeBack()
    {
        var g = new SeatGear();
        Assert.That(g.Give(false, "mech-a", 2), Is.True);
        Assert.That(g.Give(false, "mech-a", 2), Is.False, "no change");
        Assert.That(g.SeatOf(false, "mech-a"), Is.EqualTo(2));
        Assert.That(g.SeatOf(true, "mech-a"), Is.EqualTo(0), "Mechs and MechWarriors are separate books");
        Assert.That(g.Give(false, "mech-a", 0), Is.True);
        Assert.That(g.SeatOf(false, "mech-a"), Is.EqualTo(0));
        Assert.That(g.Give(false, "mech-a", 5), Is.False, "only seats 0-4");
        Assert.That(g.IsEmpty, Is.True);
    }

    [Test]
    public void TheSlotFollowsTheMechThenTheMechWarriorThenThePlan()
    {
        var g = new SeatGear();
        g.Give(false, "atlas", 3);
        g.Give(true, "pilot_dekker", 2);
        Assert.That(g.SlotSeat("atlas", "pilot_dekker", 1), Is.EqualTo(3), "the Mech's seat wins");
        Assert.That(g.SlotSeat("hunchback", "pilot_dekker", 1), Is.EqualTo(2), "then the MechWarrior's");
        Assert.That(g.SlotSeat("hunchback", "pilot_glitch", 4), Is.EqualTo(4), "else the plan");
        Assert.That(g.SlotSeat(null, null, 1), Is.EqualTo(1));
    }

    [TestCase(true, 1, 3, 2, ExpectedResult = true, Description = "the host moves anything")]
    [TestCase(false, 2, 0, 2, ExpectedResult = true, Description = "a player takes an unowned one for their seat")]
    [TestCase(false, 2, 2, 0, ExpectedResult = true, Description = "a player gives back their own")]
    [TestCase(false, 2, 0, 3, ExpectedResult = false, Description = "not for another seat")]
    [TestCase(false, 2, 3, 2, ExpectedResult = false, Description = "not from another seat")]
    [TestCase(false, 2, 3, 0, ExpectedResult = false, Description = "not give back someone else's")]
    [TestCase(false, 0, 0, 0, ExpectedResult = false, Description = "no seat, no gear")]
    [TestCase(true, 1, 0, 7, ExpectedResult = false, Description = "only seats 0-4")]
    public bool WhoMayGive(bool host, int mine, int current, int wanted) => SeatGear.MayGive(host, mine, current, wanted);

    [Test]
    public void TheSaveCarriesItAsCompanyTags()
    {
        var g = new SeatGear();
        g.Give(false, "9f1c-guid_with_underscores", 4);
        g.Give(true, "pilot_sim_starter_dekker", 2);
        var tags = g.Tags();
        Assert.That(tags, Is.EqualTo(new[] { "BattletechUCU_gear_m4_9f1c-guid_with_underscores", "BattletechUCU_gear_p2_pilot_sim_starter_dekker" }));

        var loaded = new SeatGear();
        loaded.ReadTags(tags.Concat(new[] { "story_flag", "BattletechUCU_plan_HG34", "BattletechUCU_gear_x9_bad", "BattletechUCU_gear_m7_bad" }));
        Assert.That(loaded.Tags(), Is.EqualTo(tags), "other tags and malformed ones are ignored");
        Assert.That(SeatGear.IsTag(tags[0]) && !SeatGear.IsTag("BattletechUCU_plan_HG34"), Is.True);
    }

    [Test]
    public void GuestsGetTheWholeBookInOneMessage()
    {
        var g = new SeatGear();
        g.Give(false, "atlas", 3);
        g.Give(true, "pilot_dekker", 2);
        string wire = g.Encode();
        Assert.That(wire, Does.StartWith(CoopRules.SyncPrefix + "gear|v1|"));
        var copy = new SeatGear();
        copy.Replace(SeatGear.Decode(wire));
        Assert.That(copy.Tags(), Is.EqualTo(g.Tags()));
        Assert.That(SeatGear.Decode(CoopRules.SyncPrefix + "plan|v1|HGHH"), Is.Null);
        Assert.That(SeatGear.Decode(new SeatGear().Encode()), Is.Empty, "an empty book is a message too, so a guest's old book is cleared");
    }

    [Test]
    public void SoldMechsAndDismissedMechWarriorsAreForgotten()
    {
        var g = new SeatGear();
        g.Give(false, "kept", 2);
        g.Give(false, "sold", 2);
        g.Give(true, "dismissed", 3);
        Assert.That(g.Prune(id => id == "kept", id => false), Is.True);
        Assert.That(g.Tags(), Is.EqualTo(new[] { "BattletechUCU_gear_m2_kept" }));
        Assert.That(g.Prune(id => true, id => true), Is.False);
    }

    [Test]
    public void TheSeatsPageCountsIt()
    {
        Assert.That(CoopRules.SeatGearText(0, 0), Is.EqualTo(""));
        Assert.That(CoopRules.SeatGearText(1, 0), Is.EqualTo("; owns 1 Mech"));
        Assert.That(CoopRules.SeatGearText(2, 1), Is.EqualTo("; owns 2 Mechs, 1 MechWarrior"));
    }
}
