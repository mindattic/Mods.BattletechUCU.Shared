using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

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
