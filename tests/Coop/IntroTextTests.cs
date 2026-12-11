using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class IntroTextTests
{
    [Test]
    public void OneMessageNamesTheVersionSteamInviteAndCoop()
    {
        string text = CoopRules.IntroText("CampaignCoop", "2.4.4-5B");
        Assert.That(text, Does.StartWith("CampaignCoop v2.4.4-5B uses Steam Invite"));
        Assert.That(text, Does.Contain("select COOP from the main menu"));
    }
}
