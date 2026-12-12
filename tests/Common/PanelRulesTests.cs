using Mods.BattletechUCU.Shared;
using NUnit.Framework;

/// <summary>FloatingPanel's place (the battle log and the co-op party list): snapping, corners, flush edges.</summary>
public class PanelRulesTests
{
    [Test]
    public void APanelDroppedNearACornerSnapsIntoIt()
    {
        Assert.That(PanelRules.Snap(0.02f, 0.02f, 0.2f, 0.1f), Is.EqualTo((0f, 0f)));       // top-left
        Assert.That(PanelRules.Snap(0.77f, 0.03f, 0.2f, 0.1f), Is.EqualTo((1f, 0f)));       // top-right (0.77 + 0.2 > 0.94)
        Assert.That(PanelRules.Snap(0.78f, 0.86f, 0.2f, 0.1f), Is.EqualTo((1f, 1f)));       // bottom-right
        Assert.That(PanelRules.Snap(0.01f, 0.87f, 0.2f, 0.1f), Is.EqualTo((0f, 1f)));       // bottom-left
    }

    [Test]
    public void NearOnlyOneEdgeItStaysWhereDropped()
    {
        Assert.That(PanelRules.Snap(0.01f, 0.5f, 0.2f, 0.1f), Is.EqualTo((0.01f, 0.5f)));   // by the left edge
        Assert.That(PanelRules.Snap(0.79f, 0.5f, 0.2f, 0.1f), Is.EqualTo((0.79f, 0.5f)));   // by the right edge
        Assert.That(PanelRules.Snap(0.5f, 0.88f, 0.2f, 0.1f), Is.EqualTo((0.5f, 0.88f)));   // by the bottom edge
    }

    [Test]
    public void AwayFromTheEdgesItStaysWhereDropped() =>
        Assert.That(PanelRules.Snap(0.4f, 0.3f, 0.2f, 0.1f), Is.EqualTo((0.4f, 0.3f)));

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
    public void TheCornerButtonGoesClockwise()
    {
        Assert.That(PanelRules.NextCorner(0f, 0f), Is.EqualTo((1f, 0f)));
        Assert.That(PanelRules.NextCorner(1f, 0f), Is.EqualTo((1f, 1f)));
        Assert.That(PanelRules.NextCorner(1f, 1f), Is.EqualTo((0f, 1f)));
        Assert.That(PanelRules.NextCorner(0f, 1f), Is.EqualTo((0f, 0f)));
    }

    [Test]
    public void NotInACornerItGoesToTheNearestFirst()
    {
        Assert.That(PanelRules.NextCorner(0.7f, 0.2f), Is.EqualTo((1f, 0f)));
        Assert.That(PanelRules.NextCorner(0.01f, 0.5f), Is.EqualTo((0f, 1f)));
    }

    [Test]
    public void TheCornerGlyphPointsWhereItGoesNext()
    {
        Assert.That(PanelRules.CornerGlyph(0f, 0f), Is.EqualTo("◥")); // next: top-right
        Assert.That(PanelRules.CornerGlyph(1f, 1f), Is.EqualTo("◣")); // next: bottom-left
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
