using System.Linq;
using System.Collections.Generic;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class GuestForSplitTests
{
    const string Sim = "SIMULATED-PLAYER-2";

    [Test] public void OneRealGuestIsUsed() => Assert.That(CoopRules.GuestForSplit(new[] { "friend" }, false, Sim), Is.EqualTo("friend"));
    [Test] public void RealGuestWinsOverTestMode() => Assert.That(CoopRules.GuestForSplit(new[] { "friend" }, true, Sim), Is.EqualTo("friend"));
    [Test] public void AloneNoSplit() => Assert.That(CoopRules.GuestForSplit(new string[0], false, Sim), Is.Null);
    [Test] public void AloneInTestModeUsesSimulatedGuest() => Assert.That(CoopRules.GuestForSplit(new string[0], true, Sim), Is.EqualTo(Sim));
    [Test] public void ThreePlayersLeftToUcu() => Assert.That(CoopRules.GuestForSplit(new[] { "a", "b" }, true, Sim), Is.Null);
    [Test] public void GuestWithoutIdIgnored() => Assert.That(CoopRules.GuestForSplit(new[] { "" }, false, Sim), Is.Null);
    [Test] public void NullListIsAlone() => Assert.That(CoopRules.GuestForSplit(null, false, Sim), Is.Null);
}
