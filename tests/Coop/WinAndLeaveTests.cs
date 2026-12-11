using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;
using Row = Mods.BattletechUCU.Coop.CoopRules.RosterRow;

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
