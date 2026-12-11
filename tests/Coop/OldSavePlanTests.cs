using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class OldSavePlanTests
{
    [Test]
    public void ASeamlessCoopSavesPlanStillLoads()
    {
        string tag = CoopRules.PlanTag(new[] { SlotOwner.Guest, SlotOwner.Player3, SlotOwner.Host, SlotOwner.Player4 });
        Assert.That(tag, Does.StartWith(CoopRules.PlanTagPrefix));
        string old = CoopRules.OldPlanTagPrefix + tag.Substring(CoopRules.PlanTagPrefix.Length);
        Assert.That(CoopRules.ReadPlanTag(new[] { "other", old }), Is.EqualTo(CoopRules.ReadPlanTag(new[] { tag })));
        Assert.That(CoopRules.IsPlanTag(old) && CoopRules.IsPlanTag(tag) && !CoopRules.IsPlanTag("x"), Is.True);
    }
}
