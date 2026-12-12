using System.Collections.Generic;
using Mods.BattletechUCU.Coop;
using NUnit.Framework;

/// <summary>
/// Seats own their gear (SeatGear.EditBlocked) and everyone sees what is checked out (CheckOuts): the host assigns
/// players to seats, each seat's player changes their own Mechs and MechWarriors, and nobody overwrites another's work.
/// </summary>
public class CheckOutTests
{
    [TestCase(0, 2, true, ExpectedResult = false, Description = "unowned gear is open to all (check-outs still apply)")]
    [TestCase(3, 3, true, ExpectedResult = false, Description = "a seat's own player")]
    [TestCase(3, 2, true, ExpectedResult = true, Description = "another player, while the owner is here")]
    [TestCase(3, 1, true, ExpectedResult = true, Description = "the host too, while the owner is here")]
    [TestCase(3, 1, false, ExpectedResult = false, Description = "the host, when nobody sits in the seat")]
    [TestCase(3, 2, false, ExpectedResult = true, Description = "another player, even when the seat is empty")]
    [TestCase(1, 2, true, ExpectedResult = true, Description = "the host's own gear")]
    [TestCase(3, 0, true, ExpectedResult = true, Description = "a player without a seat")]
    public bool WhoMayChangeASeatsGear(int owner, int mine, bool ownerHere) => SeatGear.EditBlocked(owner, mine, ownerHere);

    [Test]
    public void TheListTravelsToTheGuests()
    {
        var list = new CheckOuts(new List<(bool, string, string)>
        {
            (false, "mech|with=odd chars", "765611980001"),
            (true, "pilot_sim_dekker", "HOST"),
            (false, "", "nobody"),
        });
        Assert.That(list.Items.Count, Is.EqualTo(2), "an item without an id is dropped");
        CheckOuts back = CheckOuts.Decode(list.Encode());
        Assert.That(back.HolderOf(false, "mech|with=odd chars"), Is.EqualTo("765611980001"));
        Assert.That(back.HolderOf(true, "pilot_sim_dekker"), Is.EqualTo("HOST"));
        Assert.That(back.HolderOf(false, "pilot_sim_dekker"), Is.Null, "Mechs and MechWarriors are separate");
        Assert.That(back.Encode(), Is.EqualTo(list.Encode()));
        Assert.That(CheckOuts.Decode("ccoop|gear|v1|m2=x"), Is.Null, "not the list");
        Assert.That(CheckOuts.Decode(new CheckOuts().Encode()).Items, Is.Empty);
    }

    [Test]
    public void APlayersCheckOutsAreMechsThenMechWarriors()
    {
        var list = new CheckOuts(new List<(bool, string, string)> { (true, "glitch", "p2"), (false, "atlas", "p2"), (false, "shadowhawk", "p3") });
        Assert.That(list.Of("p2"), Is.EqualTo(new List<(bool, string)> { (false, "atlas"), (true, "glitch") }));
        Assert.That(list.Of("p4"), Is.Empty);
    }

    [Test]
    public void ThePartyShowsWhatEachPlayerHasCheckedOut()
    {
        Assert.That(CoopRules.CheckedOutText(new[] { "Atlas AS7-D", null, "Glitch" }), Is.EqualTo("CHECKED OUT: Atlas AS7-D, Glitch"));
        Assert.That(CoopRules.CheckedOutText(new string[0]), Is.Null);
        var players = new List<(string, int, bool, bool, IList<int>)>
        {
            ("Ryan", 0, true, true, new List<int> { 0 }),
            ("Erin", 1, false, false, new List<int> { 1 }),
        };
        var rows = CoopRules.PlayersOverlayRows(players, new List<string> { null, "CHECKED OUT: Atlas" });
        Assert.That(rows.Count, Is.EqualTo(4), "heading, two players, one check-out line");
        Assert.That(rows[3].colour, Is.EqualTo(-1), "the check-out line has no badge");
        Assert.That(rows[3].text.Trim(), Is.EqualTo("CHECKED OUT: Atlas"));
        Assert.That(CoopRules.PlayersOverlayRows(players).Count, Is.EqualTo(3), "no list, no extra lines");
    }

    [Test]
    public void TheRefusalSaysWhoseItIsAndWhatTheHostCanDo()
    {
        string text = CoopRules.SeatOwnsText(3, "Erin", pilot: false);
        Assert.That(text, Does.Contain("Player 3 (Erin)"));
        Assert.That(text, Does.Contain("Mech"));
        Assert.That(text, Does.Contain("COOP > MECHS"));
        Assert.That(text, Does.Not.Contain("'Mech"));
        Assert.That(CoopRules.SeatOwnsText(2, null, pilot: true), Does.StartWith("This MechWarrior belongs to Player 2,"));
    }
}


/// <summary>WHO PILOTS WHAT (owner, 2026-12-11): one short button per Mech, the host clicks through the players.</summary>
public class WhoPilotsWhatTests
{
    [TestCase(0, ExpectedResult = "NOBODY")]
    [TestCase(1, ExpectedResult = "P1")]
    [TestCase(4, ExpectedResult = "P4")]
    [TestCase(5, ExpectedResult = "NOBODY")]
    public string Label(int seat) => Mods.BattletechUCU.Coop.CoopRules.OwnerLabel(seat);

    [Test]
    public void ClicksGoRoundAllPlayersAndNobody()
    {
        var seen = new System.Collections.Generic.List<int>();
        int s = 0;
        for (int i = 0; i < 5; i++) { s = Mods.BattletechUCU.Coop.CoopRules.NextOwner(s); seen.Add(s); }
        Assert.That(seen, Is.EqualTo(new[] { 1, 2, 3, 4, 0 }));
    }

    [Test]
    public void WhatAPlayerHas()
    {
        Assert.That(Mods.BattletechUCU.Coop.CoopRules.OwnsText(0, 0), Is.EqualTo("nothing yet"));
        Assert.That(Mods.BattletechUCU.Coop.CoopRules.OwnsText(1, 2), Is.EqualTo("1 Mech, 2 MechWarriors"));
    }
}
