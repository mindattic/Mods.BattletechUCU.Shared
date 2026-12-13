using Mods.BattletechUCU.Shared;
using NUnit.Framework;

/// <summary>FloatingPanel's place (the battle log and the co-op party list): where it is dropped, flush edges.</summary>
public class PanelRulesTests
{
    [Test]
    public void ADroppedPanelStaysWhereItWasDropped()
    {
        // Owner, 2026-12-12: no corner docking; near a corner it stays put too.
        Assert.That(PanelRules.Drop(0.02f, 0.02f), Is.EqualTo((0.02f, 0.02f)));
        Assert.That(PanelRules.Drop(0.4f, 0.3f), Is.EqualTo((0.4f, 0.3f)));
        Assert.That(PanelRules.Drop(-0.1f, 1.3f), Is.EqualTo((0f, 1f)), "kept on the screen");
    }

    [Test]
    public void FlushRightStaysFlushWhateverTheSize()
    {
        Assert.That(PanelRules.Place(1f, 1920, 300), Is.EqualTo(1620));
        Assert.That(PanelRules.Place(1f, 1920, 120), Is.EqualTo(1800)); // collapsed: still in the corner
        Assert.That(PanelRules.Place(0f, 1920, 300), Is.EqualTo(0));
        Assert.That(PanelRules.Place(0.5f, 1920, 300), Is.EqualTo(960));
        Assert.That(PanelRules.Place(0.5f, 100, 300), Is.EqualTo(0));   // bigger than the screen: left edge
    }

    [Test]
    public void APanelResizesFromAnyEdge()
    {
        // Owner, 2026-12-12: resize using the edges.
        Assert.That(PanelRules.EdgesAt(100, 100, 200, 100, 102, 150, 5), Is.EqualTo(1), "left");
        Assert.That(PanelRules.EdgesAt(100, 100, 200, 100, 298, 198, 5), Is.EqualTo(2 | 8), "lower-right corner");
        Assert.That(PanelRules.EdgesAt(100, 100, 200, 100, 200, 150, 5), Is.EqualTo(0), "inside");
        Assert.That(PanelRules.EdgesAt(100, 100, 200, 100, 50, 150, 5), Is.EqualTo(0), "outside");
        Assert.That(PanelRules.Resize(100, 100, 200, 100, 1, -40, 0, 180, 80), Is.EqualTo((60f, 100f, 240f, 100f)), "left edge out: wider, the right edge stays");
        Assert.That(PanelRules.Resize(100, 100, 200, 100, 1, 100, 0, 180, 80), Is.EqualTo((120f, 100f, 180f, 100f)), "never under the minimum");
        Assert.That(PanelRules.Resize(100, 100, 200, 100, 8, 0, 50, 180, 80), Is.EqualTo((100f, 100f, 200f, 150f)), "bottom down: taller");
        Assert.That(PanelRules.Resize(100, 100, 200, 100, 4, 0, -30, 180, 80), Is.EqualTo((100f, 70f, 200f, 130f)), "top up: taller, the bottom stays");
    }

    [Test]
    public void ACollapsedPanelDocksToTheNearestCorner()
    {
        Assert.That(PanelRules.NearestCorner(0.2f, 0.3f), Is.EqualTo((0f, 0f)));
        Assert.That(PanelRules.NearestCorner(0.8f, 0.1f), Is.EqualTo((1f, 0f)));
        Assert.That(PanelRules.NearestCorner(0.6f, 0.9f), Is.EqualTo((1f, 1f)));
        Assert.That(PanelRules.NearestCorner(0.1f, 0.7f), Is.EqualTo((0f, 1f)));
    }

    [Test]
    public void TheCollapsedTabShowsTheTitle()
    {
        Assert.That(PanelRules.TabText("Party"), Is.EqualTo("PARTY  +"));
        Assert.That(PanelRules.TabText("Battle Log"), Is.EqualTo("BATTLE LOG  +"));
    }
}

/// <summary>Text too wide shrinks to fit, then ends in "…"; it never scrolls (owner, 2026-12-11).</summary>
public class TextFitTests
{
    [Test]
    public void ShrinksThenCuts()
    {
        Assert.That(Mods.BattletechUCU.Shared.TextScroll.FitScale(80, 100), Is.EqualTo(1f), "fits as it is");
        Assert.That(Mods.BattletechUCU.Shared.TextScroll.FitScale(125, 100), Is.EqualTo(0.8f).Within(0.001f));
        Assert.That(Mods.BattletechUCU.Shared.TextScroll.FitScale(1000, 100), Is.EqualTo(Mods.BattletechUCU.Shared.TextScroll.MinShrink));
        System.Func<string, float> w = t => t.Length * 10f;
        Assert.That(Mods.BattletechUCU.Shared.TextScroll.Cut("P2", 100, w), Is.EqualTo("P2"));
        Assert.That(Mods.BattletechUCU.Shared.TextScroll.Cut("ATLAS AS7-D", 60, w), Is.EqualTo("ATLAS\u2026"));
        Assert.That(Mods.BattletechUCU.Shared.TextScroll.Cut("<b>PLAYER 1</b>", 30, w), Is.EqualTo("<b>PLAYER 1</b>"), "rich text is never cut");
    }
}
