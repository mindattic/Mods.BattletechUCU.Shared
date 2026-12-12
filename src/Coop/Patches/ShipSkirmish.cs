using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.Data;
using BattleTech.Network;
using BattleTech.Network.Server;
using BattleTech.UI;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Skirmish from the ship (owner, 2026-12-11: drop in, drop out must hold in Skirmish too). UCU's party hosting (joins,
    /// mid-battle rejoins, the snapshot a joiner gets) only runs while a campaign is loaded, so a co-op skirmish is started
    /// from the ship (COOP > PLAYERS > SKIRMISH, with Skirmish co-op on) and runs inside the loaded campaign, as a contract does:
    /// UCU's skirmish launch (SkirmishSettings_Beta.LaunchMap: a skirmish Contract for the map, the lances, Accept, then
    /// LaunchContract) with the party's lance (copies: the campaign's Mechs and MechWarriors are never touched) against an AI
    /// lance of stock Mechs matched by tonnage. Accept makes it a co-op battle (the session is hosted first), so anyone can
    /// join it. Afterwards: the game resolves only campaign contracts on the ship (ResolveCompleteContract needs
    /// Contract.Override, which a skirmish lacks), so a skirmish is never handed to it (SkirmishNeverResolvedPatch), and the
    /// skirmish results screen goes back to the ship instead of the main menu (SkirmishBackToShipPatch).
    /// </summary>
    internal static class ShipSkirmish
    {
        internal const string PlayerTeam = "bf40fd39-ccf9-47c4-94a6-061809681140";   // UCU's Player 1 team (the party)
        internal const string OpponentTeam = "757173dd-b4e1-4bb5-9bee-d78e623cc867"; // UCU's Player 2 team (the AI here)
        const string Mood = "Baseline"; // SkirmishMapModule.BattleMoods

        /// <summary>A skirmish started from the ship: a skirmish contract while a campaign is loaded.</summary>
        internal static bool IsShipSkirmish(Contract c) =>
            c != null && !c.SimGameContract && c.ContractTypeValue != null && c.ContractTypeValue.IsSkirmish
            && UnityGameInstance.BattleTechGame?.Simulation != null;

        /// <summary>The skirmish maps the player owns, by name (as UCU's Skirmish screen lists them).</summary>
        internal static List<MapAndEncounters> Maps()
        {
            try
            {
                return MetadataDatabase.Instance.GetReleasedMapsAndEncounters(includeSinglePlayerProcedural: false, includeMultiplayer: true, includeOwnershipCheck: true)
                    .Where(m => m?.Map != null && m.Encounters.Any(e => e?.ContractTypeValue != null && e.ContractTypeValue.IsSkirmish))
                    .GroupBy(m => m.Map.MapName).Select(g => g.First())
                    .OrderBy(m => Title(m), StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception e)
            {
                Log.Error("skirmish: could not list the maps", e);
                return new List<MapAndEncounters>();
            }
        }

        internal static string Title(MapAndEncounters m) => string.IsNullOrEmpty(m.Map.FriendlyName) ? m.Map.MapName : m.Map.FriendlyName;

        /// <summary>Why LAUNCH can't run now, or null when it can: the host, on the ship, not moving.</summary>
        internal static string Blocker()
        {
            GameInstance game = UnityGameInstance.BattleTechGame;
            SimGameState sim = game?.Simulation;
            if (CampaignPermissions.IsClient) return "the host launches the skirmish";
            if (sim == null || !sim.UXAttached) return "load a save: a skirmish starts from the ship";
            if (game.Combat != null) return "finish this battle first";
            if (sim.TravelState == SimGameTravelStatus.TRANSITION_ANIMATING || sim.IsTransitionAnimating()) return "wait for the ship to stop";
            return null;
        }

        internal static void Launch(MapAndEncounters map)
        {
            try
            {
                string blocked = Blocker();
                if (blocked != null) { CoopHelp.Show("SKIRMISH", "Can't start a skirmish now: " + blocked + "."); return; }
                GameInstance game = UnityGameInstance.BattleTechGame;
                SimGameState sim = game.Simulation;
                EncounterLayer_MDD encounter = map.Encounters.First(e => e?.ContractTypeValue != null && e.ContractTypeValue.IsSkirmish);

                var party = PartyLance(sim);
                if (party.Count == 0) { CoopHelp.Show("SKIRMISH", "No Mech in the bay has a MechWarrior to pilot it."); return; }
                var lances = new LanceConfiguration();
                foreach (var (mech, pilot) in party) lances.AddUnit(PlayerTeam, mech, pilot);
                var enemies = Opponents(game.DataManager, party.Select(p => p.mech).ToList());
                foreach (var (mech, pilot) in enemies) lances.AddUnit(OpponentTeam, mech, pilot);

                // Hosted first, so Accept (below) makes it a co-op battle anyone can join.
                if (CampaignSessionHost.Active == null && CoopCore.Settings.AutoHost) AutoHost.TryHost("skirmish starting", noWait: true);

                var contract = new Contract(map.Map.MapName, map.Map.MapPath, encounter.EncounterLayerGUID, encounter.ContractTypeValue, game, null, null);
                contract.SetLanceConfiguration(lances);
                contract.mapMood = Mood;
                Log.Info("skirmish from the ship: " + Title(map) + ", party " + string.Join(", ", party.Select(p => p.mech.Description.UIName).ToArray())
                         + " vs " + string.Join(", ", enemies.Select(p => p.mech.Description.UIName).ToArray()) + (CampaignSessionHost.Active != null ? " (co-op: open to joining)" : ""));
                BattleLogBridge.Post("Skirmish on " + Title(map) + ".");
                contract.Accept();
                // As SimGameState.StartContract: the ship's screen goes, the battle loads behind the curtain.
                AudioEventManager.PlayLoadingMusic();
                LoadingCurtain.ExecuteWhenVisible(() => UnityGameInstance.BattleTechGame.LaunchContract(contract));
                LoadingCurtain.ShowUntil(() => LevelLoader.InterstitialLoaded, isPopup: false, GameTipManager.GameTipType.Combat, 1.5f);
                sim.DetatchUX();
            }
            catch (Exception e)
            {
                Log.Error("skirmish: could not start it; the ship carries on", e);
                CoopHelp.Show("SKIRMISH", "The skirmish could not start (see the co-op mod log).");
            }
        }

        /// <summary>The party's lance: the Mechs of the last mission (else the bay, in order), up to four, each with a
        /// MechWarrior able to fight, as copies so nothing in the skirmish reaches the campaign.</summary>
        static List<(MechDef mech, PilotDef pilot)> PartyLance(SimGameState sim)
        {
            var t = Traverse.Create(sim);
            var lastMechs = t.Field("LastUsedMechs").GetValue<List<string>>() ?? new List<string>();
            var lastPilots = t.Field("LastUsedPilots").GetValue<List<string>>() ?? new List<string>();
            var bay = sim.ActiveMechs.OrderBy(kv => kv.Key).Select(kv => kv.Value).Where(m => m != null).ToList();
            var mechs = lastMechs.Select(g => bay.FirstOrDefault(m => m.GUID == g)).Where(m => m != null)
                .Concat(bay).Distinct().ToList();
            var roster = new[] { sim.Commander }.Concat(sim.PilotRoster).Where(p => p?.pilotDef != null && p.CanPilot).ToList();
            var pilots = lastPilots.Select(id => roster.FirstOrDefault(p => p.pilotDef.Description.Id == id)).Where(p => p != null)
                .Concat(roster).Distinct().ToList();
            var lance = new List<(MechDef, PilotDef)>();
            for (int i = 0; i < mechs.Count && i < pilots.Count && lance.Count < 4; i++)
                lance.Add((new MechDef(mechs[i], mechs[i].GUID), Copy(pilots[i].pilotDef)));
            return lance;
        }

        static PilotDef Copy(PilotDef p) =>
            new PilotDef(p, p.ExperienceSpent, p.ExperienceUnspent, p.Injuries, p.LethalInjury, p.LifetimeInjuries, p.MechKills, p.OtherKills, p.PilotTags);

        /// <summary>The AI's lance: for each party Mech, the stock skirmish Mech closest in tonnage (ties by id, so every
        /// game picks the same), each with a skirmish MechWarrior, in id order.</summary>
        static List<(MechDef mech, PilotDef pilot)> Opponents(DataManager dm, List<MechDef> party)
        {
            var stock = dm.MechDefs.Select(kv => kv.Value)
                .Where(m => m?.Chassis != null && !m.MechTags.Contains("unit_unlocked") && MechValidationRules.MechIsValidForSkirmish(m, includeCustomMechs: false))
                .OrderBy(m => m.Description.Id, StringComparer.Ordinal).ToList();
            var pilots = dm.PilotDefs.Select(kv => kv.Value).Where(p => p != null && MechValidationRules.PilotIsValidForSkirmish(p))
                .OrderBy(p => p.Description.Id, StringComparer.Ordinal).ToList();
            var lance = new List<(MechDef, PilotDef)>();
            if (stock.Count == 0 || pilots.Count == 0) throw new InvalidOperationException("no stock skirmish Mechs or MechWarriors are loaded");
            for (int i = 0; i < party.Count; i++)
            {
                float tons = party[i].Chassis?.Tonnage ?? 50f;
                MechDef pick = stock.OrderBy(m => Math.Abs(m.Chassis.Tonnage - tons)).ThenBy(m => m.Description.Id, StringComparer.Ordinal).Skip(i % 2).First();
                lance.Add((new MechDef(pick, Guid.NewGuid().ToString()), pilots[(i * 7) % pilots.Count]));
            }
            return lance;
        }
    }

    /// <summary>The ship never resolves a skirmish as a campaign contract (it has no Override: ResolveCompleteContract would
    /// fail), so nothing from it reaches the campaign: no pay, damage, injuries or XP.</summary>
    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.OnCompleteContract))]
    internal static class SkirmishNeverResolvedPatch
    {
        static bool Prefix(Contract contract)
        {
            try
            {
                if (!ShipSkirmish.IsShipSkirmish(contract)) return true;
                Log.Info("skirmish over: back to the ship, the campaign unchanged");
                return false;
            }
            catch (Exception e) { Log.Error("skirmish: completion check failed; the game handles it", e); return true; }
        }
    }

    /// <summary>The skirmish results screen's CONTINUE: back to the ship (as a contract's results do), not the main menu,
    /// when the skirmish was started from the ship. The party stays together.</summary>
    [HarmonyPatch(typeof(AAR_SkirmishResult_Screen), nameof(AAR_SkirmishResult_Screen.OnCompleted))]
    internal static class SkirmishBackToShipPatch
    {
        static bool Prefix(AAR_SkirmishResult_Screen __instance)
        {
            try
            {
                GameInstance game = UnityGameInstance.BattleTechGame;
                SimGameState sim = game?.Simulation;
                object results = AccessTools.Field(typeof(AAR_SkirmishResult_Screen), "missionResultParent")?.GetValue(__instance);
                Contract contract = (results == null ? null : Traverse.Create(results).Method("GetActiveContract").GetValue<Contract>()) ?? game?.Combat?.ActiveContract;
                if (sim == null || !ShipSkirmish.IsShipSkirmish(contract)) return true;
                LoadingCurtain.ExecuteWhenVisible(() =>
                {
                    try
                    {
                        __instance.Pool();
                        (results as UIModule)?.Pool();
                        CampaignSessionHost.NotifyTimeStopped();
                        if (game.Combat != null) game.ClearCombat();
                        CombatGameState.ShutdownCombatState();
                        sim.AttachUX();
                        Log.Info("skirmish results: back to the ship");
                    }
                    catch (Exception e) { Log.Error("skirmish: could not return to the ship", e); }
                });
                LoadingCurtain.ShowUntil(() => sim.UXAttached && sim.HasSimShipBeenSet);
                return false;
            }
            catch (Exception e) { Log.Error("skirmish: return check failed; the game goes to the main menu", e); return true; }
        }
    }
}
