using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;
using Row = Mods.BattletechUCU.Coop.CoopRules.RosterRow;

/// <summary>Colour boxes, lance rows and who a clicked Mech goes to.</summary>
public class CoopMenuRowsTests
{
    [Test] public void FourPlayersFourColours() =>
        Assert.That(Enumerable.Range(0, 4).Select(i => CoopRules.ColourNames[CoopRules.DefaultColour(i)]), Is.EqualTo(new[] { "Blue", "Orange", "Red", "Green" }));

    [Test] public void BlueIs409FFF() => Assert.That(CoopRules.Rgb(0).Select(c => (int)Math.Round(c * 255)), Is.EqualTo(new[] { 0x40, 0x9F, 0xFF }));
    [Test] public void OrangeIsFF9F40() => Assert.That(CoopRules.Rgb(1).Select(c => (int)Math.Round(c * 255)), Is.EqualTo(new[] { 0xFF, 0x9F, 0x40 }));

    /// <summary>Every colour is in the style of the first two (owner, 2026-12-11): each channel 40, 9F or FF, one channel full.</summary>
    [Test] public void OnePaletteOneStyle()
    {
        foreach (string h in CoopRules.ColourHex)
        {
            var ch = new[] { h.Substring(0, 2), h.Substring(2, 2), h.Substring(4, 2) };
            Assert.That(ch.All(c => c == "40" || c == "9F" || c == "FF"), h);
            Assert.That(ch, Does.Contain("FF"), h);
        }
    }

    [Test] public void RedIsFF4040AndGreenIs40FF40()
    {
        Assert.That(CoopRules.ColourHex[CoopRules.DefaultColour(2)], Is.EqualTo("FF4040"));
        Assert.That(CoopRules.ColourHex[CoopRules.DefaultColour(3)], Is.EqualTo("40FF40"));
    }

    [Test] public void ASeatKeepsItsPickAndNeverTakesAnothersColour()
    {
        var picked = new Dictionary<string, int> { ["P3"] = 6 };
        Assert.That(CoopRules.SeatColour(picked, 3), Is.EqualTo(6), "P3 picked purple");
        Assert.That(CoopRules.SeatColour(picked, 2), Is.EqualTo(1), "P2 keeps orange");
        var others = CoopRules.OtherSeatColours(picked, 1);
        Assert.That(others, Is.EquivalentTo(new[] { 1, 6, 3 }));
        int next = CoopRules.NextColour(CoopRules.SeatColour(picked, 1), others);
        Assert.That(others, Does.Not.Contain(next));
        Assert.That(next, Is.EqualTo(2), "blue's next free colour is red (orange is P2's)");
    }

    [Test] public void EveryColourHasANameAndValidHex()
    {
        Assert.That(CoopRules.ColourHex.Length, Is.EqualTo(10));
        Assert.That(CoopRules.ColourNames.Length, Is.EqualTo(CoopRules.ColourHex.Length));
        Assert.That(CoopRules.ColourHex.All(h => h.Length == 6 && h.All(Uri.IsHexDigit)));
        Assert.That(CoopRules.ColourHex.Distinct().Count(), Is.EqualTo(CoopRules.ColourHex.Length));
    }
    [Test] public void DefaultColourWraps() => Assert.That(CoopRules.DefaultColour(CoopRules.ColourHex.Length + 1), Is.EqualTo(1));
    [Test] public void NegativeIndexIsStillAColour() => Assert.That(CoopRules.DefaultColour(-1), Is.InRange(0, CoopRules.ColourHex.Length - 1));

    [Test] public void TheBoxIsASolidSquareInTheColour() =>
        Assert.That(CoopRules.ColourBox(1), Is.EqualTo("<size=55%><mark=#FF9F40FF><color=#FF9F40>MM</color></mark></size>"));

    [Test]
    public void APlayerRowShowsBoxNameHostAndMechs()
    {
        string row = CoopRules.PlayerRow("Gideonkain", 0, true, new[] { 0, 1 });
        Assert.That(row, Does.StartWith(CoopRules.ColourBox(0)));
        Assert.That(row, Does.Contain("Gideonkain").And.Contain("host").And.EndWith(CoopRules.Column(55) + "Mechs 1, 2"));
    }
    [Test] public void OneMech() => Assert.That(CoopRules.PlayerRow("Gun", 1, false, new[] { 2 }), Does.EndWith("Mech 3"));
    [Test] public void NoMechsMeansSpectating() => Assert.That(CoopRules.PlayerRow("Gun", 1, false, new int[0]), Does.Contain("spectating"));

    [Test]
    public void ALanceRowShowsPilotMechAndOwnerInTheirColour()
    {
        string row = CoopRules.LanceRow(2, "Behemoth", "Atlas AS7-D", "GunGreenEyes", 1);
        Assert.That(row, Is.EqualTo("<b>3</b>" + CoopRules.Column(5) + CoopRules.ColourBox(1) + "  GunGreenEyes" + CoopRules.Column(55) + CoopRules.Muted("Behemoth - Atlas AS7-D")));
    }
    [Test] public void ALanceRowWithoutPilotOrOwner() => Assert.That(CoopRules.LanceRow(0, null, "", null, 0), Does.EndWith(CoopRules.ColourBox(0) + "  nobody"));

    [Test]
    public void LanceButtonsAreWholeUpperCaseAndUnique()
    {
        var labels = Enumerable.Range(0, 4).Select(s => CoopRules.LanceButton(s, "Medusa")).ToList();
        Assert.That(labels, Is.Unique);
        Assert.That(labels[0], Is.EqualTo("1 MEDUSA"));
        Assert.That(CoopRules.LanceButton(0, "AVeryLongCallsignIndeed"), Is.EqualTo("1 AVERYLONGCALLSIGNINDEED"), "never cut: it scrolls");
        Assert.That(CoopRules.LanceButton(3, null), Is.EqualTo("4"));
    }

    [Test] public void AClickedMechGoesToTheNextSeat() => Assert.That(CoopRules.NextSeat(1, new[] { 1, 2 }), Is.EqualTo(2));
    [Test] public void AClickedMechCyclesBackToTheHost() => Assert.That(CoopRules.NextSeat(3, new[] { 1, 2, 3 }), Is.EqualTo(1));
    [Test] public void SpectatorsNeverGetAMech() => Assert.That(CoopRules.NextSeat(1, new[] { 1, 0, 0 }), Is.EqualTo(0));
    [Test] public void SkipsEmptySeats() => Assert.That(CoopRules.NextSeat(2, new[] { 1, 2, 4 }), Is.EqualTo(4));
    [Test] public void AloneNothingChanges() => Assert.That(CoopRules.NextSeat(1, new[] { 1 }), Is.EqualTo(0));
    [Test] public void NoPlayersNothingChanges() => Assert.That(CoopRules.NextSeat(1, null), Is.EqualTo(0));
}
