using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class ModRulesTests
{
    [TestCase(false, "CAMPAIGN COOP v2.4.4-5B")]
    [TestCase(true, "CAREER COOP v2.4.4-5B")]
    public void EachModeExplainsItsOwnRules(bool career, string title)
    {
        var rules = CoopRules.ModRules(career, "2.4.4-5B");
        Assert.That(rules.title, Is.EqualTo(title));
        Assert.That(rules.text, Does.Contain("Invite to Game"));
        Assert.That(rules.text, Does.Contain("COOP > MECHS"));
        Assert.That(rules.text, Does.Contain("written exactly as always"), "saves stay the game's own (owner, 2026-12-11)");
        Assert.That(rules.text, Does.Contain("pauses and hides"), "a mode without its co-op mod pauses co-op, never breaks it");
        Assert.That(rules.text, Does.Contain("whoever sits there next"), "a seat keeps its Mechs and MechWarriors for the next occupant, in memory");
        Assert.That(rules.text, Does.Not.Contain("'Mech"));
    }

    [Test]
    public void TheRulesNameNoKeys()
    {
        foreach (bool career in new[] { false, true })
            Assert.That(CoopRules.ModRules(career, "1").text, Does.Not.Match(@"\b(F\d+|PageUp|PageDown|Ctrl|Shift|press)\b"));
    }
}
