using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Mods.BattletechUCU.MechCommander.Coop;
using Mods.BattletechUCU.MechCommander.Shared;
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

/// <summary>
/// What gets shipped: mod.json, the built DLL and the zip in dist/ agree, and the DLL needs nothing UCU doesn't have.
/// Ignored unless the built mod is found (run build.ps1 or test.ps1).
/// </summary>
[TestFixture]
public class PackageTests
{
    static string Root => GameFiles.RepoRoot;
    static string ModJson => File.ReadAllText(Path.Combine(Root, "mod.json"));

    [SetUp]
    public void NeedsBuiltMod()
    {
        if (!File.Exists(GameFiles.ModDll)) Assert.Ignore("built mod not found at " + GameFiles.ModDll + " (run build.ps1 or set MOD_DLL)");
    }

    static string Section(string json, string name)
    {
        int at = json.IndexOf("\"" + name + "\"", StringComparison.Ordinal);
        int open = json.IndexOf('{', at), depth = 0;
        for (int i = open; i < json.Length; i++)
        {
            if (json[i] == '{') depth++;
            else if (json[i] == '}' && --depth == 0) return json.Substring(open, i - open + 1);
        }
        throw new FormatException("no " + name + " object");
    }

    static string Top(string json, string key) => Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"").Groups[1].Value;

    /// <summary>ModSettings' fields and their defaults, read from the built DLL (the field initialisers in its constructor).</summary>
    static Dictionary<string, (string type, object value)> CodeDefaults()
    {
        TypeDefinition t = ModuleDefinition.ReadModule(GameFiles.ModDll).GetType("Mods.BattletechUCU.MechCommander.Coop.ModSettings");
        var result = t.Fields.Where(f => f.IsPublic && !f.IsStatic).ToDictionary(f => f.Name, f => (type: f.FieldType.FullName, value: f.FieldType.FullName == "System.Boolean" ? (object)false : f.FieldType.FullName == "System.Int32" ? (object)0 : null));
        var ins = t.Methods.Single(m => m.IsConstructor && !m.IsStatic).Body.Instructions;
        for (int i = 1; i < ins.Count; i++)
        {
            if (ins[i].OpCode != OpCodes.Stfld || !(ins[i].Operand is FieldReference f) || !result.ContainsKey(f.Name)) continue;
            Instruction v = ins[i - 1];
            object value = v.OpCode == OpCodes.Ldstr ? v.Operand
                : v.OpCode == OpCodes.Ldnull ? null
                : v.OpCode.Name.StartsWith("ldc.i4") ? (object)LdcValue(v) : "?";
            if (result[f.Name].type == "System.Boolean" && value is int b) value = b != 0;
            result[f.Name] = (result[f.Name].type, value);
        }
        return result;
    }

    static int LdcValue(Instruction v)
    {
        if (v.Operand is int n) return n;
        if (v.Operand is sbyte s) return s;
        return v.OpCode == OpCodes.Ldc_I4_M1 ? -1 : int.Parse(v.OpCode.Name.Substring("ldc.i4.".Length));
    }

    [Test]
    public void EveryShippedSettingIsARealSettingWithTheCodesDefault()
    {
        var shipped = SettingsReader.Parse(Section(ModJson, "Settings"));
        var code = CodeDefaults();
        Assert.That(shipped.Keys, Is.EquivalentTo(code.Keys), "mod.json Settings and ModSettings fields differ");
        foreach (var kv in shipped)
        {
            object expected = code[kv.Key].value;
            object actual = kv.Value is double d ? (object)(int)d : kv.Value;
            Assert.That(actual, Is.EqualTo(expected), "mod.json " + kv.Key + " differs from the code's default");
        }
    }

    [Test]
    public void VersionsAgree()
    {
        // The mod's version is always the UCU release it is built for: TARGET_VERSION.txt's first line ("2.4.3-5B").
        string ucu = File.ReadAllLines(Path.Combine(Root, "TARGET_VERSION.txt"))[0].Trim();
        Assert.That(ucu, Does.Match(@"^\d+\.\d+\.\d+-\w+$"), "TARGET_VERSION.txt starts with a UCU release like 2.4.3-5B");
        Assert.That(Top(ModJson, "Version"), Is.EqualTo(ucu), "mod.json Version is the UCU release");
        Assert.That(File.ReadAllText(Path.Combine(GameFiles.SharedRoot, "build", "Mod.targets")), Does.Contain("<Version>$(UcuRelease)</Version>"), "the build takes the version from TARGET_VERSION.txt");
        AssemblyDefinition dll = ModuleDefinition.ReadModule(GameFiles.ModDll).Assembly;
        Assert.That(dll.Name.Version, Is.EqualTo(new Version(ucu.Split('-')[0] + ".0")));
        var info = dll.CustomAttributes.First(a => a.AttributeType.Name == "AssemblyInformationalVersionAttribute");
        Assert.That(info.ConstructorArguments[0].Value, Is.EqualTo(ucu), "the DLL's informational version (shown in game) is the UCU release");
        Assert.That(Top(ModJson, "DLL"), Is.EqualTo(Path.GetFileName(GameFiles.ModDll)));
    }

    [Test]
    public void TheDllNeedsOnlyWhatUcuHas()
    {
        var allowed = new[] { "mscorlib", "System", "System.Core", "netstandard", "Assembly-CSharp", "0Harmony", "UnityEngine", "UnityEngine.CoreModule", "UnityEngine.IMGUIModule", "UnityEngine.TextRenderingModule", "UnityEngine.UIModule", "UnityEngine.UI", "Unity.TextMeshPro" };
        var refs = ModuleDefinition.ReadModule(GameFiles.ModDll).AssemblyReferences.Select(r => r.Name).ToArray();
        Assert.That(refs.Except(allowed), Is.Empty, "references: " + string.Join(", ", refs));
        Assert.That(refs, Does.Not.Contain("Newtonsoft.Json"), "a fixed Newtonsoft.Json version could fail to load in UCU");
    }

    static string[] Shape(ModuleDefinition m) =>
        m.GetTypes().SelectMany(t => t.Methods.Select(x => t.FullName + "::" + x.Name + "(" + string.Join(",", x.Parameters.Select(p => p.ParameterType.FullName)) + ")"))
         .OrderBy(x => x, StringComparer.Ordinal).ToArray();

    [Test]
    public void ReleaseZipMatchesThisBuild()
    {
        string version = Top(ModJson, "Version");
        // Named by the UCU release: mod.json "2.4.3-5B" ships as MechCommander.CampaignCoop.2.4.3-5B.zip, and is dist\'s only file.
        string name = GameFiles.ModName, zipName = "MechCommander." + GameFiles.ShortName + "." + version + ".zip";
        string zip = Path.Combine(Root, "dist", zipName);
        if (!File.Exists(zip)) Assert.Fail("dist\\" + zipName + " is missing: every build writes it (Shared build\\Mod.targets, target Package)");
        Assert.That(Directory.GetFiles(Path.Combine(Root, "dist")).Select(Path.GetFileName), Is.EqualTo(new[] { zipName }), "dist holds only this release's zip");
        using var archive = ZipFile.OpenRead(zip);
        var names = archive.Entries.Select(e => e.FullName).ToArray();
        Assert.That(names, Does.Contain(name + "/" + name + ".dll"));
        Assert.That(names, Does.Contain(name + "/mod.json"));
        Assert.That(names.All(n => n.StartsWith(name + "/", StringComparison.Ordinal)), Is.True, "everything sits in the mod's folder");
        using (var r = new StreamReader(archive.GetEntry(name + "/mod.json").Open()))
            Assert.That(r.ReadToEnd(), Is.EqualTo(ModJson), "zip mod.json differs from the repo's");
        using var ms = new MemoryStream();
        using (var s = archive.GetEntry(name + "/" + name + ".dll").Open()) s.CopyTo(ms);
        // Not byte-for-byte (a build on another PC embeds other paths): same version and the same code shape.
        ms.Position = 0;
        ModuleDefinition zipped = ModuleDefinition.ReadModule(ms), built = ModuleDefinition.ReadModule(GameFiles.ModDll);
        Assert.That(zipped.Assembly.Name.Version, Is.EqualTo(built.Assembly.Name.Version), "zip DLL version");
        Assert.That(Shape(zipped), Is.EqualTo(Shape(built)), "zip DLL has different types or methods than this build");
        Assert.That(zipped.AssemblyReferences.Select(r => r.Name), Is.EquivalentTo(built.AssemblyReferences.Select(r => r.Name)), "zip DLL references");
    }
}
