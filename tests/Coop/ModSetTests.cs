using System.Collections.Generic;
using Mods.BattletechUCU.Coop;
using NUnit.Framework;

namespace Mods.BattletechUCU.Shared.Tests
{
    /// <summary>The host-to-guest check that both players have the same BattletechUCU mods and imported Mechs (MAT-T622).</summary>
    public class ModSetTests
    {
        static CoopRules.ModEntry M(string name, string version, int mechs = 0, string hash = "") =>
            new CoopRules.ModEntry { Name = name, Version = version, Mechs = mechs, Hash = hash };

        [Test]
        public void AModSetSurvivesTheTrip()
        {
            var sent = new List<CoopRules.ModEntry> { M("BattleMechs", "2.4.5-5B", 3399, "a1b2c3d4"), M("Weapons", "2.4.5-5B") };
            List<CoopRules.ModEntry> got = CoopRules.DecodeModSet(CoopRules.EncodeModSet(sent));
            Assert.That(got.Count, Is.EqualTo(2));
            Assert.That(got[0].Name, Is.EqualTo("BattleMechs"), "sent sorted by name");
            Assert.That(got[0].Mechs, Is.EqualTo(3399));
            Assert.That(got[0].Hash, Is.EqualTo("a1b2c3d4"));
            Assert.That(got[1].Name, Is.EqualTo("Weapons"));
            Assert.That(CoopRules.DecodeModSet("ccoop|hello|v1|x|y"), Is.Null);
        }

        [Test]
        public void AModsNameComesFromItsFolderWithOrWithoutTheRelease()
        {
            Assert.That(CoopRules.ModFolderName("BattleMechs.2.4.6-5B"), Is.EqualTo("BattleMechs"));
            Assert.That(CoopRules.ModFolderName("CampaignCoop.2.4.10-5B"), Is.EqualTo("CampaignCoop"));
            Assert.That(CoopRules.ModFolderName("BattleMechs"), Is.EqualTo("BattleMechs"), "an install from before the release was in the folder");
            Assert.That(CoopRules.ModFolderName("Some.Thing"), Is.EqualTo("Some.Thing"));
        }

        [Test]
        public void TheSameModsSayNothing()
        {
            var a = new List<CoopRules.ModEntry> { M("BattleMechs", "v", 5, "h"), M("Weapons", "v") };
            var b = new List<CoopRules.ModEntry> { M("Weapons", "v"), M("BattleMechs", "v", 5, "h") };
            Assert.That(CoopRules.ModSetMismatchText(a, b), Is.Null);
        }

        [Test]
        public void EveryDifferenceIsNamed()
        {
            var host = new List<CoopRules.ModEntry> { M("Weapons", "v1"), M("BattleMechs", "v1", 3399, "h"), M("CareerCoop", "v1") };
            var mine = new List<CoopRules.ModEntry> { M("BattleMechs", "v2"), M("CareerCoop", "v2"), M("BattleLog", "v1") };
            string text = CoopRules.ModSetMismatchText(host, mine);
            Assert.That(text, Does.Contain("Weapons: the host has it, you don't."));
            Assert.That(text, Does.Contain("BattleMechs: the host has v1, you have v2."));
            Assert.That(text, Does.Contain("BattleMechs: the host has 3,399 Mechs imported, you have no Mechs."));
            Assert.That(text, Does.Contain("CareerCoop: the host has v1, you have v2."));
            Assert.That(text, Does.Contain("BattleLog: you have it, the host doesn't."));
            Assert.That(text, Does.Not.Contain("'Mech"));
        }

        [Test]
        public void AMissingMechModelFolderIsNamedAndAnExtraOneIsNot()
        {
            var host = new List<CoopRules.ModEntry> { M("BattleMechs", "v", 5, "h"), M("CAB-IS-CivilWar", "models"), M("CAB-3025", "models") };
            var mine = new List<CoopRules.ModEntry> { M("BattleMechs", "v", 5, "h"), M("CAB-3025", "models"), M("CAB-Clan-Modern", "models") };
            string text = CoopRules.ModSetMismatchText(host, mine);
            Assert.That(text, Does.Contain("CAB-IS-CivilWar (Mech models): the host has it, you don't."));
            Assert.That(text, Does.Not.Contain("CAB-Clan-Modern"), "a model folder only the guest has does no harm");
            Assert.That(CoopRules.ModSetMismatchText(host, new List<CoopRules.ModEntry>(host) { M("CAB-Clan-Modern", "models") }), Is.Null);
        }
    }
}
