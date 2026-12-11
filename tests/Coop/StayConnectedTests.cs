using Mods.BattletechUCU.Coop;
using NUnit.Framework;

/// <summary>Staying in the party: the host's LOAD keeps the session, and a dropped guest rejoins by itself.</summary>
public class StayConnectedTests
{
    [TestCase("Load_Campaign", true, false, true, true, true)]   // the host loads: the party stays
    [TestCase("Load_Campaign", false, false, true, true, false)] // not hosting: UCU's own load
    [TestCase("Load_Campaign", true, true, true, true, false)]   // a guest's load leaves the host (GuestLoadPatch)
    [TestCase("Load_Campaign", true, false, false, true, false)] // co-op paused for this mode
    [TestCase("Load_Campaign", true, false, true, false, false)] // FollowHostAcrossSaves off
    [TestCase("Quit", true, false, true, true, false)]           // quitting still ends the session
    [TestCase(null, true, false, true, true, false)]
    public void HostLoadKeepsTheParty(string button, bool hosting, bool guest, bool coopOn, bool follow, bool expected) =>
        Assert.That(CoopRules.HostLoadKeepsParty(button, hosting, guest, coopOn, follow), Is.EqualTo(expected));

    [TestCase("CONNECTION LOST", 7UL, true, false, true)]       // the link failed or the host's game closed
    [TestCase("REJOIN FAILED", 7UL, true, false, true)]
    [TestCase("REMOVED FROM CAMPAIGN", 7UL, true, false, false)] // kicked or banned
    [TestCase("CAMPAIGN CLOSED", 7UL, true, false, false)]      // the host closed it on purpose
    [TestCase("COULDN'T LOAD THE CAMPAIGN", 7UL, true, false, false)]
    [TestCase("CONNECTION LOST", 0UL, true, false, false)]      // joined by address, not Steam: no host to rejoin
    [TestCase("CONNECTION LOST", 7UL, false, false, false)]     // AutoRejoin off
    [TestCase("CONNECTION LOST", 7UL, true, true, false)]       // the player chose to leave
    public void DroppedGuestRejoins(string title, ulong host, bool enabled, bool leaving, bool expected) =>
        Assert.That(CoopRules.ShouldAutoRejoin(title, host, enabled, leaving), Is.EqualTo(expected));

    [TestCase(true, true, true, false, true)]   // guest, joining, dropped or hosting in co-op: a campaign is loaded
    [TestCase(true, true, false, false, false)] // multiplayer skirmish: no campaign, no save (as in UCU)
    [TestCase(true, false, true, false, false)] // single player: UCU refused for the game's own reasons
    [TestCase(true, true, true, true, false)]   // already saving
    [TestCase(false, true, true, false, false)] // GuestCanSave off
    public void SavingWorksInCoop(bool enabled, bool multiplayer, bool campaign, bool saving, bool expected) =>
        Assert.That(CoopRules.MaySaveLocally(enabled, multiplayer, campaign, saving), Is.EqualTo(expected));

    [Test]
    public void ConnectionSaysNoPortForwardingWithSteam()
    {
        Assert.That(CoopRules.ConnectionText(true), Does.Contain("No port forwarding"));
        Assert.That(CoopRules.ConnectionText(false), Does.Contain("start the game from Steam"));
    }

    [Test]
    public void RejoiningSaysForHowLongAndHowToStop()
    {
        string text = CoopRules.RejoiningText(300);
        Assert.That(text, Does.Contain("5 minutes"));
        Assert.That(text, Does.Contain("leave it to stop"));
    }
}
