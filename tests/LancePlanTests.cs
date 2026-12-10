using System.Collections.Generic;
using Mods.BattletechUCU.MechCommander.Coop;
using Mods.BattletechUCU.MechCommander.Shared;
using NUnit.Framework;

/// <summary>v3: the host's lance plan (Esc > COOPERATIVE > ASSIGN MECHS on the ship) and what follows it.</summary>
[TestFixture, NonParallelizable]
public class LancePlanTests
{
    [SetUp, TearDown]
    public void DefaultPlan() => LanceSplit.SetPlan(null);

    [Test]
    public void DefaultIsHostOneTwoGuestThreeFour()
    {
        Assert.That(CoopRules.SlotsText(SlotOwner.Host), Is.EqualTo("1-2"));
        Assert.That(CoopRules.SlotsText(SlotOwner.Guest), Is.EqualTo("3-4"));
    }

    [Test]
    public void ToggleGivesTheSlotToTheOtherPlayer()
    {
        Assert.That(LanceSplit.TogglePlanned(1), Is.EqualTo(SlotOwner.Guest));
        Assert.That(LanceSplit.OwnerOf(1, slotHasMech: true, guestConnected: true), Is.EqualTo(SlotOwner.Guest));
        Assert.That(CoopRules.SlotsText(SlotOwner.Host), Is.EqualTo("1"));
        Assert.That(CoopRules.SlotsText(SlotOwner.Guest), Is.EqualTo("2-4"));
        Assert.That(LanceSplit.TogglePlanned(1), Is.EqualTo(SlotOwner.Host));
        Assert.That(CoopRules.SlotsText(SlotOwner.Host), Is.EqualTo("1-2"));
    }

    [Test]
    public void SplitTextWithGaps()
    {
        LanceSplit.TogglePlanned(1); // host 1, guest 2
        LanceSplit.TogglePlanned(2); // host 3
        Assert.That(CoopRules.SlotsText(SlotOwner.Host), Is.EqualTo("1, 3"));
        Assert.That(CoopRules.SlotsText(SlotOwner.Guest), Is.EqualTo("2, 4"));
    }

    [Test]
    public void EverythingToOnePlayer()
    {
        for (int i = 0; i < 2; i++) LanceSplit.TogglePlanned(i);
        Assert.That(CoopRules.SlotsText(SlotOwner.Host), Is.EqualTo("none"));
        Assert.That(CoopRules.SlotsText(SlotOwner.Guest), Is.EqualTo("1-4"));
    }

    [Test]
    public void HostAloneStillControlsEverything()
    {
        LanceSplit.TogglePlanned(0);
        Assert.That(LanceSplit.OwnerOf(0, slotHasMech: true, guestConnected: false), Is.EqualTo(SlotOwner.Host));
    }

    [Test]
    public void OutOfRangeTogglesAreIgnored()
    {
        Assert.That(LanceSplit.TogglePlanned(-1), Is.EqualTo(SlotOwner.None));
        Assert.That(LanceSplit.TogglePlanned(LanceSplit.PlanSlots), Is.EqualTo(SlotOwner.None));
        Assert.That(LanceSplit.Planned(20), Is.EqualTo(SlotOwner.Guest));
    }

    [Test]
    public void PlanIsACopy()
    {
        SlotOwner[] plan = LanceSplit.Plan;
        plan[0] = SlotOwner.Guest;
        Assert.That(LanceSplit.Planned(0), Is.EqualTo(SlotOwner.Host));
    }

    [Test]
    public void UcuSlotOwnersFollowThePlan()
    {
        LanceSplit.TogglePlanned(1);
        LanceSplit.TogglePlanned(3);
        var owners = new List<string> { "", "", "G", "G" };
        List<string> unready = CoopRules.ApplySplit(owners, 4, "G");
        Assert.That(owners, Is.EqualTo(new[] { "", "G", "G", "" }));
        Assert.That(unready, Is.Not.Empty);
    }

    [Test]
    public void SoloTestFollowsThePlan()
    {
        LanceSplit.TogglePlanned(0);
        Assert.That(CoopRules.PretendPlayerOf(0), Is.EqualTo(2));
        Assert.That(CoopRules.PretendPlayerOf(1), Is.EqualTo(1));
    }

    [Test]
    public void BattleSaveReloadFollowsThePlan()
    {
        LanceSplit.TogglePlanned(2);
        var owners = new List<string> { "H", "H", "G", "G" };
        Assert.That(CoopRules.RewriteOwnersByRole(owners, new[] { "H", "G" }, "H"), Is.True);
        Assert.That(owners, Is.EqualTo(new[] { "H", "H", "H", "G" }));
    }

    [Test]
    public void PlanRoundTripsOverTheWire()
    {
        LanceSplit.TogglePlanned(0);
        LanceSplit.TogglePlanned(3);
        string payload = CoopRules.EncodePlan(LanceSplit.Plan);
        Assert.That(payload, Does.StartWith(CoopRules.SyncPrefix));
        Assert.That(payload, Is.EqualTo("ccoop|plan|v1|GHGHGGGG"));
        LanceSplit.SetPlan(null);
        LanceSplit.SetPlan(CoopRules.DecodePlan(payload));
        Assert.That(CoopRules.SlotsText(SlotOwner.Host), Is.EqualTo("2, 4"));
    }

    [Test]
    public void OtherMessagesAreNotPlans()
    {
        Assert.That(CoopRules.DecodePlan("ccoop|colours|v1|a:1"), Is.Null);
        Assert.That(CoopRules.DecodePlan(null), Is.Null);
        Assert.That(CoopRules.DecodeColours(CoopRules.EncodePlan(LanceSplit.Plan)), Is.Null);
        Assert.That(CoopRules.DecodeHello(CoopRules.EncodePlan(LanceSplit.Plan)), Is.Null);
    }

    [Test]
    public void ShortOrBadPlanKeepsTheDefaultsForTheRest()
    {
        SlotOwner[] plan = CoopRules.DecodePlan("ccoop|plan|v1|GX");
        Assert.That(plan[0], Is.EqualTo(SlotOwner.Guest));
        Assert.That(plan[1], Is.EqualTo(SlotOwner.Host));
        Assert.That(plan[2], Is.EqualTo(SlotOwner.Guest));
    }

    [Test]
    public void PlanButtonShowsColourSlotAndPilot()
    {
        string label = CoopRules.PlanButton(0, "Gideonkain", 1);
        Assert.That(label, Does.StartWith(CoopRules.ColourBox(1)));
        Assert.That(label, Does.EndWith("1 GIDEONKAIN"));
        Assert.That(CoopRules.PlanButton(2, null, 0), Does.EndWith(" 3"));
    }

    [Test]
    public void HelpTextFollowsThePlan()
    {
        LanceSplit.TogglePlanned(1);
        string help = CoopRules.HelpText(1, false);
        Assert.That(help, Does.Contain("Player 1 has Mechs 1; Player 2 has Mechs 2-4"));
    }
}
