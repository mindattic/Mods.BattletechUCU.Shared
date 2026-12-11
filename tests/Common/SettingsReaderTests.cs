using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using Mono.Cecil;
using Mono.Cecil.Cil;
using NUnit.Framework;

/// <summary>The settings reader the mod uses instead of Newtonsoft.Json.</summary>
[TestFixture]
public class SettingsReaderTests
{
    [Test]
    public void ReadsStringsBoolsNumbersAndNull()
    {
        var v = SettingsReader.Parse(" { \"A\": true, \"b\" : false, \"N\": 600, \"S\": \"F5,F6\", \"Z\": null } ");
        Assert.That(v["A"], Is.EqualTo(true));
        Assert.That(v["B"], Is.EqualTo(false)); // case-insensitive
        Assert.That(v["N"], Is.EqualTo(600.0));
        Assert.That(v["S"], Is.EqualTo("F5,F6"));
        Assert.That(v["Z"], Is.Null);
    }

    [Test]
    public void ReadsEscapes() =>
        Assert.That(SettingsReader.Parse("{\"K\": \"Ctrl+Alt+F12 \\\"x\\\" \\u0041\\n\"}")["K"], Is.EqualTo("Ctrl+Alt+F12 \"x\" A\n"));

    [Test]
    public void EmptyObject() => Assert.That(SettingsReader.Parse("{}"), Is.Empty);

    [TestCase("")]
    [TestCase("{")]
    [TestCase("{\"A\" true}")]
    [TestCase("{\"A\": [1]}")]
    [TestCase("{\"A\": \"x}")]
    public void MalformedThrows(string json) => Assert.Throws<FormatException>(() => SettingsReader.Parse(json));

    public sealed class Sample { public bool On = true; public int Seconds = 5; public string Key = "F1"; }

    [Test]
    public void AppliesByNameAndReportsWhatItCouldNotUse()
    {
        var s = new Sample();
        var unused = SettingsReader.Apply(s, SettingsReader.Parse("{\"on\": false, \"Seconds\": 9, \"Key\": \"F2\", \"Nope\": 1, \"Seconds2\": true}"));
        Assert.That(s.On, Is.False);
        Assert.That(s.Seconds, Is.EqualTo(9));
        Assert.That(s.Key, Is.EqualTo("F2"));
        Assert.That(unused, Is.EquivalentTo(new[] { "Nope", "Seconds2" }));
    }

    [Test]
    public void WrongTypeIsIgnoredNotCrashed()
    {
        var s = new Sample();
        var unused = SettingsReader.Apply(s, SettingsReader.Parse("{\"On\": \"yes\", \"Seconds\": 1.5}"));
        Assert.That(s.On, Is.True);
        Assert.That(s.Seconds, Is.EqualTo(5));
        Assert.That(unused, Is.EquivalentTo(new[] { "On", "Seconds" }));
    }
}
