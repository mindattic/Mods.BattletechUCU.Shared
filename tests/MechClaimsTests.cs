using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.MechCommander.Coop;
using Mods.BattletechUCU.MechCommander.Shared;
using NUnit.Framework;

/// <summary>One editor per Mech on the ship: the first player to refit or repair a Mech keeps it while they're here.</summary>
public class MechClaimsTests
{
    static readonly Func<string, bool> Everyone = _ => true;
    static readonly Func<string, bool> GuestLeft = id => id == "host";

    [Test]
    public void UnclaimedMechIsFreeForBoth()
    {
        var c = new MechClaims();
        Assert.That(c.BlockerFor("mech", "host", Everyone), Is.Null);
        Assert.That(c.BlockerFor("mech", "guest", Everyone), Is.Null);
    }

    [Test]
    public void FirstEditorBlocksTheOther()
    {
        var c = new MechClaims();
        Assert.That(c.Claim("mech", "guest", Everyone), Is.True);
        Assert.That(c.BlockerFor("mech", "host", Everyone), Is.EqualTo("guest"));
        Assert.That(c.BlockerFor("mech", "guest", Everyone), Is.Null, "the claimant keeps editing");
    }

    [Test]
    public void SecondPlayerCannotTakeAClaim()
    {
        var c = new MechClaims();
        c.Claim("mech", "host", Everyone);
        Assert.That(c.Claim("mech", "guest", Everyone), Is.False);
        Assert.That(c.ClaimantOf("mech"), Is.EqualTo("host"));
    }

    [Test]
    public void OtherMechsStayFree()
    {
        var c = new MechClaims();
        c.Claim("mech-a", "guest", Everyone);
        Assert.That(c.BlockerFor("mech-b", "host", Everyone), Is.Null);
    }

    [Test]
    public void ClaimOfAPlayerWhoLeftDoesNotBlock()
    {
        var c = new MechClaims();
        c.Claim("mech", "guest", Everyone);
        Assert.That(c.BlockerFor("mech", "host", GuestLeft), Is.Null);
        Assert.That(c.Claim("mech", "host", GuestLeft), Is.True, "the host takes it over");
        Assert.That(c.ClaimantOf("mech"), Is.EqualTo("host"));
    }

    [Test]
    public void ClearFreesEverything()
    {
        var c = new MechClaims();
        c.Claim("mech", "guest", Everyone);
        c.Clear();
        Assert.That(c.Count, Is.EqualTo(0));
        Assert.That(c.BlockerFor("mech", "host", Everyone), Is.Null);
    }

    [Test]
    public void EmptyIdsAreIgnored()
    {
        var c = new MechClaims();
        Assert.That(c.Claim("", "guest", Everyone), Is.False);
        Assert.That(c.Claim("mech", null, Everyone), Is.False);
        Assert.That(c.Count, Is.EqualTo(0));
    }

    [Test]
    public void ClaimedTextNamesThePlayer() =>
        Assert.That(CoopRules.ClaimedText("Gideonkain"), Is.EqualTo("Gideonkain has already worked on this Mech, so only they can change it."));

    [Test]
    public void ClaimedTextSaysWhenItEnds() =>
        Assert.That(CoopRules.ClaimedText("Gideonkain", untilNextContract: true), Does.EndWith("until the next contract."));
}

/// <summary>The guest's ship requests (spending, alliances, heraldry) as UCU's request channel carries them.</summary>
public class ShipRequestTests
{
    [Test]
    public void RoundTripsAwkwardText()
    {
        string args = CoopRules.EncodeShipRequest("heraldry", "Wolf's Dragoons | 3;rd", "crest_01", "", "c2", "c3");
        Assert.That(args, Does.Not.Contain("|"), "UCU splits its payload on '|'");
        Assert.That(CoopRules.TryDecodeShipRequest(args, out string op, out string[] f), Is.True);
        Assert.That(op, Is.EqualTo("heraldry"));
        Assert.That(f, Is.EqualTo(new[] { "Wolf's Dragoons | 3;rd", "crest_01", "", "c2", "c3" }));
    }

