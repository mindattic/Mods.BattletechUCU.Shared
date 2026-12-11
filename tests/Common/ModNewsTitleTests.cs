using Mods.BattletechUCU.Shared;
using NUnit.Framework;

public class ModNewsTitleTests
{
    [Test]
    public void TheTitleIsBattletechUcuNews() => Assert.That(ModNewsText.Title, Is.EqualTo("BATTLETECH UCU NEWS"));
}
