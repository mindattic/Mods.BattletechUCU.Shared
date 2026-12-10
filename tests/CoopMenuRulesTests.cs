using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.MechCommander.Coop;
using Mods.BattletechUCU.MechCommander.Shared;
using NUnit.Framework;
using Row = Mods.BattletechUCU.MechCommander.Coop.CoopRules.RosterRow;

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

/// <summary>When the mod starts hosting by itself, and when it lets a friend in.</summary>
public class HostingRulesTests
{
    // enabled, alreadyTried, uiReady, inBattle, isGuest, hosting, shipMoving
    [Test] public void OnTheShipWithACampaignLoadedItHosts() => Assert.That(CoopRules.ShouldAutoHost(true, false, true, false, false, false, false));
    [Test] public void OffInModJsonItDoesnt() => Assert.That(CoopRules.ShouldAutoHost(false, false, true, false, false, false, false), Is.False);
    [Test] public void OncePerLoadedCampaign() => Assert.That(CoopRules.ShouldAutoHost(true, true, true, false, false, false, false), Is.False);
    [Test] public void NotBeforeTheShipIsOnScreen() => Assert.That(CoopRules.ShouldAutoHost(true, false, false, false, false, false, false), Is.False);
    [Test] public void NotInBattle() => Assert.That(CoopRules.ShouldAutoHost(true, false, true, true, false, false, false), Is.False);
    [Test] public void NeverAsAGuest() => Assert.That(CoopRules.ShouldAutoHost(true, false, true, false, true, false, false), Is.False);
    [Test] public void NotTwice() => Assert.That(CoopRules.ShouldAutoHost(true, false, true, false, false, true, false), Is.False);
    [Test] public void NotWhileTheShipMoves() => Assert.That(CoopRules.ShouldAutoHost(true, false, true, false, false, false, true), Is.False);

    [Test]
    public void EveryCombinationHostsOnlyInTheOneGoodState()
    {
        int hosts = 0;
        for (int bits = 0; bits < 128; bits++)
        {
            bool[] b = Enumerable.Range(0, 7).Select(i => (bits & (1 << i)) != 0).ToArray();
            if (CoopRules.ShouldAutoHost(b[0], b[1], b[2], b[3], b[4], b[5], b[6])) hosts++;
        }
        Assert.That(hosts, Is.EqualTo(1));
    }

    [Test] public void AFriendIsLetIn() => Assert.That(CoopRules.ShouldAutoAccept(true, "F", banned: false));
    [Test] public void ABannedPlayerIsNot() => Assert.That(CoopRules.ShouldAutoAccept(true, "F", banned: true), Is.False);
    [Test] public void OffTheHostApprovesInMultiplayer() => Assert.That(CoopRules.ShouldAutoAccept(false, "F", banned: false), Is.False);
    [Test] public void ARequestWithoutAnIdIsNot() => Assert.That(CoopRules.ShouldAutoAccept(true, "", banned: false), Is.False);

    [Test] public void HostingAloneIsNotCoop() => Assert.That(CoopRules.IsCoopSession(false, 0, false), Is.False);
    [Test] public void AConnectedFriendMakesItCoop() => Assert.That(CoopRules.IsCoopSession(false, 1, false));
    [Test] public void APlayer2WhoDroppedMidBattleKeepsItCoop() => Assert.That(CoopRules.IsCoopSession(false, 0, true));
    [Test] public void TheGuestsSavesAreCoop() => Assert.That(CoopRules.IsCoopSession(true, 0, false));

    [Test]
    public void TheHostIsToldWhoConnected()
    {
        Assert.That(CoopRules.ConnectedText("GunGreenEyes", inBattle: false), Does.StartWith("GunGreenEyes has connected.").And.Contain("3-4"));
        Assert.That(CoopRules.ConnectedText("GunGreenEyes", inBattle: true), Does.Contain("between Mech turns"));
        Assert.That(CoopRules.ConnectedText(null, false), Does.StartWith("A player has connected."));
    }

    static readonly DateTime T0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    [Test] public void TheFriendKeepsWaitingForAHostAtTheMainMenu() => Assert.That(CoopRules.KeepWaitingForHost(T0, T0.AddSeconds(299), 300));
    [Test] public void ThenGivesUp() => Assert.That(CoopRules.KeepWaitingForHost(T0, T0.AddSeconds(300), 300), Is.False);
    [Test] public void ZeroMeansDontWait() => Assert.That(CoopRules.KeepWaitingForHost(T0, T0, 0), Is.False);
    [Test] public void NoStartMeansNotWaiting() => Assert.That(CoopRules.KeepWaitingForHost(default(DateTime), T0, 300), Is.False);
    [Test] public void AClockGoingBackwardsStops() => Assert.That(CoopRules.KeepWaitingForHost(T0, T0.AddSeconds(-1), 300), Is.False);
}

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

