using System;
using BattleTech;
using BattleTech.UI;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Solo test of a co-op battle (mod.json "ImpersonatePlayer": true). With no real co-op battle running, you play
    /// "Player 1" (Mechs 1-2) or "Player 2 (impersonated)" (Mechs 3-4). Click PLAY AS PLAYER 2 / 1 under the players list (or
    /// COOP > OPTIONS > ACTING AS) to switch. The other player's Mechs can't be selected, are skipped by
    /// next/previous, and their portraits carry that player's name: UCU's own co-op display, the same thing your
    /// friend's Mechs show in a real co-op battle. The battle itself is still single player, so nothing is sent
    /// anywhere and saves are normal.
    ///
    /// A Mech's lance slot is its position among your team's units: the player lance spawns in lance order.
    /// </summary>
    internal static class CyclePlayers
    {
        internal static int ActingPlayer = 1;

        /// <summary>Solo test: Mechs handed to another pretend player (COOP > MECHS) (team index -> 1-4).</summary>
        internal static readonly System.Collections.Generic.Dictionary<int, int> HandedOver = new System.Collections.Generic.Dictionary<int, int>();

        internal static bool Active(CombatGameState combat)
        {
            if (!CoopCore.Settings.ImpersonatePlayer || combat == null) return false;
            var net = combat.NetworkGameInstance;
            return net == null || !net.IsCoopCombat; // a real co-op battle uses UCU's real ownership
        }

        /// <summary>How many players the solo test has: you plus the pretend ones (2-4).</summary>
        internal static int Count => 1 + SimulatedGuest.Count;

        /// <summary>The player (1-4) for a Mech on your team, 0 for anything else. A Mech planned for nobody here is Player 1's.</summary>
        internal static int PlayerOf(CombatGameState combat, AbstractActor actor)
        {
            Team team = combat?.LocalPlayerTeam;
            if (actor == null || team == null || actor.team != team) return 0;
            int p = CoopRules.PretendPlayerOf(team.units.IndexOf(actor), HandedOver);
            return p > Count ? 1 : p;
        }

        internal static string NameOf(int player) => player >= 2 ? SimulatedGuest.HandleOf(player) : "P1";

        /// <summary>The player id a pretend player number stands for: you for 1, the pretend id for 2-4.</summary>
        internal static string IdOf(int player) => player >= 2 ? SimulatedGuest.IdOf(player) : CoopMenu.LocalId;

        /// <summary>The id whose clicks yours count as: you, or the pretend player you're acting as.</summary>
        internal static string ActingId => CoopCore.Settings.ImpersonatePlayer && ActingPlayer >= 2 && ActingPlayer <= Count ? SimulatedGuest.IdOf(ActingPlayer) : CoopMenu.LocalId;

        // UnityEngine.Input lives in a module the mod doesn't reference: GetKeyDown(string) by name.
        static readonly System.Reflection.MethodInfo KeyDown =
            Type.GetType("UnityEngine.Input, UnityEngine.InputLegacyModule")?.GetMethod("GetKeyDown", new[] { typeof(string) });

        /// <summary>
        /// Every frame (Invite.Tick): with Impersonate Player on, F1-F4 make you P1-P4 (owner, 2026-12-11: the one
        /// exception to "no hotkeys", for the solo test only). On the ship and in battle, like COOP > OPTIONS >
        /// ACTING AS. F1-F4 are free in BATTLETECH (its bindings use no F-keys; its debug keys are F5-F12 on the ship);
        /// Page Up / Page Down are the camera's tilt and are never used.
        /// </summary>
        internal static void TickKeys()
        {
            if (!CoopCore.Settings.ImpersonatePlayer || KeyDown == null) return;
            try
            {
                for (int n = 1; n <= LanceSplit.MaxPlayers; n++)
                    if ((bool)KeyDown.Invoke(null, new object[] { "f" + n })) { SetActing(n, "F" + n); return; }
            }
            catch (Exception e) { Log.Error("F1-F4 player keys failed", e); }
        }

        /// <summary>Become pretend player n (1 = you, P1). False if there is no such player.</summary>
        internal static bool SetActing(int n, string how)
        {
            if (!CoopCore.Settings.ImpersonatePlayer || n < 1 || n > Count || n == ActingPlayer) return false;
            ActingPlayer = n;
            Log.Info("acting as " + NameOf(n) + " (" + how + ")");
            BattleLogBridge.Post(CoopRules.SwitchedPlayerLine(NameOf(n))); // the owner, 2026-12-11: every switch shows in the battle log
            CoopMenu.PlayersChanged();
            return true;
        }

        /// <summary>Solo test in battle: become the other pretend player (the players list's PLAY AS button).</summary>
        internal static void Switch()
        {
            if (!Active(UnityGameInstance.BattleTechGame?.Combat)) return;
            ActingPlayer = CoopRules.NextPlayer(ActingPlayer, Count);
            Log.Info("cycle players: now acting as " + NameOf(ActingPlayer) + " (Mechs " + CoopRules.SlotsText(LanceSplit.Seat(ActingPlayer)) + ")");
            BattleLogBridge.Post(CoopRules.SwitchedPlayerLine(NameOf(ActingPlayer)));
        }
    }

    /// <summary>Each battle starts fresh: Player 1, no hand-overs, no mod win pending.</summary>
    [HarmonyPatch(typeof(CombatSelectionHandler), "Init")]
    internal static class BattleStartPatch
    {
        static void Postfix()
        {
            CyclePlayers.ActingPlayer = 1;
            CyclePlayers.HandedOver.Clear();
            WinMission.WonByMod = false;
        }
    }

    [HarmonyPatch(typeof(CombatSelectionHandler), "IsOtherPlayersUnit")]
    internal static class CyclePlayersOwnershipPatch
    {
        static void Postfix(AbstractActor actor, ref bool __result)
        {
            if (__result) return;
            CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
            if (!CyclePlayers.Active(combat)) return;
            int owner = CyclePlayers.PlayerOf(combat, actor);
            if (owner != 0 && owner != CyclePlayers.ActingPlayer) __result = true;
        }
    }

    /// <summary>UCU's OwnerNameOf reads the real co-op map, which a single-player battle doesn't have.</summary>
    [HarmonyPatch(typeof(CombatSelectionHandler), "OwnerNameOf")]
    internal static class CyclePlayersNamePatch
    {
        static bool Prefix(AbstractActor actor, ref string __result)
        {
            CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
            if (!CyclePlayers.Active(combat)) return true; // real co-op or test mode off: UCU's own code
            int owner = CyclePlayers.PlayerOf(combat, actor);
            __result = owner != 0 && owner != CyclePlayers.ActingPlayer ? CyclePlayers.NameOf(owner) : null;
            return false;
        }
    }
}
