using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BattleTech;
using BattleTech.Network.Server;
using BattleTech.Save;
using BattleTech.Save.SaveGameStructure;
using BattleTech.UI;
using HarmonyLib;
using UnityEngine;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// The unattended self test (owner, 2026-12-11): off for everyone else. It runs only when asked, by the file
    /// %LOCALAPPDATA%\MindAttic\BattletechUCU\autotest.request (written by Shared's tools\autotest.ps1) or the
    /// environment variable BATTLETECHUCU_AUTOTEST=1. The request file is deleted when the run starts, so it runs once.
    ///
    /// A save is a regular save whatever its mode (owner, 2026-12-11), so the run takes the newest save made on the ship
    /// and the newest made in battle, of any mode, and loads each from the main menu the way CONTINUE does
    /// (MainMenu.BeginResumeSave), with Impersonate Player on (pretend Players 2-4). On the ship: seats own their gear (a
    /// real bay Mech and MechWarrior given to each of seats 2-4 in turn, every player tried), the CHECKED OUT list, kick
    /// and ban being reachable, and the whole SELF TEST acting as each of Players 1-4. In battle: the SELF TEST as each
    /// player, then WIN MISSION, the results and salvage screens clicked through, and the party checked back on the ship.
    /// It never saves; what it changes on the ship is put back (the game itself may autosave after a won mission, as it
    /// always does). The report goes to autotest-report.txt beside the request and to the mod log ("AUTOTEST"); then the
    /// game quits.
    /// </summary>
    internal static class AutoTest
    {
        internal static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MindAttic", "BattletechUCU");
        static readonly string RequestFile = Path.Combine(Dir, "autotest.request");
        static readonly string ReportFile = Path.Combine(Dir, "autotest-report.txt");
        static readonly string ShotFile = Path.Combine(Dir, "autotest-mechs.png");
        static float _shotAt;
        static readonly MethodInfo BeginResume = AccessTools.Method(typeof(MainMenu), "BeginResumeSave");

        enum Step { Menu, Load, Wait, Checks, Shot, Win, Results, After }

        sealed class Phase
        {
            public bool Battle;
            public SlotModel Slot;
            public string Name => Battle ? "battle" : "ship";
            public bool Skirmish => Slot != null && Slot.IsSkirmish;
        }

        static bool _checked, _finished;

        /// <summary>True while the unattended self test is running (it may take defaults instead of asking).</summary>
        internal static bool Running => _checked && !_finished;
        static List<Phase> _phases;
        static int _i;
        static Step _step;
        static float _since, _poke, _menuSince;
        static int _pass, _fail, _skip;
        static readonly List<string> Report = new List<string>();

        static float Now => Time.unscaledTime;

        /// <summary>Every frame from Invite.Tick.</summary>
        internal static void Tick(GameInstance game)
        {
            if (_finished) return;
            if (!_checked) { _checked = true; if (!Requested()) { _finished = true; return; } }
            try { Advance(game); }
            catch (Exception e)
            {
                Record("harness", "the run itself", false, e.GetType().Name + ": " + e.Message);
                Log.Error("AUTOTEST failed", e);
                Finish();
            }
        }

        static bool Requested()
        {
            bool asked = Environment.GetEnvironmentVariable("BATTLETECHUCU_AUTOTEST") == "1";
            try
            {
                if (File.Exists(RequestFile)) { File.Delete(RequestFile); asked = true; }
            }
            catch (Exception e) { Log.Error("AUTOTEST: could not read the request", e); }
            if (!asked) return false;
            Log.Info("AUTOTEST requested");
            Report.Add("BattletechUCU co-op unattended self test, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", mod v" + CoopCore.ModVersion);
            Report.Add("Impersonate Player with Players 2-4; the newest ship save and the newest battle save, any mode");
            return true;
        }

        static void Advance(GameInstance game)
        {
            if (game == null) return;
            bool curtain = Unity.LoadingCurtainUp();
            MainMenu menu = game.Simulation == null && game.Combat == null && !curtain ? UnityEngine.Object.FindAnyObjectByType<MainMenu>() : null;
            if (menu == null) _menuSince = 0; else if (_menuSince == 0) _menuSince = Now;
            bool menuSettled = menu != null && Now - _menuSince > 6f;

            if (_phases == null)
            {
                if (!menuSettled) return; // let the main menu and its saves list settle
                Plan(game);
                _i = 0;
                Begin(Step.Load);
                return;
            }
            if (_i >= _phases.Count) { Finish(); return; }
            Phase ph = _phases[_i];
            float waited = Now - _since;

            switch (_step)
            {
                case Step.Menu: // back to the main menu before the next save
                    if (menuSettled) { Begin(Step.Load); return; }
                    if (menu == null && !curtain && _poke == 0 && waited > 1f) { _poke = 1; LoadTransitioning.Instance.GoToMainMenu(); }
                    if (waited > 150f) { Record(ph.Name, "back to the main menu", false, "still not at the main menu after 150 s"); Finish(); }
                    return;

                case Step.Load:
                    if (game.Simulation != null || game.Combat != null) { Begin(Step.Menu); return; }
                    if (!menuSettled) return;
                    CoopCore.Settings.ImpersonatePlayer = true;
                    CyclePlayers.ActingPlayer = 1;
                    CoopMenu.PlayersChanged();
                    Log.Info("AUTOTEST " + ph.Name + ": loading " + Describe(ph.Slot));
                    BeginResume.Invoke(menu, new object[] { ph.Slot });
                    Begin(Step.Wait);
                    return;

                case Step.Wait:
                {
                    bool there = ph.Battle ? game.Combat != null : game.Simulation != null && game.Combat == null;
                    if (there && !curtain)
                    {
                        if (_poke == 0) { _poke = Now; return; }
                        bool hosted = CampaignSessionHost.Active != null;
                        if (Now - _poke < 15f || (!hosted && Now - _poke < 75f)) return; // settle; AutoHost opens the party
                        Record(ph.Name, "loaded " + Describe(ph.Slot), true, "");
                        Record(ph.Name, "party hosted", hosted, hosted ? FixedLanceSplitPatch.ClientCount(CampaignSessionHost.Active) + " real friends connected, pretend Players 2-4 on" : "no co-op session after 75 s");
                        Begin(Step.Checks);
                        return;
                    }
                    if (waited > 300f) { Record(ph.Name, "load " + Describe(ph.Slot), false, "not loaded after 300 s"); Next(); }
                    return;
                }

                case Step.Checks:
                    if (!ph.Battle) ShipChecks(game, ph.Name);
                    SelfTestAsEveryone(ph.Name);
                    if (ph.Battle) Begin(Step.Win); else Begin(Step.Shot);
                    return;

                case Step.Shot: // a picture of COOP > MECHS (WHO PILOTS WHAT) on the ship, for a person to look at
                    if (_poke == 0)
                    {
                        _poke = Now;
                        bool open = CoopScreen.ShowForDev(CoopPages.Tab.Mechs, 0, null);
                        if (!open) { Record(ph.Name, "COOP > MECHS opens", false, "the COOP screen didn't open"); Next(); }
                        return;
                    }
                    if (_shotAt == 0)
                    {
                        if (Now - _poke < 3f) return; // let the page draw
                        _shotAt = Now;
                        try { File.Delete(ShotFile); } catch (Exception) { }
                        // UnityEngine.ScreenCapture lives in a module the mod doesn't reference: called by name.
                        Type capture = Type.GetType("UnityEngine.ScreenCapture, UnityEngine.ScreenCaptureModule");
                        capture?.GetMethod("CaptureScreenshot", new[] { typeof(string) })?.Invoke(null, new object[] { ShotFile });
                        return;
                    }
                    if (Now - _shotAt < 3f) return; // the picture is written at the end of a frame
                    CoopScreen.CloseForDev();
                    Record(ph.Name, "COOP > MECHS opens", File.Exists(ShotFile), File.Exists(ShotFile) ? "screenshot: " + ShotFile : "no screenshot was written");
                    _shotAt = 0;
                    Next();
                    return;

                case Step.Win:
                {
                    CombatGameState combat = game.Combat;
                    if (combat == null) { Record(ph.Name, "WIN MISSION", false, "no battle"); Next(); return; }
                    bool won = WinMission.Win(combat, "unattended self test");
                    Record(ph.Name, "WIN MISSION", won, won ? "every objective done" : WinMission.Allowed(combat) ? "the battle was already over" : "refused: not the host");
                    if (won) Begin(Step.Results); else Next();
                    return;
                }

                case Step.Results: // click through the results and salvage screens until the ship (or the main menu) is back
                {
                    bool back = ph.Skirmish ? game.Combat == null && !curtain : game.Simulation != null && game.Combat == null && !curtain;
                    if (back) { Begin(Step.After); return; }
                    if (Now - _poke > 3f) { _poke = Now; ClickThrough(); }
                    if (waited > 240f) { Record(ph.Name, "results screens", false, "the battle didn't hand back after 240 s"); Next(); }
                    return;
                }

                case Step.After:
                    if (waited < 15f) return;
                    if (ph.Skirmish) { Record(ph.Name, "back from the battle", true, "the skirmish ended"); Next(); return; }
                    Record(ph.Name, "back on the ship", true, "");
                    SelfTest.Run();
                    SelfTest.Check party = SelfTest.Last.FirstOrDefault(c => c.Name == "Party after a mission");
                    Record(ph.Name, "party after the mission", party?.Result == SelfTest.Result.Pass, party == null ? "check not found" : party.Detail);
                    Next();
                    return;
            }
        }

        /// <summary>The phases: the newest save made on the ship and the newest made in battle, whatever their mode.</summary>
        static void Plan(GameInstance game)
        {
            _phases = new List<Phase>();
            SaveGameStructure saves = game.SaveManager?.GameInstanceSaves;
            if (saves == null) { Record("harness", "saves", false, "the game's save list isn't ready"); return; }
            List<SlotModel> slots = saves.GetAllSlots()?.Where(s => s != null).OrderByDescending(s => s.SaveTime).ToList() ?? new List<SlotModel>();
            Report.Add("Saves: " + slots.Count + " (" + slots.Count(s => s.IsCampaign) + " Campaign, " + slots.Count(s => s.IsCareer) + " Career, "
                       + slots.Count(s => s.IsSkirmish) + " skirmish; " + slots.Count(s => s.HasCombatData) + " made in battle)");
            SlotModel ship = slots.FirstOrDefault(s => !s.HasCombatData && !s.IsSkirmish), battle = slots.FirstOrDefault(s => s.HasCombatData);
            if (ship != null) _phases.Add(new Phase { Battle = false, Slot = ship });
            else Record("ship", "ship save", null, "no save made on the ship");
            if (battle != null) _phases.Add(new Phase { Battle = true, Slot = battle });
            else Record("battle", "battle save", null, "no save made in battle: save once mid-mission");
        }

        static void ShipChecks(GameInstance game, string name)
        {
            CampaignSessionHost host = CampaignSessionHost.Active;
            SimGameState sim = game.Simulation;
            if (host == null || sim == null) { Record(name, "seats own their gear", null, "needs the party hosted"); return; }

            // Seats own their gear: a real bay Mech and MechWarrior given to each of seats 2-4 in turn; only that seat's
            // player may change it, everyone else (the host too) is refused. Put back afterwards.
            MechDef mech = sim.ActiveMechs.Values.FirstOrDefault(m => m != null && !string.IsNullOrEmpty(m.GUID));
            Pilot pilot = sim.PilotRoster.FirstOrDefault(p => p?.pilotDef?.Description?.Id != null);
            foreach (var (isPilot, id, label) in new[] { (false, mech?.GUID, mech?.Description?.UIName), (true, pilot?.pilotDef?.Description?.Id, pilot?.Callsign) })
            {
                string what = isPilot ? "MechWarrior" : "Mech";
                if (id == null) { Record(name, "seats own their " + what + "s", null, "no " + what + " on the ship"); continue; }
                int before = LanceSplit.Gear.SeatOf(isPilot, id);
                var wrong = new List<string>();
                try
                {
                    for (int owner = 2; owner <= LanceSplit.MaxPlayers; owner++)
                    {
                        LanceSplit.Gear.Give(isPilot, id, owner);
                        for (int me = 1; me <= LanceSplit.MaxPlayers; me++)
                        {
                            string meId = me == 1 ? MechClaimStore.HostId(host) : SimulatedGuest.IdOf(me);
                            bool refused = CheckOutSync.SeatRefusal(host, isPilot, id, meId) != null;
                            if (refused != (me != owner)) wrong.Add("Player " + me + (refused ? " refused" : " allowed") + " on Player " + owner + "'s");
                        }
                    }
                }
                finally { LanceSplit.Gear.Give(isPilot, id, before); }
                Record(name, "seats own their " + what + "s", wrong.Count == 0,
                    wrong.Count == 0 ? label + " given to Players 2, 3 and 4 in turn: only its seat's player could change it" : string.Join("; ", wrong.ToArray()));
            }

            // CHECKED OUT: a MechWarrior checked out to Player 3 shows under Player 3, and Player 2 is kept out.
            if (pilot != null)
            {
                string id = pilot.pilotDef.Description.Id, p3 = SimulatedGuest.IdOf(3);
                PilotCheckouts store = PilotCheckout.For(host);
                try
                {
                    string blocker = store.CheckOut(id, p3, MechClaimStore.Present(host));
                    CheckOutSync.Refresh();
                    string text = CheckOutSync.TextFor(p3);
                    string other = store.BlockerFor(id, SimulatedGuest.IdOf(2), MechClaimStore.Present(host));
                    bool ok = blocker == null && text != null && text.Contains(pilot.Callsign) && other == p3;
                    Record(name, "CHECKED OUT shown", ok, ok ? "Player 3 training " + pilot.Callsign + ": \"" + text + "\"; Player 2 kept out"
                        : "list \"" + text + "\", blocker " + blocker + ", Player 2 saw " + other);
                }
                finally { store.CheckIn(id, p3); CheckOutSync.Refresh(); }
            }

            // KICK and BAN: UCU's join gate is reachable (pretend players can't be kicked; a real friend is needed for the rest).
            var gate = Player2Seat.ServerRef(host)?.JoinGate;
            bool pretendLeftAlone = !CoopMenu.Kick(SimulatedGuest.IdOf(2), ban: false);
            Record(name, "KICK and BAN ready", gate != null && pretendLeftAlone, gate == null ? "UCU's join gate wasn't found" : "UCU's kick and ban found; pretend players are left alone");
        }

        static void SelfTestAsEveryone(string name)
        {
            int acting = CyclePlayers.ActingPlayer;
            try
            {
                for (int n = 1; n <= LanceSplit.MaxPlayers; n++)
                {
                    CyclePlayers.ActingPlayer = n;
                    SelfTest.Run();
                    var fails = SelfTest.Last.Where(c => c.Result == SelfTest.Result.Fail).ToList();
                    int passes = SelfTest.Last.Count(c => c.Result == SelfTest.Result.Pass);
                    Record(name, "SELF TEST as Player " + n, fails.Count == 0,
                        passes + " passed, " + fails.Count + " failed, " + SelfTest.Last.Count(c => c.Result == SelfTest.Result.Skip) + " skipped" +
                        (fails.Count == 0 ? "" : ": " + string.Join("; ", fails.Select(f => f.Name + " (" + f.Detail + ")").ToArray())));
                }
            }
            finally { CyclePlayers.ActingPlayer = acting; }
        }

        /// <summary>The after-action screens: the battle's mission-end screen, then CONTINUE on the results and the salvage screen.</summary>
        static void ClickThrough()
        {
            foreach (CombatHUDMissionEnd end in UnityEngine.Object.FindObjectsByType<CombatHUDMissionEnd>(FindObjectsSortMode.None))
                if (end != null && end.isActiveAndEnabled) { Log.Info("AUTOTEST: mission end CONTINUE"); end.ReceiveButtonPress("Exit"); }
            foreach (MissionResults r in UnityEngine.Object.FindObjectsByType<MissionResults>(FindObjectsSortMode.None))
                if (r != null && r.isActiveAndEnabled) { Log.Info("AUTOTEST: results CONTINUE"); r.ScreenContinueClicked(); }
            foreach (AAR_SalvageScreen s in UnityEngine.Object.FindObjectsByType<AAR_SalvageScreen>(FindObjectsSortMode.None))
                if (s != null && s.isActiveAndEnabled) { Log.Info("AUTOTEST: salvage CONTINUE"); s.ReceiveButtonPress("Continue"); }
        }

        static string Describe(SlotModel s) =>
            s == null ? "?" : (s.IsCareer ? "Career" : s.IsSkirmish ? "skirmish" : "Campaign") + " \"" + (s.CompanyName ?? "?") + "\" saved " + s.SaveTime.ToString("yyyy-MM-dd HH:mm") + (s.HasCombatData ? " in battle" : " on the ship");

        static void Begin(Step step) { _step = step; _since = Now; _poke = 0; }

        static void Next()
        {
            _i++;
            Begin(Step.Menu);
        }

        /// <summary>One result: pass (true), fail (false) or skip (null).</summary>
        static void Record(string phase, string check, bool? ok, string detail)
        {
            string r = ok == null ? "SKIP" : ok.Value ? "PASS" : "FAIL";
            if (ok == null) _skip++; else if (ok.Value) _pass++; else _fail++;
            string line = r + "  [" + phase + "] " + check + (string.IsNullOrEmpty(detail) ? "" : ": " + detail);
            Report.Add(line);
            Log.Info("AUTOTEST " + line);
        }

        static void Finish()
        {
            if (_finished) return;
            _finished = true;
            Report.Add("Total: " + _pass + " passed, " + _fail + " failed, " + _skip + " skipped");
            Log.Info("AUTOTEST done: " + _pass + " passed, " + _fail + " failed, " + _skip + " skipped");
            try { Directory.CreateDirectory(Dir); File.WriteAllLines(ReportFile, Report.ToArray()); }
            catch (Exception e) { Log.Error("AUTOTEST: could not write the report", e); }
            Application.Quit();
        }
    }
}
