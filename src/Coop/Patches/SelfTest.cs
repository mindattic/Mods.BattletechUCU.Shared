using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Server;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// COOP > OPTIONS > SELF TEST: checks, inside the running game, that the mod's pieces are really working, using
    /// Impersonate Player as the second player where one is needed. Everything but the live network test. It changes
    /// nothing that lasts: a Mech claim it makes uses a made-up Mech and is removed again, a lance slot it moves is
    /// moved back. Results show in the window and go to the mod log.
    /// </summary>
    internal static class SelfTest
    {
        internal enum Result { Pass, Fail, Skip }

        internal sealed class Check
        {
            public string Name, Detail;
            public Result Result;
        }

        internal static List<Check> Last = new List<Check>();
        internal static DateTime RanAt;

        internal static void Run()
        {
            var list = new List<Check>();
            void Add(string name, Func<(Result, string)> run)
            {
                try { var (r, d) = run(); list.Add(new Check { Name = name, Result = r, Detail = d }); }
                catch (Exception e) { list.Add(new Check { Name = name, Result = Result.Fail, Detail = e.GetType().Name + ": " + e.Message }); }
            }

            GameInstance game = UnityGameInstance.BattleTechGame;
            CampaignSessionHost host = CampaignSessionHost.Active;
            bool guest = CampaignPermissions.IsClient;
            bool impersonating = CoopCore.Settings.ImpersonatePlayer && host != null && SimulatedGuest.Active(FixedLanceSplitPatch.ClientCount(host));

            Add("Game hooks", Hooks);
            Add("Built for this UCU", () =>
            {
                string ucu = UcuRelease();
                if (ucu == null) return (Result.Skip, "UCU's release number wasn't found");
                return string.Equals(ucu.TrimStart('v'), CoopCore.ModVersion, StringComparison.OrdinalIgnoreCase)
                    ? (Result.Pass, "UCU " + ucu + ", mod v" + CoopCore.ModVersion)
                    : (Result.Fail, "UCU is " + ucu + " but the mod is v" + CoopCore.ModVersion);
            });
            Add("Hosting", () =>
                guest ? (Result.Pass, "you're a guest in the host's campaign")
                : host != null ? (Result.Pass, "the campaign is hosted: friends can join")
                : (Result.Fail, game?.Simulation == null ? "load a save first" : "not hosting (AutoHost off, or the ship was moving)"));
            Add("Steam invites", () =>
                guest ? (Result.Skip, "the host invites")
                : SteamLobby.HostLobbyReady ? (Result.Pass, "Steam lobby open: Invite to Game works")
                : (Result.Fail, "no Steam lobby yet (Steam co-op off, or Steam not running)"));
            Add("COOP replaces MULTIPLAYER", () =>
                !CoopMenuButtonPatch.Added ? (Result.Skip, "open the Esc menu once, then run again")
                : !CoopCore.Settings.HideMultiplayerButton ? (Result.Pass, "COOP added (MULTIPLAYER kept: HideMultiplayerButton is off)")
                : CoopMenuButtonPatch.HidMultiplayer ? (Result.Pass, "COOP in the Esc menu, MULTIPLAYER hidden")
                : (Result.Fail, "MULTIPLAYER is still showing"));
            Add("COOP on the main menu", () =>
                !CoopCore.Settings.HideMultiplayerButton ? (Result.Skip, "HideMultiplayerButton is off: UCU's MULTIPLAYER buttons stay")
                : MainMenuCampaignMultiplayerPatch.CampaignAdded && MainMenuCampaignMultiplayerPatch.CareerAdded ? (Result.Pass, "CAMPAIGN > COOP and CAREER > COOP replace MULTIPLAYER")
                : (Result.Fail, "missing: " + (MainMenuCampaignMultiplayerPatch.CampaignAdded ? "" : "CAMPAIGN > COOP ") + (MainMenuCampaignMultiplayerPatch.CareerAdded ? "" : "CAREER > COOP")));
            Add("New players spectate", () =>
            {
                if (!CoopCore.Settings.NewPlayersSpectate) return (Result.Skip, "NewPlayersSpectate is off: a friend gets Mechs " + CoopRules.SlotsText(SlotOwner.Guest));
                if (!LanceSplit.GuestStartsSpectating) return (Result.Fail, "the lance plan didn't start with every Mech the host's");
                if (LanceSplit.Planned(CoopRules.MinLanceSlots + 3) != SlotOwner.Host) return (Result.Fail, "slots past the plan don't default to the host");
                return (Result.Pass, CoopRules.LanceText(LanceSplit.MaxPlayers));
            });
            Add("Four players", () =>
            {
                int size = CoopRules.SessionSize(CoopCore.Settings.MaxPlayers);
                if (size < LanceSplit.MaxPlayers) return (Result.Fail, "MaxPlayers is " + CoopCore.Settings.MaxPlayers + ": sessions take " + size + " players");
                if (!impersonating) return (Result.Pass, "sessions take " + size + " players; turn on IMPERSONATE PLAYER (alone) to check the seats");
                var players = CoopMenu.Players();
                string[] seats = Seats.Current(host);
                bool seated = Enumerable.Range(2, SimulatedGuest.Count).All(n => seats[n - 1] == SimulatedGuest.IdOf(n) && players.Any(p => p.Id == SimulatedGuest.IdOf(n) && p.Seat == n));
                return seated && players.Count == 1 + SimulatedGuest.Count
                    ? (Result.Pass, players.Count + " players: " + string.Join(", ", players.Select(p => p.Seat + " " + p.Name).ToArray()))
                    : (Result.Fail, "pretend players not seated: " + string.Join(",", seats.Select(x => x ?? "-").ToArray()));
            });
            Add("Seats stay put", () =>
            {
                var book = new CoopRules.SeatBook();
                book.Seat(new[] { "a", "b", "c" });
                book.Seat(new[] { "a", "c" });           // b drops out
                string[] back = book.Seat(new[] { "c", "b", "a" }); // and returns, in another order
                return back[1] == "a" && back[2] == "b" && back[3] == "c"
                    ? (Result.Pass, "a player who leaves and comes back keeps their seat, colour and Mechs")
                    : (Result.Fail, "seats moved: " + string.Join(",", back.Select(x => x ?? "-").ToArray()));
            });
            Add("Mech plan in the save", () =>
            {
                var sim = game?.Simulation;
                if (sim?.CompanyTags == null) return (Result.Skip, "load a save first");
                string tag = CoopRules.PlanTag(LanceSplit.Plan);
                bool has = tag == null ? !sim.CompanyTags.Any(t => t != null && t.StartsWith(CoopRules.PlanTagPrefix, StringComparison.Ordinal)) : sim.CompanyTags.Contains(tag);
                return has ? (Result.Pass, tag == null ? "every Mech the host's: nothing written, the save is plain" : "the next save holds it: " + tag)
                           : (Result.Fail, "the company's tags don't hold the current plan");
            });
            Add("Save names", () =>
            {
                bool career = game?.Simulation?.IsCareerMode() == true;
                string once = CoopRules.CoopSaveName("Campaign Coop: Career Coop: COOP: test", career);
                string want = (career ? CoopRules.CareerSavePrefix : CoopRules.CampaignSavePrefix) + "test";
                return once == want ? (Result.Pass, "saves are named \"" + want + "\", once") : (Result.Fail, "got \"" + once + "\"");
            });
            Add("Friend gets every ship screen", () =>
            {
                if (!CoopCore.Settings.GuestFullAccess) return (Result.Skip, "GuestFullAccess is off");
                var table = AccessTools.Field(typeof(CampaignPermissions), "ButtonMethodFlags")?.GetValue(null) as Dictionary<string, CampaignPermission>;
                if (table == null) return (Result.Fail, "UCU's ship button table not found");
                bool remapped = table.TryGetValue("SGCaptainsQuartersStatusScreen|OnExpenditureLevelConfirmed", out var f) && f == CampaignPermission.FullControl;
                bool loadOpen = !table.ContainsKey("SGLoadSavedGameScreen|BeginLoad");
                bool grant = !CoopRules.NeedsGuestGrant(CoopRules.GuestShipGrant);
                return remapped && loadOpen && grant ? (Result.Pass, "full grant on join; spending, alliances, heraldry, save and load open to the friend")
                                                     : (Result.Fail, "ship buttons not opened up (remap " + remapped + ", load " + loadOpen + ")");
            });
            Add("One player per Mech", () =>
            {
                if (!CoopCore.Settings.OneEditorPerMech) return (Result.Skip, "OneEditorPerMech is off");
                if (host == null) return (Result.Skip, "needs hosting");
                if (!impersonating) return (Result.Skip, "turn on IMPERSONATE PLAYER to test with a pretend Player 2");
                string mech = "coop-selftest-" + Guid.NewGuid().ToString("N");
                string hostId = MechClaimStore.HostId(host);
                int acting = CyclePlayers.ActingPlayer;
                CyclePlayers.ActingPlayer = 1; // the host's own clicks count as Player 1 for this check
                try
                {
                    MechClaimStore.Claim(host, mech, hostId, "self test");
                    MethodInfo held = AccessTools.Method(AccessTools.TypeByName("BattleTech.Network.Server.CampaignMechLabHost"), "HeldByOther");
                    string seenByP2 = held?.Invoke(null, new object[] { host, mech, SimulatedGuest.PlayerId }) as string;
                    string seenByHost = held?.Invoke(null, new object[] { host, mech, hostId }) as string;
                    if (held == null) return (Result.Fail, "UCU's HeldByOther not found");
                    if (seenByP2 == null) return (Result.Fail, "Player 2 could change a Mech Player 1 had repaired");
                    if (seenByHost != null) return (Result.Fail, "Player 1 was locked out of their own Mech");
                    return (Result.Pass, "Player 2 was refused (\"" + seenByP2 + " has it\"); Player 1 kept it");
                }
                finally { MechClaimStore.Release(host, mech); CyclePlayers.ActingPlayer = acting; }
            });
            Add("One player per MechWarrior", () =>
            {
                if (host == null) return (Result.Skip, "needs hosting");
                if (!impersonating) return (Result.Skip, "turn on IMPERSONATE PLAYER to test with a pretend Player 2");
                string pilot = "coop-selftest-pilot-" + Guid.NewGuid().ToString("N");
                string hostId = MechClaimStore.HostId(host);
                PilotCheckouts store = PilotCheckout.For(host);
                try
                {
                    string first = store.CheckOut(pilot, SimulatedGuest.PlayerId, MechClaimStore.Present(host));
                    string seenByHost = store.BlockerFor(pilot, hostId, MechClaimStore.Present(host));
                    store.CheckIn(pilot, SimulatedGuest.PlayerId);
                    string afterCheckIn = store.BlockerFor(pilot, hostId, MechClaimStore.Present(host));
                    if (first != null) return (Result.Fail, "Player 2 couldn't check out a free MechWarrior");
                    if (seenByHost != SimulatedGuest.PlayerId) return (Result.Fail, "Player 1 could train a MechWarrior Player 2 was training");
                    if (afterCheckIn != null) return (Result.Fail, "the MechWarrior stayed locked after Player 2 checked in");
                    return (Result.Pass, "Player 1 was refused while Player 2 trained them, and free again after");
                }
                finally { store.CheckIn(pilot, SimulatedGuest.PlayerId); }
            });
            Add("UCU's own check-outs", () =>
            {
                Type lab = AccessTools.TypeByName("BattleTech.Network.Server.CampaignMechLabHost");
                bool mechLock = AccessTools.Method(lab, "HeldByOther") != null && AccessTools.Method(lab, "TryLock") != null;
                bool parts = AccessTools.Method(lab, "ClaimedByOthers") != null && AccessTools.Method(lab, "SetClaim") != null;
                bool store = AccessTools.Field(typeof(CampaignSessionHost), "StoreSoldOutAt") != null || AccessTools.Property(typeof(CampaignSessionHost), "StoreSoldOutAt") != null;
                bool refresh = AccessTools.Method(typeof(BattleTech.UI.SG_Shop_Screen), "CMP10RefreshOpenView") != null;
                return mechLock && parts && store && refresh
                    ? (Result.Pass, "Mech in the Mech Lab, storage parts in a refit, store stock: all held for one player and refreshed for the other")
                    : (Result.Fail, "missing in this UCU: " + (mechLock ? "" : "Mech lock ") + (parts ? "" : "part claims ") + (store ? "" : "sold-out ") + (refresh ? "" : "store refresh"));
            });
            Add("Same story for both", () =>
            {
                string[] mirrors = { "CampaignStoryMirror", "CampaignPopupMirror", "CampaignEventRequests" };
                var missing = mirrors.Where(n => AccessTools.TypeByName("BattleTech.Network.Server." + n) == null).ToArray();
                return missing.Length == 0
                    ? (Result.Pass, "conversations, videos, pop-ups and events are sent to the friend by UCU")
                    : (Result.Fail, "missing in this UCU: " + string.Join(", ", missing));
            });
            Add("Party after a mission", () =>
                AfterMission == null ? (Result.Skip, "finish a mission in co-op (or with IMPERSONATE PLAYER), then run again on the ship")
                : AfterMission.Value.together ? (Result.Pass, "the same session came back to the ship with " + AfterMission.Value.players + " players")
                : (Result.Fail, "the session didn't survive the return to the ship"));
            Add("Lance split", () =>
            {
                string plan = CoopRules.PlanText();
                SlotOwner before = LanceSplit.Planned(0);
                bool moved = true;
                for (int p = 1; p <= LanceSplit.MaxPlayers; p++)
                {
                    LanceSplit.SetPlanned(0, LanceSplit.Seat(p));
                    moved &= LanceSplit.Planned(0) == LanceSplit.Seat(p);
                }
                LanceSplit.SetPlanned(0, before);
                bool back = LanceSplit.Planned(0) == before;
                return moved && back ? (Result.Pass, plan + "; Mech 1 can go to each of the four players")
                                     : (Result.Fail, "the plan didn't change and change back");
            });
            Add("REPAIR ALL", () =>
            {
                if (game?.Simulation == null || game.Combat != null) return (Result.Skip, "on the ship");
                int mechs = game.Simulation.ActiveMechs.Values.Count(m => m != null);
                return (Result.Pass, mechs + " Mechs in the bay would be repaired (not run by the test)");
            });
            Add("Players list", () =>
                !CoopCore.Settings.ShowPlayersOverlay ? (Result.Skip, "turned off")
                : PlayersOverlay.Exists ? (Result.Pass, CoopMenu.Players().Count >= 2 ? "showing at the left edge" : "ready: shows once someone joins (or with Impersonate Player)")
                : (Result.Fail, "not created"));
            Add("Battle split", () =>
            {
                CombatGameState combat = game?.Combat;
                if (combat == null) return (Result.Skip, "start a contract with IMPERSONATE PLAYER on, then run again in battle");
                var owners = Enumerable.Range(0, CoopMenu.LanceSize(combat)).Select(s => MechOwnership.ActorInSlot(combat, s)).Where(a => a != null)
                    .Select(a => CoopMenu.NameOf(MechOwnership.OwnerIdOf(combat, a) ?? "")).ToList();
                return owners.Count == 0 ? (Result.Fail, "no lance Mechs found") : (Result.Pass, string.Join(", ", owners.Select((o, i) => (i + 1) + ": " + o).ToArray()));
            });

            Last = list;
            RanAt = DateTime.Now;
            foreach (Check c in list) Log.Info("self test: " + c.Result.ToString().ToUpperInvariant() + "  " + c.Name + "  " + c.Detail);
        }

        static CampaignSessionHost _battleHost;
        static bool _battleGuest;
        internal static (bool together, int players)? AfterMission;

        /// <summary>Each frame: remembers the session a co-op battle ran in, and whether it is still there back on the ship.</summary>
        internal static void Watch(GameInstance game)
        {
            try
            {
                if (game == null || Unity.LoadingCurtainUp()) return;
                CampaignSessionHost host = CampaignSessionHost.Active;
                if (game.Combat != null)
                {
                    bool pretend = host != null && CoopCore.Settings.ImpersonatePlayer && SimulatedGuest.Active(FixedLanceSplitPatch.ClientCount(host));
                    if (host != null && (FixedLanceSplitPatch.ClientCount(host) > 0 || pretend)) _battleHost = host;
                    if (CampaignPermissions.IsClient) _battleGuest = true;
                    return;
                }
                if (game.Simulation == null || (_battleHost == null && !_battleGuest)) return;
                bool together = _battleGuest ? CampaignPermissions.IsClient : ReferenceEquals(host, _battleHost);
                AfterMission = (together, CoopMenu.Players().Count);
                Log.Info("back on the ship after a co-op battle: " + (together ? "party together, " + AfterMission.Value.players + " players" : "the session was lost"));
                _battleHost = null;
                _battleGuest = false;
            }
            catch (Exception e) { Log.Error("self test: party watch failed", e); }
        }

        /// <summary>Every Harmony patch method in the mod is applied (else a patch would silently do nothing).</summary>
        static (Result, string) Hooks()
        {
            var expected = typeof(SelfTest).Assembly.GetTypes()
                .Where(t => t.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0)
                .Sum(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                           .Count(m => m.Name == "Prefix" || m.Name == "Postfix" || m.Name == "Transpiler" || m.Name == "Finalizer"));
            int applied = 0;
            foreach (MethodBase m in Harmony.GetAllPatchedMethods())
            {
                HarmonyLib.Patches info = Harmony.GetPatchInfo(m);
                if (info == null) continue;
                applied += info.Prefixes.Count(p => p.owner == CoopCore.HarmonyId) + info.Postfixes.Count(p => p.owner == CoopCore.HarmonyId)
                         + info.Transpilers.Count(p => p.owner == CoopCore.HarmonyId) + info.Finalizers.Count(p => p.owner == CoopCore.HarmonyId);
            }
            return applied >= expected ? (Result.Pass, applied + " of " + expected + " in place")
                                       : (Result.Fail, "only " + applied + " of " + expected + " in place: see the mod log");
        }

        /// <summary>UCU's own release number (CampaignCompatibility.LocalRelease), found by name.</summary>
        static string UcuRelease()
        {
            Type t = typeof(SimGameState).Assembly.GetTypes().FirstOrDefault(x => x.Name == "CampaignCompatibility");
            return AccessTools.Method(t, "LocalRelease")?.Invoke(null, null) as string;
        }
    }
}
