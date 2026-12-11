using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

/// <summary>NewPlayersSpectate: a new player has no Mechs until the host gives them one.</summary>
[NonParallelizable]
public class SpectatorTests
{
    [SetUp] public void Spectate() => LanceSplit.UseDefaults(true);
    [TearDown] public void Classic() => LanceSplit.UseDefaults(false);

    [Test]
    public void TheHostStartsWithEveryMech()
    {
        for (int slot = 0; slot < 12; slot++)
            Assert.That(LanceSplit.OwnerOf(slot, slotHasMech: true, guestConnected: true), Is.EqualTo(SlotOwner.Host));
        Assert.That(LanceSplit.GuestSpectates(4), Is.True);
    }

    [Test]
    public void AJoiningPlayerGetsNoSlotsInBattle() =>
        Assert.That(CoopRules.GuestSlots(4), Is.Empty);

    [Test]
    public void GivingOneMechEndsSpectating()
    {
        LanceSplit.TogglePlanned(3);
        Assert.That(LanceSplit.GuestSpectates(4), Is.False);
        Assert.That(CoopRules.GuestSlots(4), Is.EqualTo(new[] { 3 }));
        Assert.That(CoopRules.ConnectedText("Gun", false), Does.Contain("Player 2: 4"));
    }

    [Test]
    public void TheTextsSayTheyAreSpectating()
    {
        Assert.That(CoopRules.ConnectedText("Gun", true), Does.Contain("spectate"));
        Assert.That(CoopRules.JoinableLine(), Does.Contain("spectate"));
        Assert.That(CoopRules.HelpText(1, false), Does.Contain("spectates"));
        Assert.That(CoopRules.HelpText(0, false), Does.Contain("spectates"));
    }

    [Test]
    public void ThePlanTheGuestReceivesKeepsSpectating()
    {
        LanceSplit.SetPlan(null);
        Assert.That(LanceSplit.Plan, Has.All.EqualTo(SlotOwner.Host));
    }

    [Test]
    public void TheClassicSplitIsStillThereWhenTurnedOff()
    {
        LanceSplit.UseDefaults(false);
        Assert.That(CoopRules.GuestSlots(4), Is.EqualTo(new[] { 2, 3 }));
    }
}
