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
    public void OneModPerPageInTheFixedOrderWhateverOrderTheModsLoaded()
    {
        var all = new[] { Armory, Log, Career, Campaign };
        var first = ModNewsText.PageAt(all, 0);
        Assert.That(first.Title, Is.EqualTo("BATTLETECH UCU NEWS  1/4"));
        Assert.That(first.Body, Is.EqualTo("<b>CAMPAIGN COOP v2.4.5-5B</b>\nCampaign rules."));
        Assert.That(first.HasBack, Is.False);
        Assert.That(first.HasNext, Is.True);
        Assert.That(ModNewsText.PageAt(all, 1).Body, Does.StartWith("<b>CAREER COOP"));
        Assert.That(ModNewsText.PageAt(all, 2).Body, Does.StartWith("<b>BATTLE LOG"));
        var last = ModNewsText.PageAt(all, 3);
        Assert.That(last.Body, Does.StartWith("<b>ARMORY"));
        Assert.That(last.HasBack && !last.HasNext, "the last page has BACK and closes with OK");
        Assert.That(ModNewsText.PageAt(all, 9).Index, Is.EqualTo(3), "out of range is clamped");
    }

    [Test]
    public void AnyCombinationMakesItsOwnPages()
    {
        var one = ModNewsText.PageAt(new[] { Armory }, 0);
        Assert.That(one.Title, Is.EqualTo("BATTLETECH UCU NEWS"), "a single page has no 1/1");
        Assert.That(one.HasBack || one.HasNext, Is.False);
        Assert.That(ModNewsText.PageAt(new string[0][], 0), Is.Null);
        Assert.That(ModNewsText.PageAt(new[] { new[] { "Zeta", "Z", "z" }, Armory }, 1).Body, Is.EqualTo("<b>Z</b>\nz"), "unknown mods go last");
        Assert.That(ModNewsText.PageAt(new[] { Armory, new[] { "Armory", "ARMORY v2", "new" } }, 0).Body, Is.EqualTo("<b>ARMORY v2</b>\nnew"), "a mod's latest section wins");
    }

    [Test]
    public void TheLogLineNamesTheModsAndVersions()
    {
        string seen = ModNewsText.Signature(new[] { Campaign, Log });
        Assert.That(ModNewsText.Signature(new[] { Log, Campaign }), Is.EqualTo(seen), "load order doesn't matter");
        Assert.That(ModNewsText.Signature(new[] { Campaign, Log, Armory }), Is.Not.EqualTo(seen), "a new mod");
        Assert.That(ModNewsText.Signature(new[] { new[] { "CampaignCoop", "CAMPAIGN COOP v2.4.6-5B", "x" }, Log }), Is.Not.EqualTo(seen), "a new version");
        Assert.That(ModNewsText.Signature(new[] { new[] { "CampaignCoop", "CAMPAIGN COOP v2.4.5-5B", "reworded" }, Log }), Is.EqualTo(seen), "text edits within a version keep the same line");
    }
}

public class ModNewsTitleTests
{
    [Test]
    public void TheTitleIsBattletechUcuNews() => Assert.That(ModNewsText.Title, Is.EqualTo("BATTLETECH UCU NEWS"));
}
