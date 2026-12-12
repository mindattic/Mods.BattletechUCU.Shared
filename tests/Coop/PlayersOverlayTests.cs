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

    [TestCase(true, false, true, false, 1, TestName = "alone, not hosting yet")]
    [TestCase(true, true, true, false, 1, TestName = "hosting alone")]
    public void AlwaysShownLikeTheBattleLog(bool enabled, bool session, bool inGame, bool loading, int players) =>
        Assert.That(CoopRules.ShowPlayersOverlay(enabled, session, inGame, loading, players), Is.True);

    [TestCase(false, true, true, false, 2, TestName = "setting off")]
    [TestCase(true, true, true, true, 2, TestName = "loading screen")]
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

    [Test]
    public void PartyShowsEverySeatSteamIdAndMechsInTheSeatsColour()
    {
        var rows = CoopRules.PartyRows(new List<CoopRules.PartySeat>
        {
            new CoopRules.PartySeat { Seat = 2, Colour = 1, Name = "GunGreenEyes", SteamId = "76561198000000002", Mechs = new List<string>() },
            new CoopRules.PartySeat { Seat = 1, Colour = 0, Name = "Gideonkain", Host = true, You = true, SteamId = "76561198000000001",
                                      Mechs = new List<string> { "Atlas AS7-D (Glitch)", "Blackjack BJ-1 (Medusa)" } },
            new CoopRules.PartySeat { Seat = 3, Colour = 2 },
            new CoopRules.PartySeat { Seat = 4, Colour = 3, Name = "SIMULATED-PLAYER-4", Pretend = true, Mechs = new List<string> { "Jenner JR7-D" } },
        });
        var text = rows.Select(r => r.text).ToList();
        Assert.That(text[0], Does.StartWith("<color=#409FFF><b>P1</b></color>").And.Contain("Gideonkain (host, you)   Steam 76561198000000001"));
        Assert.That(text[1], Does.Contain("Atlas AS7-D (Glitch)"));
        Assert.That(text[2], Does.Contain("Blackjack BJ-1 (Medusa)"));
        Assert.That(text[3], Does.StartWith("<color=#FF9F40><b>P2</b></color>").And.Contain("Steam 76561198000000002"));
        Assert.That(text[4], Does.Contain(CoopRules.Spectating));
        Assert.That(text[5], Does.Contain("P3").And.Contain("open seat"));
        Assert.That(text[6], Does.Contain("(pretend)").And.Not.Contain("Steam"));
        Assert.That(rows.Where(r => r.colour >= 0).Select(r => r.colour), Is.EqualTo(new[] { 0, 1, 2, 3 }), "one badge per seat, in its colour");
    }
}
