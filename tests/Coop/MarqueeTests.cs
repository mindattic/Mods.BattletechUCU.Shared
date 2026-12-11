using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;
using Row = Mods.BattletechUCU.Coop.CoopRules.RosterRow;

/// <summary>Text wider than its space scrolls, never wraps or cuts (owner's rule, 2026-12-10).</summary>
public class MarqueeTests
{
    const float Over = 140, Speed = 70; // 2 s of scrolling

    [Test]
    public void TextThatFitsStaysStill() => Assert.That(CoopRules.Marquee(0, Speed, 5.3), Is.EqualTo((0f, true)));

    [Test]
    public void RestsLeftThenScrollsUntilTheLastLetterShows()
    {
        Assert.That(CoopRules.Marquee(Over, Speed, 0.5), Is.EqualTo((0f, true)));
        Assert.That(CoopRules.Marquee(Over, Speed, 2.0).Offset, Is.EqualTo(70f).Within(0.01));
        Assert.That(CoopRules.Marquee(Over, Speed, 3.5), Is.EqualTo((Over, true)), "waits a second at the end");
    }

    [Test]
    public void BlinksThreeTimesThenPopsBackLeft()
    {
        double blinks = 1 + 2 + 1; // rest, scroll, hold
        int off = 0;
        for (int i = 0; i < 6; i++)
        {
            var (offset, visible) = CoopRules.Marquee(Over, Speed, blinks + i * 0.25 + 0.1);
            Assert.That(offset, Is.EqualTo(Over));
            Assert.That(visible, Is.EqualTo(i % 2 == 1));
            if (!visible) off++;
        }
        Assert.That(off, Is.EqualTo(3));
        Assert.That(CoopRules.Marquee(Over, Speed, blinks + 1.5 + 0.1), Is.EqualTo((0f, true)), "starts over left-aligned");
    }
}
