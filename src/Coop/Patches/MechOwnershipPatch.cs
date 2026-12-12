using System;
using System.Linq;
using System.Reflection;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Client;
using BattleTech.Network.Server;
using BattleTech.Network.Server.Sessions;
using BattleTech.UI;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// In battle, COOP > MECHS hands a Mech to a player (a click on that player's button).
    ///  - Co-op battle: the host clicks. The host changes UCU's co-op map and sends it to the guest the same way
    ///    UCU does when a player rejoins (the guest's game adopts any map the host sends), so both games agree.
    ///    Refused while a move is resolving or while that Mech is part-way through its turn.
    ///  - Solo test (ImpersonatePlayer): hands the Mech to the other pretend player.
    /// A loaded save starts from the usual split again (Mechs 1-2 host, 3-4 guest).
    /// </summary>
    internal static class MechOwnership
    {
        static readonly MethodInfo SendCoopState = AccessTools.Method(typeof(CampaignSessionHost), "SendRejoinCoopState");

        /// <summary>The Mech in a lance slot (0-based): UCU's slot binding in co-op, deploy order in the solo test.</summary>
        internal static AbstractActor ActorInSlot(CombatGameState combat, int slot)
        {
            if (CyclePlayers.Active(combat))
            {
                Team team = combat.LocalPlayerTeam;
                return team != null && slot >= 0 && slot < team.units.Count ? team.units[slot] : null;
            }
            CoopUnitMap map = combat.NetworkGameInstance?.CoopUnitMap;
            return map != null && map.GuidBySlot.TryGetValue(slot, out string guid) ? combat.FindActorByGUID(guid) : null;
        }

        /// <summary>The player id that controls a lance Mech (solo test: the host's id or the simulated guest's), or null.</summary>
        internal static string OwnerIdOf(CombatGameState combat, AbstractActor actor)
        {
            if (combat == null || actor == null) return null;
            if (CyclePlayers.Active(combat))
            {
                int p = CyclePlayers.PlayerOf(combat, actor);
                return p == 0 ? null : CyclePlayers.IdOf(p);
            }
            CoopUnitMap map = combat.NetworkGameInstance?.CoopUnitMap;
            if (map == null || !combat.NetworkGameInstance.IsCoopCombat) return null;
            return map.OwnersByUnitGuid.TryGetValue(actor.GUID, out string owner) ? owner : null;
        }

        /// <summary>
        /// Gives a lance Mech to a player. Co-op: host only, between moves; the new map goes to every guest the way UCU
        /// sends it to a rejoining player, so both games agree. Solo test: the pretend player.
        /// </summary>
        internal static bool Assign(CombatGameState combat, AbstractActor actor, string playerId)
        {
            Team team = combat?.LocalPlayerTeam;
            if (actor == null || team == null || actor.team != team || string.IsNullOrEmpty(playerId)) return false;
            string name = CoopMenu.NameOf(playerId);

            if (CyclePlayers.Active(combat))
            {
                int index = team.units.IndexOf(actor);
                int pretend = SimulatedGuest.PlayerOf(playerId);
                CyclePlayers.HandedOver[index] = pretend != 0 ? pretend : 1;
                Tell(combat, actor, name + " controls this Mech");
                Log.Info("solo test: " + actor.DisplayName + " given to " + name);
                BattleLogBridge.Post(name + " takes command of " + actor.DisplayName + ".");
                return true;
            }

            NetworkGameInstance net = combat.NetworkGameInstance;
            CoopUnitMap map = net?.CoopUnitMap;
            if (net == null || !net.IsCoopCombat || map == null) return false;
            CampaignSessionHost host = CampaignSessionHost.Active;
            if (host == null) { Tell(combat, actor, "Only the host can assign Mechs"); return false; }
            if (combat.StackManager != null && combat.StackManager.IsAnyOrderActive) { Tell(combat, actor, "Wait for the current move to finish"); return false; }
            if (actor.HasBegunActivation && !actor.HasActivatedThisRound) { Tell(combat, actor, "Finish this Mech's turn first"); return false; }
            int slot = map.GuidBySlot.Where(b => b.Value == actor.GUID).Select(b => b.Key).DefaultIfEmpty(-1).First();
            if (slot < 0 || slot >= map.SlotOwners.Count) { Tell(combat, actor, "This Mech isn't in the co-op lance"); return false; }
            if (map.SlotOwners[slot] == playerId) { Tell(combat, actor, name + " already controls this Mech"); return true; }

            map.SlotOwners[slot] = playerId;
            map.OwnersByUnitGuid[actor.GUID] = playerId;
            host.RecordLaunchSlots(map.SlotOwners.ToArray()); // a reconnecting player gets the Mechs they have now
            Player2Seat.UpdateRecord(r => { if (slot < r.LaunchOwners.Count) r.LaunchOwners[slot] = playerId; });
            foreach (NetworkSession s in FixedLanceSplitPatch.Clients(host)) SendCoopState.Invoke(host, new object[] { s, map });
            Tell(combat, actor, name + " controls this Mech");
            Log.Info("Mech " + (slot + 1) + " (" + actor.DisplayName + ") given to " + name + " (" + playerId + ")");
            BattleLogBridge.Post(name + " takes command of " + actor.DisplayName + ".");
            return true;
        }

        internal static void Tell(CombatGameState combat, AbstractActor actor, string text)
        {
            combat.MessageCenter.PublishMessage(new FloatieMessage(actor.GUID, actor.GUID, text, FloatieMessage.MessageNature.Neutral));
            combat.MessageCenter.PublishMessage(new RefreshPortraitsMessage());
        }

        /// <summary>1 = Player 1 (host), 2-4 = Players 2-4 by seat, 0 = not a co-op/test Mech. Same answer on every game.</summary>
        internal static int PlayerOf(CombatGameState combat, AbstractActor actor)
        {
            if (combat == null || actor == null) return 0;
            if (CyclePlayers.Active(combat)) return CyclePlayers.PlayerOf(combat, actor);
            NetworkGameInstance net = combat.NetworkGameInstance;
            CoopUnitMap map = net?.CoopUnitMap;
            if (net == null || !net.IsCoopCombat || map == null || map.SlotOwners.Count == 0) return 0;
            if (!map.OwnersByUnitGuid.TryGetValue(actor.GUID, out string owner)) return 0;
            int seat = Seats.NumberOf(owner);
            if (seat != 0) return seat;
            // Not seated yet (the seats message hasn't come): the host is Player 1, anyone else Player 2.
            bool mine = string.Equals(owner, map.LocalPlayerId, StringComparison.Ordinal);
            bool hostSide = CampaignSessionHost.Active != null;
            return mine == hostSide ? 1 : 2;
        }
    }

    /// <summary>Colours each lance portrait's border in its owner's colour (ShowOwnerColors; the seat's colour: P1 blue, P2 orange, P3 red, P4 green unless picked otherwise).</summary>
    [HarmonyPatch(typeof(CombatHUDPortrait), "LateUpdate")]
    internal static class OwnerColorPatch
    {
        static object[] _colours; // UnityEngine.Color per palette entry, made from the border's own colour type
        static readonly FieldInfo FrameField = AccessTools.Field(typeof(CombatHUDPortrait), "Frame");
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CombatHUDPortrait, object> Original =
            new System.Runtime.CompilerServices.ConditionalWeakTable<CombatHUDPortrait, object>();
        static bool _failed;

        static void Postfix(CombatHUDPortrait __instance)
        {
            if (!CoopCore.Settings.ShowOwnerColors || _failed || !CoopModes.OnForCurrentGame()) return; // co-op paused here: this mode's co-op mod isn't installed (CoopModes)
            try
            {
                object frame = FrameField?.GetValue(__instance);
                PropertyInfo color = frame?.GetType().GetProperty("color");
                if (color == null) return;
                CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
                string owner = MechOwnership.OwnerIdOf(combat, __instance.DisplayedActor);
                if (owner == null)
                {
                    if (Original.TryGetValue(__instance, out object was)) { color.SetValue(frame, was, null); Original.Remove(__instance); }
                    return;
                }
                if (!Original.TryGetValue(__instance, out _)) Original.Add(__instance, color.GetValue(frame, null));
                if (_colours == null)
                    _colours = Enumerable.Range(0, CoopRules.ColourHex.Length).Select(i =>
                    {
                        float[] rgb = CoopRules.Rgb(i);
                        return Activator.CreateInstance(color.PropertyType, rgb[0], rgb[1], rgb[2], 1f);
                    }).ToArray();
                int c = CoopMenu.ColourOf(owner, Math.Max(0, MechOwnership.PlayerOf(combat, __instance.DisplayedActor) - 1));
                color.SetValue(frame, _colours[c], null);
            }
            catch (Exception e)
            {
                _failed = true; // never spam: colours just stay off
                Log.Error("owner colours turned off", e);
            }
        }
    }
}
