using System;
using System.Reflection;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// The host's one-on-one crew chats reach the guest too (MirrorCrewChats).
    ///
    /// UCU's CampaignStoryMirror.OnStart sends a conversation to the guest only when it is a group (story) conversation;
    /// for a one-on-one chat (SimGameConversationManager.BeginCharacterConversation) it only sets the host's activity.
    /// Telling it the chat is a group conversation makes UCU send it the same way: the guest replays it on their ship,
    /// clicks through at their own pace, and sees the host's replies. It plays there as a dialogue with no title card
    /// (the header is empty), without the camera move to the crew member. Only the host sends; the conversation itself
    /// still runs as a one-on-one chat on the host's screen (this changes only what the mirror is told).
    /// </summary>
    [HarmonyPatch]
    internal static class CrewChatMirrorPatch
    {
        // CampaignStoryMirror is internal to UCU: reached by name.
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.Network.Server.CampaignStoryMirror"), "OnStart");

        static void Prefix(ref bool isGroup)
        {
            try
            {
                if (isGroup || !CoopRules.MirrorAsStory(isGroup, CoopCore.Settings.MirrorCrewChats)) return;
                isGroup = true;
                Log.Info("crew chat started: sent to the guest like a story conversation");
            }
            catch (Exception e)
            {
                Log.Error("could not send the crew chat to the guest; UCU's behaviour applies", e);
            }
        }
    }
}
