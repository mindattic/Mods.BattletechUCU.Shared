using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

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
