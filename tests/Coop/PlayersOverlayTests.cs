using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

/// <summary>The players listed in the top-right corner during co-op.</summary>
public class PlayersOverlayTests
{
    [Test]
    public void ShownInACoopSessionWithTwoPlayers() =>
        Assert.That(CoopRules.ShowPlayersOverlay(true, true, true, false, 2), Is.True);

    [Test]
    public void ShownAtTheMainMenuWhileThePartyWaits() =>
        Assert.That(CoopRules.ShowPlayersOverlay(true, true, false, false, 2), Is.True);

    [TestCase(false, true, true, false, 2, TestName = "setting off")]
    [TestCase(true, false, true, false, 2, TestName = "not in a session")]
    [TestCase(true, true, true, true, 2, TestName = "loading screen")]
    [TestCase(true, true, true, false, 1, TestName = "alone")]
    public void Hidden(bool enabled, bool session, bool inGame, bool loading, int players) =>
        Assert.That(CoopRules.ShowPlayersOverlay(enabled, session, inGame, loading, players), Is.False);

    [Test]
    public void ListsEachPlayerWithColourNameAndMechs()
    {
        string t = CoopRules.PlayersOverlayText(new List<(string, int, bool, bool, IList<int>)>
        {
            ("Gideonkain", 0, true, true, new List<int> { 0, 1 }),
            ("GunGreenEyes", 1, false, false, new List<int> { 2 }),
        });
        Assert.That(t, Does.Contain("Gideonkain (host, you)   Mechs 1, 2"));
        Assert.That(t, Does.Contain("GunGreenEyes   Mech 3"));
        Assert.That(t, Does.Contain("<color=#409FFF>").And.Contain("<color=#FF9F40>"));
        Assert.That(t.Split('\n').Length, Is.EqualTo(3), "a header and one line per player");
    }
}
