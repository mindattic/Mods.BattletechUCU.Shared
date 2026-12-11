using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop
{
    /// <summary>
    /// The co-op core, shared by BattletechUCU CampaignCoop and CareerCoop (each compiles this code into its own DLL).
    /// Each mod's Main.Init calls <see cref="Start"/> with its mode. The first to start runs the core: it reads its
    /// settings and applies every Harmony patch. A second co-op mod in the same game only adds its mode to the running
    /// core (<see cref="CoopModes"/>), so the patches are never applied twice and either mod works alone.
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

        /// <summary>Called by CampaignCoop's and CareerCoop's Main.Init. <paramref name="modName"/> is the mod's full name
        /// (its folder, DLL and log name).</summary>
        public static void Start(string modName, string modDirectory, string settingsJson, CoopMode mode)
        {
            Log.Open(Path.Combine(modDirectory, modName + ".log"));
            ShopAmmo.Install();
            // This mode's rules, in the startup NEWS popup with every other loaded BattletechUCU mod's (ModNews).
            var rules = CoopRules.ModRules(mode == CoopMode.Career, ModVersion);
            ModNews.Add(mode == CoopMode.Career ? "CareerCoop" : "CampaignCoop", rules.title, rules.text);
            string runner;
            if (!CoopModes.Join(mode, modName, out runner))
            {
                Log.Info(modName + " loaded v" + ModVersion + ": " + runner + " already runs the co-op core; " + mode
                         + " co-op is switched on there (settings and log are " + runner + "'s)");
                return;
            }
            ModName = modName;
            ModDirectory = modDirectory;
            try
            {
                if (!string.IsNullOrEmpty(settingsJson))
                {
                    var read = new ModSettings();
                    foreach (string name in SettingsReader.Apply(read, SettingsReader.Parse(settingsJson)))
                        Log.Info("setting \"" + name + "\" is unknown or has the wrong type; ignored");
                    Settings = read;
                }
            }
            catch (Exception e)
            {
                Log.Error("settings could not be read, using defaults", e);
                Settings = new ModSettings();
            }

            LanceSplit.UseDefaults(Settings.NewPlayersSpectate);
            Log.Info(modName + " loaded v" + ModVersion + " | runs the co-op core for " + mode
                     + " | NewPlayersSpectate=" + Settings.NewPlayersSpectate
                     + " | FixedLanceSplit=" + Settings.FixedLanceSplit
                     + " BattleSavesAreCoop=" + Settings.BattleSavesAreCoop
                     + " PrefixCoopSaves=" + Settings.PrefixCoopSaves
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
            }
            catch (Exception e)
            {
                // A failed patch must never stop the game from starting: log it and play on unmodded.
                Log.Error("patching failed; the game runs without " + modName + "'s changes", e);
            }
        }

        /// <summary>The name the player sees: "CampaignCoop", "CareerCoop", or both when both are installed.</summary>
        public static string ProductName => CoopModes.ProductName;
    }

    public enum CoopMode { Campaign, Career }

    /// <summary>
    /// Which co-op modes are switched on in this game: Campaign by BattletechUCU CampaignCoop, Career by CareerCoop.
    /// The list lives in the AppDomain (a plain List of strings, a type every mod shares), not in a static field, so the
    /// two mods find each other without referencing each other.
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

        /// <summary>Adds <paramref name="mode"/>. True when the caller is the first and must run the core.</summary>
        internal static bool Join(CoopMode mode, string modName, out string runner)
        {
            AppDomain domain = AppDomain.CurrentDomain;
            lock (typeof(object))
            {
                var modes = domain.GetData(ModesKey) as List<string>;
                if (modes != null)
                {
                    lock (modes) if (!modes.Contains(mode.ToString())) modes.Add(mode.ToString());
                    runner = domain.GetData(RunnerKey) as string ?? "another co-op mod";
                    return false;
                }
                domain.SetData(ModesKey, new List<string> { mode.ToString() });
                domain.SetData(RunnerKey, modName);
                runner = modName;
                return true;
            }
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

        internal static string ProductName =>
            On(CoopMode.Campaign) && On(CoopMode.Career) ? "CampaignCoop and CareerCoop"
            : On(CoopMode.Career) ? "CareerCoop" : "CampaignCoop";
    }

    /// <summary>The "Settings" object of mod.json.</summary>
    public sealed class ModSettings
    {
        /// <summary>E3: in co-op the lance is split by the host's plan (COOP > MECHS) with no clicks on the lance screen.</summary>
        public bool FixedLanceSplit = true;

        /// <summary>A player who joins is a spectator (no Mechs) until the host gives them one. False: the classic split, host Mechs 1-2, friend 3-4.</summary>
        public bool NewPlayersSpectate = true;

        /// <summary>Any battle save (single player, co-op or the guest's) reopens co-op when loaded: you play every Mech
        /// at once, and whoever joins becomes Player 2 and takes Mechs 3-4 at the next activation.</summary>
        public bool BattleSavesAreCoop = true;

        /// <summary>Every Campaign/Career save is named "Campaign Coop: ..." / "Career Coop: ..." (once, repeats trimmed).</summary>
        public bool PrefixCoopSaves = true;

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

        /// <summary>In battle: colour each lance portrait's border by who controls the Mech (Player 1 blue, 2 orange, 3 green, 4 magenta).</summary>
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