    [Test]
    public void OpWithoutFields()
    {
        Assert.That(CoopRules.TryDecodeShipRequest(CoopRules.EncodeShipRequest("expenditure"), out string op, out string[] f), Is.True);
        Assert.That(op, Is.EqualTo("expenditure"));
        Assert.That(f, Is.Empty);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(";x")]
    public void BadTextIsRefused(string args) => Assert.That(CoopRules.TryDecodeShipRequest(args, out _, out _), Is.False);

    [Test] public void NeedsFullControl() => Assert.That(CoopRules.MayUseShipRequests(0x1 | 0x4 | 0x100), Is.False);
    [Test] public void FullControlMayRequest() => Assert.That(CoopRules.MayUseShipRequests(CoopRules.GuestShipGrant), Is.True);
}

/// <summary>Player 2 gets every ship permission UCU can grant a guest, never the host's own.</summary>
public class GuestGrantTests
{
    [Test] public void GrantHasNoHostFlag() => Assert.That(CoopRules.GuestShipGrant & 0x80, Is.EqualTo(0));
    [Test] public void GrantHasFullControlAndDecisions() => Assert.That(CoopRules.GuestShipGrant & (0x40 | 0x100), Is.EqualTo(0x40 | 0x100));
    [Test] public void NewGuestNeedsTheGrant() => Assert.That(CoopRules.NeedsGuestGrant(0), Is.True);
    [Test] public void PartlyGrantedGuestNeedsTheGrant() => Assert.That(CoopRules.NeedsGuestGrant(0x1 | 0x4), Is.True);
    [Test] public void FullyGrantedGuestIsLeftAlone() => Assert.That(CoopRules.NeedsGuestGrant(CoopRules.GuestShipGrant), Is.False);
}

/// <summary>The friend follows the host's save loads; the COOPERATIVE menu's tabs.</summary>
public class TeamAndMenuTests
{
    [Test]
    public void FriendIsSentANewlyLoadedCampaign()
    {
        Assert.That(CoopRules.ShouldResendCampaign(true, true, true, false, true, false), Is.True);
    }

    [TestCase(false, true, true, false, true, false, TestName = "not hosting")]
    [TestCase(true, false, true, false, true, false, TestName = "nobody connected")]
    [TestCase(true, true, false, false, true, false, TestName = "first campaign of the session")]
    [TestCase(true, true, true, true, true, false, TestName = "same campaign")]
    [TestCase(true, true, true, false, false, false, TestName = "still loading")]
    [TestCase(true, true, true, false, true, true, TestName = "ship moving")]
    public void NoResend(bool hosting, bool connected, bool had, bool same, bool ready, bool moving)
    {
        Assert.That(CoopRules.ShouldResendCampaign(hosting, connected, had, same, ready, moving), Is.False);
    }

    [Test]
    public void TabsNameEveryPage()
    {
        string host = CoopRules.MenuTabsText(true);
        foreach (string tab in new[] { "PLAYERS", "MECHS", "CHEATS", "OPTIONS" }) Assert.That(host, Does.Contain(tab));
        Assert.That(CoopRules.MenuTabsText(false), Does.Not.Contain("OPTIONS"), "options are the host's");
    }

    [Test]
    public void CheatsExplainWhenTheyAreOffered()
    {
        Assert.That(CoopRules.CheatsText(false, false), Does.Contain("In battle"));
        Assert.That(CoopRules.CheatsText(true, false), Does.Contain("host"));
        string on = CoopRules.CheatsText(true, true);
        Assert.That(on, Does.Contain("WIN MISSION").And.Not.Contain("SKIP TO ARGO").And.Not.Contain("Ctrl"));
    }
}

/// <summary>Accepting a Steam invite while in a game: one popup, then the game goes to the main menu and joins.</summary>
public class JoinFromGameTests
{
    [Test]
    public void OwnCampaignWarnsAboutUnsavedProgress()
    {
        string t = CoopRules.JoinInviteText(false, false);
        Assert.That(t, Does.Contain("main menu").And.Contain("last save").And.Contain("NOT NOW"));
        Assert.That(CoopRules.JoinInviteText(false, true), Does.Contain("this battle"));
    }

