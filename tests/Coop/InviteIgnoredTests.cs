using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;
using Row = Mods.BattletechUCU.Coop.CoopRules.RosterRow;

public class InviteIgnoredTests
{
    [Test] public void InYourOwnCampaignGoToTheMainMenu() => Assert.That(CoopRules.InviteIgnoredText(false), Does.Contain("main menu").And.Contain("accept the invite again"));
    [Test] public void AlreadyAGuestLeaveFirst() => Assert.That(CoopRules.InviteIgnoredText(true), Does.Contain("already in someone's co-op game"));
}