/// <summary>The main-menu Steam lobby (InviteFromMainMenu).</summary>
public class MenuLobbyTests
{
    static CoopRules.LobbyStep Step(bool open, bool campaign = false, bool battle = false, bool hosting = false, bool guest = false, bool autoHost = true) =>
        CoopRules.MenuLobby(open, campaign, battle, hosting, guest, autoHost);

    [Test] public void AtTheMainMenuItOpens() => Assert.That(Step(false), Is.EqualTo(CoopRules.LobbyStep.Open));
    [Test] public void OnceOpenItStaysAtTheMenu() => Assert.That(Step(true), Is.EqualTo(CoopRules.LobbyStep.Nothing));
    [Test] public void WhileASaveLoadsItIsKeptSoSentInvitesStillWork() => Assert.That(Step(true, campaign: true), Is.EqualTo(CoopRules.LobbyStep.Nothing));
    [Test] public void OnceHostingTheSessionHasIt() => Assert.That(Step(true, campaign: true, hosting: true), Is.EqualTo(CoopRules.LobbyStep.HandOver));
    [Test] public void WithoutAutoHostALoadedCampaignClosesIt() => Assert.That(Step(true, campaign: true, autoHost: false), Is.EqualTo(CoopRules.LobbyStep.Close));
    [Test] public void JoiningAFriendClosesIt() => Assert.That(Step(true, guest: true), Is.EqualTo(CoopRules.LobbyStep.Close));
    [Test] public void ASkirmishBattleClosesIt() => Assert.That(Step(true, battle: true), Is.EqualTo(CoopRules.LobbyStep.Close));
    [Test] public void NotOpenedInACampaign() => Assert.That(Step(false, campaign: true), Is.EqualTo(CoopRules.LobbyStep.Nothing));
    [Test] public void NotOpenedAsAGuest() => Assert.That(Step(false, guest: true), Is.EqualTo(CoopRules.LobbyStep.Nothing));
    [Test] public void NotOpenedWhileHosting() => Assert.That(Step(false, campaign: true, hosting: true), Is.EqualTo(CoopRules.LobbyStep.Nothing));
}

/// <summary>A battle launched while hosting alone is still joinable.</summary>
public class HostedBattleTests
{
    [Test] public void HostingAloneTheBattleIsCoop() => Assert.That(CoopRules.HostedBattleIsCoop(true, true, 0, false));
    [Test] public void NotHostingItIsSinglePlayer() => Assert.That(CoopRules.HostedBattleIsCoop(true, false, 0, false), Is.False);
    [Test] public void AGuestConnectedIsUcusOwnCoopBattle() => Assert.That(CoopRules.HostedBattleIsCoop(true, true, 1, false), Is.False);
    [Test] public void TheSoloTestStaysSinglePlayer() => Assert.That(CoopRules.HostedBattleIsCoop(true, true, 0, true), Is.False);
    [Test] public void OffInModJson() => Assert.That(CoopRules.HostedBattleIsCoop(false, true, 0, false), Is.False);
}

public class WinAndLeaveTests
{
    [Test] public void SinglePlayerCanWin() => Assert.That(CoopRules.CanWinMission(coopBattle: false, isHost: false));
    [Test] public void TheHostCanWinACoopBattle() => Assert.That(CoopRules.CanWinMission(true, true));
    [Test] public void TheGuestCannotItWouldBreakLockstep() => Assert.That(CoopRules.CanWinMission(true, false), Is.False);

