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
    [TestCase("friend", "host", false, false, 0, true)]  // first to join
    [TestCase("friend", "host", false, false, 2, true)]  // a third player joins a battle that started with one friend
    [TestCase("fourth", "host", false, false, 3, false)] // four players already
    [TestCase("friend", "host", false, true, 3, true)]   // someone already in the battle rejoins
    [TestCase("host", "host", false, false, 0, false)]   // never the host
    [TestCase("friend", "host", true, false, 0, false)]  // never a banned player
    [TestCase("", "host", false, false, 0, false)]
    public void WhoMayJoinABattle(string player, string host, bool banned, bool already, int connected, bool expected) =>
        Assert.That(CoopRules.CanJoinBattle(player, host, banned, already, connected), Is.EqualTo(expected));
}
