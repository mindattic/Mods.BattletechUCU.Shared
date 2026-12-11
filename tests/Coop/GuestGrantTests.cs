using System;
using System.Collections.Generic;
using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

/// <summary>Player 2 gets every ship permission UCU can grant a guest, never the host's own.</summary>
public class GuestGrantTests
{
    [Test] public void GrantHasNoHostFlag() => Assert.That(CoopRules.GuestShipGrant & 0x80, Is.EqualTo(0));
    [Test] public void GrantHasFullControlAndDecisions() => Assert.That(CoopRules.GuestShipGrant & (0x40 | 0x100), Is.EqualTo(0x40 | 0x100));
    [Test] public void NewGuestNeedsTheGrant() => Assert.That(CoopRules.NeedsGuestGrant(0), Is.True);
    [Test] public void PartlyGrantedGuestNeedsTheGrant() => Assert.That(CoopRules.NeedsGuestGrant(0x1 | 0x4), Is.True);
    [Test] public void FullyGrantedGuestIsLeftAlone() => Assert.That(CoopRules.NeedsGuestGrant(CoopRules.GuestShipGrant), Is.False);
}
