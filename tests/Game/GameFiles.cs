using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using NUnit.Framework;

/// <summary>
/// Where the mod under test and UCU's game code are; a [Test] is skipped when either is missing.
/// The co-op code lives in Shared and is compiled into CampaignCoop and CareerCoop: MOD_REPO picks which mod's repo
/// (its mod.json, TARGET_VERSION.txt, dist\ and bin\Release build) is checked. Default: the CampaignCoop folder beside Shared.
/// </summary>
public static class GameFiles
{
    public static readonly string SharedRoot = FindUp("build");
    public static readonly string RepoRoot = Environment.GetEnvironmentVariable("MOD_REPO")
        ?? Path.Combine(Path.GetDirectoryName(SharedRoot) ?? SharedRoot, "Mods.BattletechUCU.CampaignCoop");

    /// <summary>"Mods.BattletechUCU.CampaignCoop": the mod's csproj name (its folder, DLL and log name).</summary>
    public static string ModName =>
        Directory.Exists(RepoRoot) ? Path.GetFileNameWithoutExtension(Directory.GetFiles(RepoRoot, "*.csproj").FirstOrDefault() ?? "") : "";

    /// <summary>"CampaignCoop".</summary>
    public static string ShortName => ModName.Substring(ModName.LastIndexOf('.') + 1);

    public static string ModDll => Environment.GetEnvironmentVariable("MOD_DLL")
        ?? Path.Combine(RepoRoot, "bin", "Release", ModName + ".dll");

    public static string GameDll
    {
        get
        {
            string dir = Environment.GetEnvironmentVariable("UCU_DIR") ?? @"D:\Games\Steam\steamapps\common\BATTLETECH-UCU";
            return Path.Combine(dir, "BattleTech_Data", "Managed", "Assembly-CSharp.dll");
        }
    }

    public static string Missing =>
        !File.Exists(ModDll) ? "built mod not found at " + ModDll + " (build it with its build.ps1, or set MOD_REPO / MOD_DLL)"
        : !File.Exists(GameDll) ? "UCU's Assembly-CSharp.dll not found at " + GameDll + " (set UCU_DIR)"
        : null;

    /// <summary>The Shared repo's root: the first folder up from the test binaries that has <paramref name="marker"/> in it.</summary>
    static string FindUp(string marker)
    {
        string dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, marker))) dir = Path.GetDirectoryName(dir);
        return dir ?? AppContext.BaseDirectory;
    }
}
