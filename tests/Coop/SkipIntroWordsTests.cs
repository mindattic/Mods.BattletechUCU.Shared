using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class SkipIntroWordsTests
{
    [Test]
    public void OffWordsAreUcusOwn()
    {
        Assert.That(new[] { "0", "false", "OFF" }.All(CoopRules.IsOffWord), Is.True);
        Assert.That(new[] { "1", "true", "on", "" }.Any(CoopRules.IsOffWord), Is.False);
    }
}
