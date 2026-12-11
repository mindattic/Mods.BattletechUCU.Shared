using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop
{
    /// <summary>
    /// This PC's BattletechUCU mods, for the host-to-guest check that both players have the same ones (CoopRules.ModSetMismatchText):
    /// every Mods\Mods.BattletechUCU.* folder with a mod.json, its version, for BattleMechs the imported Mechs
    /// (imported\mech\*.json: count and a fingerprint of names and sizes), and every Mech model folder (Mods\CAB-*) the
    /// imported Mechs load their models from: a guest without one hangs when such a Mech appears.
    /// Read once; a folder that can't be read is left out.
    /// </summary>
    internal static class ModSet
    {
        const string Prefix = "Mods.BattletechUCU.";
        static readonly Regex VersionField = new Regex("\"Version\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase);
        static List<CoopRules.ModEntry> _mine;

        internal static List<CoopRules.ModEntry> Mine
        {
            get
            {
                if (_mine != null) return _mine;
                var list = new List<CoopRules.ModEntry>();
                try
                {
                    string modsDir = Path.GetDirectoryName((CoopCore.ModDirectory ?? "").TrimEnd('\\', '/'));
                    if (!string.IsNullOrEmpty(modsDir) && Directory.Exists(modsDir))
                        foreach (string dir in Directory.GetDirectories(modsDir, Prefix + "*").OrderBy(d => d, StringComparer.Ordinal))
                        {
                            try
                            {
                                string json = Path.Combine(dir, "mod.json");
                                if (!File.Exists(json)) continue;
                                Match v = VersionField.Match(File.ReadAllText(json));
                                var entry = new CoopRules.ModEntry { Name = CoopRules.ModFolderName(Path.GetFileName(dir).Substring(Prefix.Length)), Version = v.Success ? v.Groups[1].Value : "" };
                                string mechs = Path.Combine(Path.Combine(dir, "imported"), "mech");
                                if (Directory.Exists(mechs))
                                {
                                    var files = Directory.GetFiles(mechs, "*.json").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal).ToArray();
                                    entry.Mechs = files.Length;
                                    uint h = 2166136261;
                                    foreach (string f in files)
                                        foreach (char c in Path.GetFileName(f).ToLowerInvariant() + "/" + new FileInfo(f).Length + ";")
                                        { h ^= c; h *= 16777619; }
                                    entry.Hash = files.Length == 0 ? "" : h.ToString("x8");
                                }
                                list.Add(entry);
                            }
                            catch (Exception e) { Log.Error("mod check: could not read " + dir, e); }
                        }
                    if (!string.IsNullOrEmpty(modsDir) && Directory.Exists(modsDir)) list.AddRange(ModelFolders(modsDir));
                }
                catch (Exception e) { Log.Error("mod check: could not list the mods", e); }
                Log.Info("mod check: " + string.Join(", ", list.Select(m => m.Name + " " + m.Version + (m.Mechs > 0 ? " (" + m.Mechs + " imported Mechs)" : "")).ToArray()));
                return _mine = list;
            }
        }

        static readonly Regex BundlesField = new Regex("\"Bundles\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
        static readonly Regex Quoted = new Regex("\"([^\"]+)\"");

        /// <summary>
        /// The Mech model folders (Mods\CAB-*) this PC has: the ones its imported Mechs use (imported\credits.json "Bundles")
        /// when it has an import, else every one in Mods. Each is listed by name; a missing one simply isn't listed.
        /// </summary>
        static IEnumerable<CoopRules.ModEntry> ModelFolders(string modsDir)
        {
            var used = new List<string>();
            foreach (string credits in Directory.GetDirectories(modsDir, Prefix + "*").Select(d => Path.Combine(Path.Combine(d, "imported"), "credits.json")).Where(File.Exists))
            {
                Match m = BundlesField.Match(File.ReadAllText(credits));
                if (m.Success) used.AddRange(Quoted.Matches(m.Groups[1].Value).Cast<Match>().Select(q => q.Groups[1].Value));
            }
            var names = used.Count > 0 ? used.Distinct(StringComparer.OrdinalIgnoreCase)
                : Directory.GetDirectories(modsDir, "CAB-*").Select(Path.GetFileName);
            foreach (string n in names.OrderBy(n => n, StringComparer.Ordinal))
                if (CoopRules.IsModelFolder(n) && Directory.Exists(Path.Combine(modsDir, n)))
                    yield return new CoopRules.ModEntry { Name = n, Version = "models" };
        }
    }
}
