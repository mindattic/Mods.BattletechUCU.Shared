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
        Assert.That(Enumerable.Range(0, 4).Select(i => CoopRules.ColourNames[CoopRules.DefaultColour(i)]), Is.EqualTo(new[] { "Blue", "Orange", "Green", "Magenta" }));

    [Test] public void BlueIs409FFF() => Assert.That(CoopRules.Rgb(0).Select(c => (int)Math.Round(c * 255)), Is.EqualTo(new[] { 0x40, 0x9F, 0xFF }));
    [Test] public void OrangeIsFF9F40() => Assert.That(CoopRules.Rgb(1).Select(c => (int)Math.Round(c * 255)), Is.EqualTo(new[] { 0xFF, 0x9F, 0x40 }));

    /// <summary>Two complementary pairs: each colour's opposite on the wheel is another player's (RGB inverts round the grey 0.5 axis).</summary>
    [TestCase(0, 1)]
    [TestCase(2, 3)]
    public void ThePairsAreComplementary(int a, int b)
    {
        float[] x = CoopRules.Rgb(a), y = CoopRules.Rgb(b);
        for (int i = 0; i < 3; i++) Assert.That(x[i] + y[i], Is.EqualTo(x.Max() + x.Min()).Within(0.01f));
    }

    [Test] public void EveryColourHasANameAndValidHex()
    {
        Assert.That(CoopRules.ColourHex.Length, Is.EqualTo(4));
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

    [Test] public void AClickedMechGoesToTheNextPlayer() => Assert.That(CoopRules.NextOwner("H", new[] { "H", "F" }), Is.EqualTo("F"));
    [Test] public void AndBack() => Assert.That(CoopRules.NextOwner("F", new[] { "H", "F" }), Is.EqualTo("H"));
    [Test] public void ThreePlayersCycle() => Assert.That(CoopRules.NextOwner("B", new[] { "A", "B", "C" }), Is.EqualTo("C"));
    [Test] public void AnUnownedMechGoesToTheHost() => Assert.That(CoopRules.NextOwner(null, new[] { "H", "F" }), Is.EqualTo("H"));
    [Test] public void AloneNothingChanges() => Assert.That(CoopRules.NextOwner("H", new[] { "H" }), Is.Null);
    [Test] public void NoPlayersNothingChanges() => Assert.That(CoopRules.NextOwner("H", new string[0]), Is.Null);
}
