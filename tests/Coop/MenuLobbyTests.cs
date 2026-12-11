using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;
using Row = Mods.BattletechUCU.Coop.CoopRules.RosterRow;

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