    [Test]
    public void GuestIsToldTheHostKeepsPlaying() =>
        Assert.That(CoopRules.JoinInviteText(true, false), Does.Contain("host keeps playing").And.Not.Contain("last save"));
}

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

/// <summary>CHEATS > REPAIR ALL on the ship, and acting as the impersonated Player 2 on the ship.</summary>
public class RepairAllAndActingTests
{
    [Test]
    public void ShipCheatsOfferRepairAll()
    {
        Assert.That(CoopRules.ShipCheatsText(true, false), Does.Contain("REPAIR ALL").And.Contain("In battle"));
        Assert.That(CoopRules.ShipCheatsText(true, true), Does.Contain("host's game"));
        Assert.That(CoopRules.ShipCheatsText(false, true), Does.Contain("full control"));
    }

    [Test]
    public void RepairedCount()
    {
        Assert.That(CoopRules.RepairedText(1), Is.EqualTo("1 Mech repaired."));
        Assert.That(CoopRules.RepairedText(6), Is.EqualTo("6 Mechs repaired."));
    }

    [Test]
    public void ActingAsNamesThePlayer()
    {
        Assert.That(CoopRules.ActingAsText(1), Does.Contain("Player 1"));
        Assert.That(CoopRules.ActingAsText(2), Does.Contain("Player 2 (impersonated)"));
    }
}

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

public class PilotCheckoutTests
{
    static readonly Func<string, bool> Everyone = _ => true;

    [Test]
    public void OnePlayerTrainsAMechWarriorAtATime()
    {
        var p = new PilotCheckouts();
        Assert.That(p.CheckOut("pilot_a", "host", Everyone), Is.Null);
        Assert.That(p.CheckOut("pilot_a", "guest", Everyone), Is.EqualTo("host"));
        Assert.That(p.BlockerFor("pilot_a", "guest", Everyone), Is.EqualTo("host"));
        Assert.That(p.BlockerFor("pilot_a", "host", Everyone), Is.Null);
    }

    [Test]
    public void CheckingInFreesTheMechWarrior()
    {
        var p = new PilotCheckouts();
        p.CheckOut("pilot_a", "host", Everyone);
        Assert.That(p.CheckIn("pilot_a", "guest"), Is.False, "only the holder checks in");
        Assert.That(p.CheckIn("pilot_a", "host"), Is.True);
        Assert.That(p.CheckOut("pilot_a", "guest", Everyone), Is.Null);
    }

    [Test]
    public void APlayerHoldsOneMechWarrior()
    {
        var p = new PilotCheckouts();
        p.CheckOut("pilot_a", "host", Everyone);
        p.CheckOut("pilot_b", "host", Everyone);
        Assert.That(p.HolderOf("pilot_a"), Is.Null);
        Assert.That(p.HolderOf("pilot_b"), Is.EqualTo("host"));
    }

    [Test]
    public void APlayerWhoLeftBlocksNobody()
    {
        var p = new PilotCheckouts();
        p.CheckOut("pilot_a", "guest", Everyone);
        Assert.That(p.CheckOut("pilot_a", "host", id => id == "host"), Is.Null);
    }

    [TestCase("v1;levelup;7;pilot%5Fa;3;1,1,1,1;x", "levelup", "pilot_a")]
    [TestCase("v1;dismiss;7;pilot_b", "dismiss", "pilot_b")]
    [TestCase("v1;customize;7;pilot_c;fl;a;b;c;d;e;f", "customize", "pilot_c")]
    public void ReadsWhichMechWarriorARequestIsAbout(string args, string op, string pilot)
    {
        Assert.That(CoopRules.TryReadPilotRequest(args, out string o, out string id), Is.True);
        Assert.That(o, Is.EqualTo(op));
        Assert.That(id, Is.EqualTo(pilot));
    }

