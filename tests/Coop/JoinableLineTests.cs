using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;
using Row = Mods.BattletechUCU.Coop.CoopRules.RosterRow;

public class JoinableLineTests
{
    [Test] public void TheAloneHostIsToldTheBattleIsJoinable() => Assert.That(CoopRules.JoinableLine(), Does.Contain("Invite to Game").And.Contain("3-4"));
}
