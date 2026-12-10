using Mods.BattletechUCU.Shared;
using NUnit.Framework;

/// <summary>The startup NEWS popup: every loaded mod's instructions merged into one page, shown again only when something changed.</summary>
public class ModNewsTests
{
    static readonly string[] Armory = { "Armory", "ARMORY v2.4.5-5B", "65 new weapons." };
    static readonly string[] Log = { "BattleLog", "BATTLE LOG v2.4.5-5B", "Every shot." };
    static readonly string[] Career = { "CareerCoop", "CAREER COOP v2.4.5-5B", "Career rules." };
    static readonly string[] Campaign = { "CampaignCoop", "CAMPAIGN COOP v2.4.5-5B", "Campaign rules." };

    [Test]
    public void SectionsComeInTheFixedOrderWhateverOrderTheModsLoaded()
    {
        string page = ModNewsText.Merge(new[] { Armory, Log, Career, Campaign });
        Assert.That(page, Is.EqualTo(
            "<b>CAMPAIGN COOP v2.4.5-5B</b>\nCampaign rules.\n\n<b>CAREER COOP v2.4.5-5B</b>\nCareer rules.\n\n"
            + "<b>BATTLE LOG v2.4.5-5B</b>\nEvery shot.\n\n<b>ARMORY v2.4.5-5B</b>\n65 new weapons."));
    }

    [Test]
    public void AnyCombinationMakesItsOwnPage()
    {
        Assert.That(ModNewsText.Merge(new[] { Armory }), Is.EqualTo("<b>ARMORY v2.4.5-5B</b>\n65 new weapons."));
        Assert.That(ModNewsText.Merge(new string[0][]), Is.EqualTo(""));
        Assert.That(ModNewsText.Merge(new[] { new[] { "Zeta", "Z", "z" }, Armory }), Does.EndWith("<b>Z</b>\nz"), "unknown mods go last");
        Assert.That(ModNewsText.Merge(new[] { Armory, new[] { "Armory", "ARMORY v2", "new" } }), Is.EqualTo("<b>ARMORY v2</b>\nnew"), "a mod's latest section wins");
    }

    [Test]
    public void ItShowsAgainOnlyWhenTheModsOrTheirVersionsChange()
    {
        string seen = ModNewsText.Signature(new[] { Campaign, Log });
        Assert.That(ModNewsText.Signature(new[] { Log, Campaign }), Is.EqualTo(seen), "load order doesn't matter");
        Assert.That(ModNewsText.Signature(new[] { Campaign, Log, Armory }), Is.Not.EqualTo(seen), "a new mod");
        Assert.That(ModNewsText.Signature(new[] { new[] { "CampaignCoop", "CAMPAIGN COOP v2.4.6-5B", "x" }, Log }), Is.Not.EqualTo(seen), "a new version");
        Assert.That(ModNewsText.Signature(new[] { new[] { "CampaignCoop", "CAMPAIGN COOP v2.4.5-5B", "reworded" }, Log }), Is.EqualTo(seen), "reworded text alone doesn't re-show it");
    }
}
