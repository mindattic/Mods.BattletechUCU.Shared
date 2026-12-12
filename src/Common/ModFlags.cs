using System;

namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// On/off flags one BattletechUCU mod sets for the others, kept in the AppDomain (a plain bool, a type every mod
    /// shares) so mods find each other without referencing each other. A flag nobody set is off.
    /// </summary>
    public static class ModFlags
    {
        /// <summary>Skirmish co-op (SeamlessCoop's SkirmishCoop setting): a skirmish the host starts while hosting is a co-op battle.</summary>
        public const string SkirmishCoop = "BattletechUCU.Flag.SkirmishCoop";

        public static void Set(string flag) { try { AppDomain.CurrentDomain.SetData(flag, true); } catch { } }

        public static bool On(string flag)
        {
            try { return AppDomain.CurrentDomain.GetData(flag) is bool b && b; }
            catch { return false; }
        }
    }
}
