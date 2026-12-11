using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;
using Row = Mods.BattletechUCU.Coop.CoopRules.RosterRow;

/// <summary>A battle launched while hosting alone is still joinable.</summary>
public class HostedBattleTests
{
    [Test] public void HostingAloneTheBattleIsCoop() => Assert.That(CoopRules.HostedBattleIsCoop(true, true, 0, false));
    [Test] public void NotHostingItIsSinglePlayer() => Assert.That(CoopRules.HostedBattleIsCoop(true, false, 0, false), Is.False);
    [Test] public void AGuestConnectedIsUcusOwnCoopBattle() => Assert.That(CoopRules.HostedBattleIsCoop(true, true, 1, false), Is.False);
    [Test] public void TheSoloTestStaysSinglePlayer() => Assert.That(CoopRules.HostedBattleIsCoop(true, true, 0, true), Is.False);
    [Test] public void OffInModJson() => Assert.That(CoopRules.HostedBattleIsCoop(false, true, 0, false), Is.False);
}
