using System.Linq;
using System.Collections.Generic;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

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
