using System.Collections.Generic;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

namespace Mods.BattletechUCU.Shared.Tests
{
    public class ShopAmmoRulesTests
    {
        static readonly Dictionary<string, List<string>> Boxes = new Dictionary<string, List<string>>
        {
            ["AC10"] = new List<string> { "Ammo_AmmunitionBox_Generic_AC10" },
            ["LB10X"] = new List<string> { "Ammo_AmmunitionBox_LB10X-ARMORY" },
            ["SRM"] = new List<string> { "Ammo_AmmunitionBox_SRM-OTHERMOD", "Ammo_AmmunitionBox_Generic_SRM" },
        };

        [Test]
        public void AShopSellingACannonAlsoSellsItsAmmo()
        {
            Assert.That(ShopAmmoRules.BoxesToAdd(new[] { "AC10" }, new string[0], Boxes), Is.EqualTo(new[] { "Ammo_AmmunitionBox_Generic_AC10" }));
        }

        [Test]
        public void AmmoAlreadyOnSaleIsNotAddedTwice()
        {
            Assert.That(ShopAmmoRules.BoxesToAdd(new[] { "AC10", "AC10" }, new[] { "AC10" }, Boxes), Is.Empty);
        }

        [Test]
        public void EnergyWeaponsNeedNoAmmo()
        {
            Assert.That(ShopAmmoRules.BoxesToAdd(new[] { "NotSet", "", null }, new string[0], Boxes), Is.Empty);
        }

        [Test]
        public void ModAmmoIsUsedWhenThePlainGameHasNone()
        {
            Assert.That(ShopAmmoRules.BoxesToAdd(new[] { "LB10X" }, new string[0], Boxes), Is.EqualTo(new[] { "Ammo_AmmunitionBox_LB10X-ARMORY" }));
        }

        [Test]
        public void ThePlainGamesBoxIsPreferred()
        {
            Assert.That(ShopAmmoRules.BoxesToAdd(new[] { "SRM" }, new string[0], Boxes), Is.EqualTo(new[] { "Ammo_AmmunitionBox_Generic_SRM" }));
        }

        [Test]
        public void OneBoxPerCategoryForManyWeapons()
        {
            Assert.That(ShopAmmoRules.BoxesToAdd(new[] { "SRM", "AC10", "SRM", "LB10X" }, new string[0], Boxes).Count, Is.EqualTo(3));
        }
    }
}
