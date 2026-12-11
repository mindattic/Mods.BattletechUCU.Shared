using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

/// <summary>The mod's popups read left-aligned, with small colour squares.</summary>
public class PopupLookTests
{
    [Test]
    public void BodiesAreLeftAligned() =>
        Assert.That(CoopRules.LeftAligned("a\nb"), Is.EqualTo("<align=left>a\nb</align>"));

    [Test]
    public void ColourSquaresAreShrunk() =>
        Assert.That(CoopRules.ColourBox(0), Does.StartWith("<size=55%>").And.EndWith("</size>"));
}
