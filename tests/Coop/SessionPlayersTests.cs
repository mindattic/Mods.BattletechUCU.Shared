using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;
using Row = Mods.BattletechUCU.Coop.CoopRules.RosterRow;

/// <summary>Who the Cooperative menu lists: built from UCU's roster, which leaves the host out and keeps players who left.</summary>
public class SessionPlayersTests
{
    const string Sim = "SIMULATED-PLAYER-2";

    static string[] Names(List<CoopRules.SessionPlayer> ps) => ps.Select(p => p.Name + (p.Host ? "*" : "")).ToArray();

    [Test]
    public void AloneTheHostIsListed() =>
        Assert.That(Names(CoopRules.SessionPlayers("H", "Gideonkain", new Row[0])), Is.EqualTo(new[] { "Gideonkain*" }));

    [Test]
    public void AFriendWhoAcceptedASteamInviteIsListedAfterTheHost() =>
        Assert.That(Names(CoopRules.SessionPlayers("H", "Gideonkain", new[] { new Row("F", "GunGreenEyes", true) })),
            Is.EqualTo(new[] { "Gideonkain*", "GunGreenEyes" }));

    [Test]
    public void APlayerWhoLeftIsNotListed() =>
        Assert.That(Names(CoopRules.SessionPlayers("H", "Gideonkain", new[] { new Row("F", "GunGreenEyes", false) })), Is.EqualTo(new[] { "Gideonkain*" }));

    [Test]
    public void TheHostIsListedOnceEvenIfTheRosterHasThem() =>
        Assert.That(CoopRules.SessionPlayers("H", "Gideonkain", new[] { new Row("H", "Gideonkain", true), new Row("F", "Gun", true) }).Count, Is.EqualTo(2));

    [Test]
    public void APlayerConnectedTwiceIsListedOnce() =>
        Assert.That(CoopRules.SessionPlayers("H", "Host", new[] { new Row("F", "Gun", true), new Row("F", "Gun", true) }).Count, Is.EqualTo(2));

    [Test]
    public void APlayerWithNoHandleShowsTheirId() =>
        Assert.That(CoopRules.SessionPlayers("H", "Host", new[] { new Row("7656119", "", true) })[1].Name, Is.EqualTo("7656119"));

    [Test]
    public void RowsWithoutAnIdAreSkipped() =>
        Assert.That(CoopRules.SessionPlayers("H", "Host", new[] { new Row("", "ghost", true), null }).Count, Is.EqualTo(1));

    [Test]
    public void OnTheGuestsSideAnUnknownHostIsStillListedFirst()
    {
        var ps = CoopRules.SessionPlayers(null, null, new[] { new Row("G", "Me", true) });
        Assert.That(ps[0].Host && ps[0].Id == "HOST" && ps[0].Name == "Host");
        Assert.That(ps[1].Name, Is.EqualTo("Me"));
    }

    [Test]
    public void ImpersonatePlayerAddsPlayer2WhenAlone() =>
        Assert.That(Names(CoopRules.SessionPlayers("H", "Gideonkain", new Row[0], Sim, "Player 2 (impersonated)")),
            Is.EqualTo(new[] { "Gideonkain*", "Player 2 (impersonated)" }));

    [Test]
    public void ARealFriendReplacesTheSimulatedPlayer() =>
        Assert.That(Names(CoopRules.SessionPlayers("H", "Gideonkain", new[] { new Row("F", "Gun", true) }, Sim, "Player 2 (impersonated)")),
            Is.EqualTo(new[] { "Gideonkain*", "Gun" }));

    [Test]
    public void OnlyTheFirstIsTheHost() =>
        Assert.That(CoopRules.SessionPlayers("H", "Host", new[] { new Row("F", "A", true), new Row("G", "B", true) }).Count(p => p.Host), Is.EqualTo(1));

    [Test]
    public void RosterOrderIsKept() =>
        Assert.That(Names(CoopRules.SessionPlayers("H", "Host", new[] { new Row("Z", "Zed", true), new Row("A", "Ann", true) })), Is.EqualTo(new[] { "Host*", "Zed", "Ann" }));
}
