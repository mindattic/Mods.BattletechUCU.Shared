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
    /// every Mods\Mods.BattletechUCU.* folder with a mod.json, its version, and for ISMechs and ClanMechs the imported Mechs
    /// (imported\mech\*.json: count and a fingerprint of names and sizes). Read once; a folder that can't be read is left out.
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
                                var entry = new CoopRules.ModEntry { Name = Path.GetFileName(dir).Substring(Prefix.Length), Version = v.Success ? v.Groups[1].Value : "" };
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
                }
                catch (Exception e) { Log.Error("mod check: could not list the mods", e); }
                Log.Info("mod check: " + string.Join(", ", list.Select(m => m.Name + " " + m.Version + (m.Mechs > 0 ? " (" + m.Mechs + " imported Mechs)" : "")).ToArray()));
                return _mine = list;
            }
        }
    }
}
