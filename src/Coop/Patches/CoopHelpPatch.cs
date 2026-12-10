using System;
using BattleTech;
using BattleTech.Network.Server;
using BattleTech.UI;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// A popup that explains co-op, using the game's own popup (GenericPopupBuilder), shown once per battle when the
    /// first Mech activates in a co-op battle or the solo test (ShowCoopHelp). Any patch can call CoopHelp.Show.
    /// It is only a window on this player's screen: nothing in the battle changes.
    /// </summary>
    internal static class CoopHelp
    {
        static CombatGameState _shownFor;
        static readonly System.Reflection.MethodInfo AddButton = AccessTools.Method(typeof(GenericPopupBuilder), "AddButton");

        internal static void Show(string title, string body)
        {
            try
            {
                GenericPopupBuilder popup = GenericPopupBuilder.Create(title, CoopRules.LeftAligned(body));
                // AddButton(content, onPress, closeOnPress, hotkey): its last parameter is an InControl type, so by reflection.
                AddButton?.Invoke(popup, new object[] { "OK", null, true, null });
                popup.CancelOnEscape().AddFader().Render();
            }
            catch (Exception e)
            {
                Log.Error("could not show the co-op popup: " + title, e);
            }
        }

        internal static void OnActivate(MessageCenterMessage message)
        {
            try
            {
                CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
                if (combat == null || ReferenceEquals(combat, _shownFor)) return;
                int role;
                if (CyclePlayers.Active(combat)) role = 0;
                else if (combat.NetworkGameInstance != null && combat.NetworkGameInstance.IsCoopCombat)
                    role = CampaignSessionHost.Active != null ? 1 : Math.Max(2, Seats.NumberOf(CoopMenu.LocalId));
                else return;
                _shownFor = combat;
                bool waiting = role == 1 && Player2Seat.IsOpen(CampaignSessionHost.Active) && FixedLanceSplitPatch.ClientCount(CampaignSessionHost.Active) == 0;
                var s = CoopCore.Settings;
                if (waiting)
                {
                    // Hosting alone (every battle is joinable now): no popup in a single-player-feeling game, one chat line.
                    combat.MessageCenter.PublishMessage(new ChatMessage(string.Empty, CoopRules.JoinableLine(), localOrigin: false) { LocalOnly = true, SystemMessage = true });
                    Log.Info("co-op battle alone: joinable line posted");
                    return;
                }
                Show(role == 0 ? "Co-op solo test" : "Co-op", CoopRules.HelpText(role, waiting, role == 0 ? CyclePlayers.Count : Math.Max(2, CoopMenu.Players().Count)));
                Log.Info("co-op help shown (role " + role + (waiting ? ", waiting for Player 2" : "") + ")");
            }
            catch (Exception e)
            {
                Log.Error("co-op help failed", e);
            }
        }
    }

    [HarmonyPatch(typeof(CombatSelectionHandler), "Init")]
    internal static class CoopHelpPatch
    {
        static void Postfix(CombatGameState Combat)
        {
            if (!CoopCore.Settings.ShowCoopHelp || Combat?.MessageCenter == null) return;
            Combat.MessageCenter.RemoveSubscriber(MessageCenterMessageType.OnTurnActorActivate, CoopHelp.OnActivate);
            Combat.MessageCenter.AddSubscriber(MessageCenterMessageType.OnTurnActorActivate, CoopHelp.OnActivate);
        }
    }
}
