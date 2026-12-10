using System;
using System.Diagnostics;
using System.Reflection;
using BattleTech;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Sends co-op information to the separate BattleLog mod (Mods.BattletechUCU.MechCommander.BattleLog) when it is installed: who
    /// commands each Mech (name and seat colour, so its lines read "Gideonkain's Atlas fires...") and co-op events
    /// such as a Mech changing hands. Neither mod references the other: this finds BattleLog's public
    /// <c>Mods.BattletechUCU.MechCommander.BattleLog.BattleLogApi</c> by name at runtime. If BattleLog isn't installed, isn't loaded
    /// or its API can't be read, nothing is sent and nothing else changes (owner, 2026-12-10).
    /// Contract (BattleLogApi, all public static):
    ///   void SetPlayerNames(string source, Func&lt;object, string&gt; playerOfActor)   actor -> player name, or null
    ///   void SetPlayerColours(string source, Func&lt;object, string&gt; colourOfActor) actor -> "RRGGBB", or null
    ///   void Post(string source, string line)                                     one line in the log
    /// </summary>
    internal static class BattleLogBridge
    {
        const string ApiType = "Mods.BattletechUCU.MechCommander.BattleLog.BattleLogApi";
        static string Source => CoopCore.ProductName;

        static MethodInfo _post;
        static bool _connected, _broken;
        static readonly Stopwatch Every = Stopwatch.StartNew();
        static int _tries;

        /// <summary>Looks for BattleLog every few seconds after the game starts (ModTek loads every mod first), up to a minute.</summary>
        internal static void Tick(GameInstance game)
        {
            if (_connected || _broken || _tries >= 12 || Every.ElapsedMilliseconds < 5000) return;
            Every.Restart();
            _tries++;
            try
            {
                Type api = Find();
                if (api == null) { if (_tries >= 12) Log.Info("BattleLog: not installed; nothing is sent to it"); return; }
                MethodInfo names = api.GetMethod("SetPlayerNames", new[] { typeof(string), typeof(Func<object, string>) });
                MethodInfo colours = api.GetMethod("SetPlayerColours", new[] { typeof(string), typeof(Func<object, string>) });
                _post = api.GetMethod("Post", new[] { typeof(string), typeof(string) });
                names?.Invoke(null, new object[] { Source, new Func<object, string>(PlayerName) });
                colours?.Invoke(null, new object[] { Source, new Func<object, string>(PlayerColour) });
                _connected = true;
                Log.Info("BattleLog found: sending player names" + (colours != null ? ", colours" : "") + (_post != null ? " and co-op events" : ""));
            }
            catch (Exception e)
            {
                _broken = true; _post = null;
                Log.Error("BattleLog: could not connect; nothing is sent to it", e);
            }
        }

        static Type Find()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType(ApiType, false);
                if (t != null) return t;
            }
            return null;
        }

        /// <summary>One line in the battle log, if BattleLog is there; otherwise nothing.</summary>
        internal static void Post(string line)
        {
            if (_post == null || string.IsNullOrEmpty(line)) return;
            try { _post.Invoke(null, new object[] { Source, line }); }
            catch (Exception e) { _post = null; Log.Error("BattleLog: posting failed; nothing more is sent", e); }
        }

        static CombatGameState Combat => UnityGameInstance.BattleTechGame?.Combat;

        /// <summary>The player commanding a lance Mech in a co-op battle (or the solo test), else null (BattleLog shows the pilot).</summary>
        static string PlayerName(object actor)
        {
            try
            {
                string owner = MechOwnership.OwnerIdOf(Combat, actor as AbstractActor);
                return owner == null ? null : CoopMenu.NameOf(owner);
            }
            catch { return null; }
        }

        static string PlayerColour(object actor)
        {
            try
            {
                int seat = MechOwnership.PlayerOf(Combat, actor as AbstractActor);
                return seat < 1 || !CoopCore.Settings.ShowOwnerColors ? null : CoopRules.ColourHex[(seat - 1) % CoopRules.ColourHex.Length];
            }
            catch { return null; }
        }
    }
}