    [Test] public void WhoLeftIsFound() => Assert.That(CoopRules.Left(new[] { "a", "b" }, new[] { "b" }), Is.EqualTo(new[] { "a" }));
    [Test] public void NobodyLeft() => Assert.That(CoopRules.Left(new[] { "a" }, new[] { "a", "c" }), Is.Empty);
    [Test] public void EveryoneLeftWhenTheListIsEmpty() => Assert.That(CoopRules.Left(new[] { "a", "b" }, null), Is.EqualTo(new[] { "a", "b" }));
    [Test] public void NothingBefore() => Assert.That(CoopRules.Left(null, new[] { "a" }), Is.Empty);
    [Test] public void LeaverTextSaysWhoHasTheirMechs()
    {
        Assert.That(CoopRules.LeftText("GunGreenEyes", true), Does.StartWith("GunGreenEyes has left.").And.Contain("You control their Mechs"));
        Assert.That(CoopRules.LeftText(null, false), Is.EqualTo("A player has left."));
    }
    [Test] public void WaitingTextInMinutes() => Assert.That(CoopRules.WaitingText(300), Does.Contain("5 minutes").And.Contain("Leave Join Campaign to stop"));
    [Test] public void WaitingTextInSeconds() => Assert.That(CoopRules.WaitingText(60), Does.Contain("60 seconds"));
}

/// <summary>The host-to-guest messages: colours and hello.</summary>
public class SyncMessageTests
{
    [Test]
    public void ColoursRoundTrip()
    {
        var colours = new Dictionary<string, int> { ["765611981"] = 2, ["host-guid"] = 0 };
        string payload = CoopRules.EncodeColours(colours);
        Assert.That(payload, Does.StartWith(CoopRules.SyncPrefix));
        Assert.That(CoopRules.DecodeColours(payload), Is.EquivalentTo(colours));
    }
    [Test] public void NoColoursIsAnEmptyMap() => Assert.That(CoopRules.DecodeColours(CoopRules.EncodeColours(new Dictionary<string, int>())), Is.Empty);
    [Test] public void UnsafeIdsAreNotSent() => Assert.That(CoopRules.EncodeColours(new Dictionary<string, int> { ["a:b"] = 1, ["c,d"] = 1, ["ok"] = 1 }), Does.EndWith("|ok:1"));
    [Test] public void BadEntriesAreSkipped() => Assert.That(CoopRules.DecodeColours("ccoop|colours|v1|a:1,b:x,c:99,:2,d:-1"), Is.EquivalentTo(new Dictionary<string, int> { ["a"] = 1 }));
    [Test] public void OtherMessagesAreNotColours() => Assert.That(CoopRules.DecodeColours("cmp8|setup|..."), Is.Null);
    [Test] public void NullIsNotColours() => Assert.That(CoopRules.DecodeColours(null), Is.Null);

    [Test] public void HelloCarriesVersionAndHostId() => Assert.That(CoopRules.DecodeHello(CoopRules.EncodeHello("v2", "abc")), Is.EqualTo(new[] { "v2", "abc" }));
    [Test] public void AnOlderHelloWithoutIdStillReads() => Assert.That(CoopRules.DecodeHello("ccoop|hello|v1|v1"), Is.EqualTo(new[] { "v1", "" }));
    [Test] public void NotAHello() => Assert.That(CoopRules.DecodeHello(CoopRules.EncodeColours(new Dictionary<string, int>())), Is.Null);

    [Test] public void SameVersionNoWarning() => Assert.That(CoopRules.VersionMismatchText("v2", "v2"), Is.Null);
    [Test] public void DifferentVersionWarns() => Assert.That(CoopRules.VersionMismatchText("v2", "v1"), Does.Contain("v2").And.Contain("v1").And.Contain("same version"));
    [Test] public void UnknownHostVersionNoWarning() => Assert.That(CoopRules.VersionMismatchText("", "v2"), Is.Null);

    [Test]
    public void UcuDropsMessagesItDoesNotKnow()
    {
        // The prefix must not collide with any UCU payload (cmp…, snapshot "v3|…"): a guest without the mod ignores it.
        Assert.That(CoopRules.SyncPrefix, Does.Not.StartWith("cmp"));
        Assert.That(CoopRules.SyncPrefix, Does.EndWith("|"));
    }
}

public class InviteIgnoredTests
{
    [Test] public void InYourOwnCampaignGoToTheMainMenu() => Assert.That(CoopRules.InviteIgnoredText(false), Does.Contain("main menu").And.Contain("accept the invite again"));
    [Test] public void AlreadyAGuestLeaveFirst() => Assert.That(CoopRules.InviteIgnoredText(true), Does.Contain("already in someone's co-op game"));
}

public class JoinableLineTests
{
    [Test] public void TheAloneHostIsToldTheBattleIsJoinable() => Assert.That(CoopRules.JoinableLine(), Does.Contain("Invite to Game").And.Contain("3-4"));
}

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
