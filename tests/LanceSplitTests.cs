using System.Linq;
using Mods.BattletechUCU.MechCommander.Coop;
using Mods.BattletechUCU.MechCommander.Shared;
using NUnit.Framework;

public class LanceSplitTests
{
    [TestCase(0, SlotOwner.Host)]
    [TestCase(1, SlotOwner.Host)]
    [TestCase(2, SlotOwner.Guest)]
    [TestCase(3, SlotOwner.Guest)]
    public void TwoPlayersFullLance(int slot, SlotOwner expected) =>
        Assert.That(LanceSplit.OwnerOf(slot, slotHasMech: true, guestConnected: true), Is.EqualTo(expected));
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void HostAloneControlsEverySlot(int slot) =>
        Assert.That(LanceSplit.OwnerOf(slot, slotHasMech: true, guestConnected: false), Is.EqualTo(SlotOwner.Host));

    [Test]
    public void EmptySlotIsNobodys()
    {
        Assert.That(LanceSplit.OwnerOf(2, slotHasMech: false, guestConnected: true), Is.EqualTo(SlotOwner.None));
        Assert.That(LanceSplit.OwnerOf(0, slotHasMech: false, guestConnected: false), Is.EqualTo(SlotOwner.None));
    }

    [Test]
    public void ThreeMechLanceGivesGuestOnlySlotThree()
    {
        bool[] hasMech = { true, true, true, false };
        var owners = new SlotOwner[4];
        for (int i = 0; i < 4; i++) owners[i] = LanceSplit.OwnerOf(i, hasMech[i], guestConnected: true);
        Assert.That(owners, Is.EqualTo(new[] { SlotOwner.Host, SlotOwner.Host, SlotOwner.Guest, SlotOwner.None }));
    }

    [Test]
    public void NegativeSlotIsNobodys() =>
        Assert.That(LanceSplit.OwnerOf(-1, slotHasMech: true, guestConnected: true), Is.EqualTo(SlotOwner.None));
    [TestCase(0, 600, true)]
    [TestCase(179, 600, true)]
    [TestCase(599.9, 600, true)]
    [TestCase(600, 600, false)]
    [TestCase(100000, 0, true)]
    [TestCase(100000, -1, true)]
    public void GuestWait(double waited, int limit, bool keepWaiting) =>
        Assert.That(LanceSplit.KeepWaitingForGuest(waited, limit), Is.EqualTo(keepWaiting));
}