    [TestCase("v1;hire;7;applicant;100")]
    [TestCase("v2;levelup;7;pilot_a")]
    [TestCase("v1;dismiss;7")]
    [TestCase(null)]
    public void IgnoresHiresAndMalformedRequests(string args) =>
        Assert.That(CoopRules.TryReadPilotRequest(args, out _, out _), Is.False);

    [Test]
    public void TheRefusalSaysWhoHasThem() =>
        Assert.That(CoopRules.PilotBusyText("Gun"), Does.StartWith("Gun is training this MechWarrior"));
}

public class HowToPlayTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void CoversStartTeamMechsSpectatorsShipSavingAndStuck(bool career)
    {
        var steps = CoopRules.HowToPlay(career);
        string all = string.Join("\n", steps.Select(s => s.title + " " + s.text));
        foreach (string topic in new[] { "START", "TEAM", "ASSIGN MECHS", "SPECTATOR", "SHIP", "SAVING", "STUCK" })
            Assert.That(all, Does.Contain(topic));
        Assert.That(all, Does.Contain(career ? "Career Coop: " : "Campaign Coop: "));
        Assert.That(all, Does.Contain(career ? "NEW CAREER" : "NEW CAMPAIGN"));
    }

    [Test]
    public void NamesNoKeys()
    {
        string all = string.Join("\n", CoopRules.HowToPlay(false).Select(s => s.text));
        Assert.That(all, Does.Not.Contain("F1").And.Not.Contain("F2").And.Not.Contain("F5").And.Not.Contain("Ctrl").And.Not.Contain("PageUp"));
    }

    [Test]
    public void APlayerWithNoMechsIsSpectating() =>
        Assert.That(CoopRules.MechsText(new int[0]), Is.EqualTo(CoopRules.Spectating));
}

/// <summary>NewPlayersSpectate: a new player has no Mechs until the host gives them one.</summary>
[NonParallelizable]
public class SpectatorTests
{
    [SetUp] public void Spectate() => LanceSplit.UseDefaults(true);
    [TearDown] public void Classic() => LanceSplit.UseDefaults(false);

    [Test]
    public void TheHostStartsWithEveryMech()
    {
        for (int slot = 0; slot < 12; slot++)
            Assert.That(LanceSplit.OwnerOf(slot, slotHasMech: true, guestConnected: true), Is.EqualTo(SlotOwner.Host));
        Assert.That(LanceSplit.GuestSpectates(4), Is.True);
    }

    [Test]
    public void AJoiningPlayerGetsNoSlotsInBattle() =>
        Assert.That(CoopRules.GuestSlots(4), Is.Empty);

    [Test]
    public void GivingOneMechEndsSpectating()
    {
        LanceSplit.TogglePlanned(3);
        Assert.That(LanceSplit.GuestSpectates(4), Is.False);
        Assert.That(CoopRules.GuestSlots(4), Is.EqualTo(new[] { 3 }));
        Assert.That(CoopRules.ConnectedText("Gun", false), Does.Contain("Player 2: 4"));
    }

    [Test]
    public void TheTextsSayTheyAreSpectating()
    {
        Assert.That(CoopRules.ConnectedText("Gun", true), Does.Contain("spectate"));
        Assert.That(CoopRules.JoinableLine(), Does.Contain("spectate"));
        Assert.That(CoopRules.HelpText(1, false), Does.Contain("spectates"));
        Assert.That(CoopRules.HelpText(0, false), Does.Contain("spectates"));
    }

    [Test]
    public void ThePlanTheGuestReceivesKeepsSpectating()
    {
        LanceSplit.SetPlan(null);
        Assert.That(LanceSplit.Plan, Has.All.EqualTo(SlotOwner.Host));
    }

    [Test]
    public void TheClassicSplitIsStillThereWhenTurnedOff()
    {
        LanceSplit.UseDefaults(false);
        Assert.That(CoopRules.GuestSlots(4), Is.EqualTo(new[] { 2, 3 }));
    }
}
