using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop
{
    /// <summary>
    /// The co-op core of BattletechUCU SeamlessCoop (owner, 2026-12-11: CampaignCoop, CareerCoop and SkirmishCoop merged
    /// into it). Its Main.Init calls <see cref="Start"/>: it reads the settings, switches on the modes they name (Campaign,
    /// Career, Skirmish; each also in COOP > OPTIONS) and applies every Harmony patch. Should an older co-op mod
    /// (CampaignCoop or CareerCoop) still be installed and have started first, it runs the core and this only adds its
    /// modes (<see cref="CoopModes"/>), so the game is never patched twice.
    /// </summary>
    public static class CoopCore
    {
        public static string ModName { get; private set; } = "BattletechUCU Coop";
        public static string HarmonyId => "mindattic." + ModName;
        public static string ModDirectory { get; private set; }
        public static ModSettings Settings { get; private set; } = new ModSettings();
        static Assembly _assembly = typeof(CoopCore).Assembly;

        /// <summary>The mod's version: the UCU release it is built for ("2.4.4-5B", TARGET_VERSION.txt via the build).</summary>
        public static string ModVersion
        {
            get
            {
                var a = (AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(_assembly, typeof(AssemblyInformationalVersionAttribute));
                return a?.InformationalVersion ?? _assembly.GetName().Version.ToString();
            }
        }

        /// <summary>Called by SeamlessCoop's Main.Init. <paramref name="modName"/> is the mod's full name (its folder,
        /// DLL and log name).</summary>
        public static void Start(string modName, string modDirectory, string settingsJson)
        {
            Log.Open(Path.Combine(modDirectory, modName + ".log"));
            ShopAmmo.Install();
            ModSettings read = new ModSettings();
            try
            {
                if (!string.IsNullOrEmpty(settingsJson))
                    foreach (string name in SettingsReader.Apply(read, SettingsReader.Parse(settingsJson)))
                        Log.Info("setting \"" + name + "\" is unknown or has the wrong type; ignored");
            }
            catch (Exception e)
            {
                Log.Error("settings could not be read, using defaults", e);
                read = new ModSettings();
            }
            // Each mode: mod.json's setting, unless switched in COOP > OPTIONS (kept in PlayerPrefs).
            bool campaign = CoopModes.Saved(CoopMode.Campaign, read.CampaignCoop), career = CoopModes.Saved(CoopMode.Career, read.CareerCoop);
            bool skirmish = CoopModes.SavedSkirmish(read.SkirmishCoop);
            // Each mode's rules, in the startup NEWS popup with every other loaded BattletechUCU mod's (ModNews).
            foreach (bool c in new[] { false, true })
            {
                var rules = CoopRules.ModRules(c, ModVersion);
                ModNews.Add(c ? "CareerCoop" : "CampaignCoop", rules.title, rules.text);
            }
            if (skirmish) ModFlags.Set(ModFlags.SkirmishCoop);
            string runner;
            if (!CoopModes.Join(campaign, career, modName, out runner))
            {
                Log.Error(modName + " loaded v" + ModVersion + ": an older co-op mod, " + runner + ", already runs the co-op core"
                          + " (remove it from the Mods folder: SeamlessCoop replaces it)", null);
                return;
            }
            ModName = modName;
            ModDirectory = modDirectory;
            Settings = read;

            LanceSplit.UseDefaults(Settings.NewPlayersSpectate);
            Log.Info(modName + " loaded v" + ModVersion + " | Campaign=" + campaign + " Career=" + career + " Skirmish=" + skirmish
                     + " | NewPlayersSpectate=" + Settings.NewPlayersSpectate
                     + " | FixedLanceSplit=" + Settings.FixedLanceSplit
                     + " BattleSavesAreCoop=" + Settings.BattleSavesAreCoop
                     + " GuestCanSave=" + Settings.GuestCanSave
                     + " ImpersonatePlayer=" + Settings.ImpersonatePlayer
                     + " ShowOwnerColors=" + Settings.ShowOwnerColors
                     + " ShowCoopHelp=" + Settings.ShowCoopHelp
                     + " GuestFullAccess=" + Settings.GuestFullAccess
                     + " OneEditorPerMech=" + Settings.OneEditorPerMech
                     + " MechClaimsResetEachContract=" + Settings.MechClaimsResetEachContract);

            try
            {
                new Harmony(HarmonyId).PatchAll(_assembly);
                Log.Info("patches applied");
                Patches.GuestShip.OpenHostOnlyButtons();
                Patches.SkirmishMenuLabel.Install(new Harmony(HarmonyId));
            }
            catch (Exception e)
            {
                // A failed patch must never stop the game from starting: log it and play on unmodded.
                Log.Error("patching failed; the game runs without " + modName + "'s changes", e);
            }
        }

        /// <summary>The name the player sees.</summary>
        public static string ProductName => "SeamlessCoop";
    }

    public enum CoopMode { Campaign, Career }

    /// <summary>
    /// Which co-op modes are switched on in this game (SeamlessCoop's settings, or COOP > OPTIONS). The list lives in the
    /// AppDomain (a plain List of strings, a type every mod shares), as the older CampaignCoop and CareerCoop kept it, so
    /// one of those still installed beside SeamlessCoop finds the running core instead of patching the game again.
    /// </summary>
    public static class CoopModes
    {
        const string ModesKey = "BattletechUCU.Coop.Modes", RunnerKey = "BattletechUCU.Coop.Runner";

        static List<string> Modes
        {
            get
            {
                try { return AppDomain.CurrentDomain.GetData(ModesKey) as List<string>; }
                catch { return null; }
            }
        }

        /// <summary>Switches on the modes named. True when the caller is the first and must run the core.</summary>
        internal static bool Join(bool campaign, bool career, string modName, out string runner)
        {
            AppDomain domain = AppDomain.CurrentDomain;
            var wanted = new List<string>();
            if (campaign) wanted.Add(CoopMode.Campaign.ToString());
            if (career) wanted.Add(CoopMode.Career.ToString());
            lock (typeof(object))
            {
                var modes = domain.GetData(ModesKey) as List<string>;
                if (modes != null)
                {
                    lock (modes) foreach (string m in wanted) if (!modes.Contains(m)) modes.Add(m);
                    runner = domain.GetData(RunnerKey) as string ?? "another co-op mod";
                    return false;
                }
                domain.SetData(ModesKey, wanted);
                domain.SetData(RunnerKey, modName);
                runner = modName;
                return true;
            }
        }

        /// <summary>COOP > OPTIONS: switches a mode on or off for this game and the next (PlayerPrefs).</summary>
        internal static void Set(CoopMode mode, bool on)
        {
            List<string> modes = Modes;
            if (modes == null) { modes = new List<string>(); try { AppDomain.CurrentDomain.SetData(ModesKey, modes); } catch { } }
            lock (modes) { modes.Remove(mode.ToString()); if (on) modes.Add(mode.ToString()); }
            Save(PrefKey + mode, on);
            Log.Info(mode + " co-op " + (on ? "on" : "off") + " (COOP > OPTIONS)");
        }

        /// <summary>Skirmish co-op: on is ModFlags.SkirmishCoop (COOP > PLAYERS > SKIRMISH, the hosted skirmish gate).</summary>
        public static bool SkirmishOn => ModFlags.On(ModFlags.SkirmishCoop);

        internal static void SetSkirmish(bool on)
        {
            try { AppDomain.CurrentDomain.SetData(ModFlags.SkirmishCoop, on); } catch { }
            Save(PrefKey + "Skirmish", on);
            Log.Info("Skirmish co-op " + (on ? "on" : "off") + " (COOP > OPTIONS)");
        }

        const string PrefKey = "Mods.BattletechUCU.Coop.Mode.";

        internal static bool Saved(CoopMode mode, bool fallback) => Load(PrefKey + mode, fallback);
        internal static bool SavedSkirmish(bool fallback) => Load(PrefKey + "Skirmish", fallback);

        static bool Load(string key, bool fallback)
        {
            try { return UnityEngine.PlayerPrefs.HasKey(key) ? UnityEngine.PlayerPrefs.GetInt(key) != 0 : fallback; }
            catch { return fallback; }
        }

        static void Save(string key, bool on)
        {
            try { UnityEngine.PlayerPrefs.SetInt(key, on ? 1 : 0); UnityEngine.PlayerPrefs.Save(); }
            catch (Exception e) { Log.Error("could not keep the co-op mode switch", e); }
        }

        /// <summary>Co-op is on for this mode in this game.</summary>
        public static bool On(CoopMode mode)
        {
            List<string> modes = Modes;
            if (modes == null) return false;
            lock (modes) return modes.Contains(mode.ToString());
        }

        public static bool On(bool career) => On(career ? CoopMode.Career : CoopMode.Campaign);

        /// <summary>The game loaded now is a mode with co-op on (Campaign or Career by the save; any mode at the main menu).</summary>
        public static bool OnForCurrentGame()
        {
            try
            {
                BattleTech.SimGameState sim = BattleTech.UnityGameInstance.BattleTechGame?.Simulation;
                if (sim != null) return On(sim.IsCareerMode());
            }
            catch { }
            return On(CoopMode.Campaign) || On(CoopMode.Career);
        }
    }

    /// <summary>The "Settings" object of mod.json.</summary>
    public sealed class ModSettings
    {
        /// <summary>Campaign co-op (was the CampaignCoop mod). Also switched in COOP > OPTIONS.</summary>
        public bool CampaignCoop = true;

        /// <summary>Career co-op (was the CareerCoop mod). Also switched in COOP > OPTIONS.</summary>
        public bool CareerCoop = true;

        /// <summary>Skirmish co-op (was the SkirmishCoop mod): COOP > PLAYERS > SKIRMISH on the ship, and a skirmish
        /// started while hosting is a co-op battle. Also switched in COOP > OPTIONS.</summary>
        public bool SkirmishCoop = true;

        /// <summary>E3: in co-op the lance is split by the host's plan (COOP > MECHS) with no clicks on the lance screen.</summary>
        public bool FixedLanceSplit = true;

        /// <summary>A player who joins is a spectator (no Mechs) until the host gives them one. False: the classic split, host Mechs 1-2, friend 3-4.</summary>
        public bool NewPlayersSpectate = true;

        /// <summary>Any battle save (single player, co-op or the guest's) reopens co-op when loaded: you play every Mech
        /// at once, and whoever joins becomes Player 2 and takes Mechs 3-4 at the next activation.</summary>
        public bool BattleSavesAreCoop = true;

        /// <summary>The guest may save on the ship into their own save folder (UCU allows only the host to save).</summary>
        public bool GuestCanSave = true;

        /// <summary>Solo test: while hosting with nobody connected, a fake Player 2 owns slots 3-4 on the lance screen.</summary>
        public bool ImpersonatePlayer = false;

        /// <summary>With ImpersonatePlayer: how many pretend players (1-3, Players 2-4). Each starts as a spectator.</summary>
        public int ImpersonatedPlayers = 3;

        /// <summary>The most players in a session, the host included (2-4; UCU's limit is 4).</summary>
        public int MaxPlayers = 4;

        /// <summary>When the host loads a different save (another campaign, or Campaign to Career), the guests load it fresh.</summary>
        public bool FollowHostAcrossSaves = true;

        /// <summary>One-on-one crew chats on the host's ship are sent to every guest like story conversations.</summary>
        public bool MirrorCrewChats = true;

        /// <summary>Ship toasts telling each player what another player changed ("GunGreenEyes refit Blackjack.").</summary>
        public bool ShowPartnerChanges = true;

        /// <summary>WIN MISSION first takes out every enemy pilot, so every enemy Mech is fully salvageable.</summary>
        public bool WinTakesAllSalvage = true;

        /// <summary>In battle: colour each lance portrait's border by who controls the Mech (its seat's colour: P1 blue, P2 orange, P3 red, P4 green unless picked otherwise).</summary>
        public bool ShowOwnerColors = true;

        /// <summary>A popup explaining co-op (who controls what, colours, where things are) once at the start of each co-op or solo-test battle.</summary>
        public bool ShowCoopHelp = true;

        /// <summary>Loading a save (on the Argo/Leopard) starts hosting by itself, so a friend can be invited from Steam
        /// ("Invite to Game") with no MULTIPLAYER panel.</summary>
        public bool AutoHost = true;

        /// <summary>At the main menu, Steam's "Invite to Game" already works: the invite waits until you load a save.</summary>
        public bool InviteFromMainMenu = true;

        /// <summary>Friends who join are let in without the host approving them (banned players are still refused).</summary>
        public bool AutoAcceptJoins = true;

        /// <summary>Guest: after accepting an invite, how many seconds to keep trying to reach a host who hasn't loaded a save yet.</summary>
        public int WaitForHostSeconds = 300;

        /// <summary>Guest: when the connection to a Steam host drops (not when you leave, are removed, or the host closes the
        /// campaign), rejoin the same host by itself from the main menu, trying for up to WaitForHostSeconds.</summary>
        public bool AutoRejoin = true;

        /// <summary>A contract you launch while hosting with nobody connected starts as a co-op battle, so a friend can
        /// still join mid-battle and take Mechs 3-4 (UCU would refuse them until the battle ends).</summary>
        public bool HostedBattlesAreCoop = true;

        /// <summary>A COOP button in the options menu (Esc): players and colours, invite, assign Mechs, win mission.</summary>
        public bool ShowCoopMenu = true;

        /// <summary>Hide UCU's MULTIPLAYER buttons for the campaign (the Esc menu, and the main menu's Campaign and Career sub-menus): COOP replaces them.</summary>
        public bool HideMultiplayerButton = true;

        /// <summary>Player 2 watches the ship's conversations but the host makes every choice.</summary>
        public bool GuestWatchesConversations = true;

        /// <summary>WIN MISSION pays the most the contract can: full C-Bills, full salvage share and full reputation, whatever was negotiated.</summary>
        public bool WinMissionMaxRewards = true;

        /// <summary>In a co-op session, a small list of the players in the top-right corner: colour, name, their Mechs.
        /// Click it to open the Cooperative menu.</summary>
        public bool ShowPlayersOverlay = true;

        /// <summary>Skip the boot logos and the opening video (UCU's skip-intro, on without the launch option). The
        /// default; the checkbox under COOP > OPTIONS > GAME changes it and is remembered (SkipIntros.cs).</summary>
        public bool SkipIntros = true;

        /// <summary>Where the players list starts, in percent of the screen from the left and from the top. The default,
        /// the left edge halfway down, is clear of the ship's top bar and timeline and of the battle HUD. Drag the list
        /// to move it for this session.</summary>
        public int PlayersOverlayLeftPercent = 1;
        public int PlayersOverlayTopPercent = 50;

        /// <summary>Player 2 may use every ship screen (Mech Bay, Store, Barracks, Engineering, Star Map, contracts, events):
        /// when they connect, the host grants them everything UCU can grant a guest. Off = UCU's MULTIPLAYER checkboxes.</summary>
        public bool GuestFullAccess = true;

        /// <summary>On the ship, the first player to refit or repair a Mech claims it; the other player can't change it
        /// (each Mech is repaired by one player alone). So two players never edit the same Mech. A claim lasts while its
        /// player is in the session.</summary>
        public bool OneEditorPerMech = true;

        /// <summary>With OneEditorPerMech: every claim ends when a contract starts, so after each mission either player may
        /// take any Mech again.</summary>
        public bool MechClaimsResetEachContract = false;
    }
}
