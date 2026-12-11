using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Server;
using UnityEngine;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// What the COOP screen shows, apart from how it is drawn: each tab is a list of sub-tabs (the game's Settings
    /// sub-tab bar, as Video has BASIC / ADVANCED), each sub-tab a list of items: section titles, notes, the NEXT
    /// banner and rows (a title, a muted detail, an optional player colour, and controls on the right: buttons,
    /// checkboxes and a row of seat choices). CoopScreen draws it with the game's own Settings pieces; CoopWindow (the
    /// fallback) draws the same items with IMGUI. Built fresh every refresh from the game's state; the actions only call
    /// the same menu actions as before (CoopMenu, Seats, MechOwnership, ...).
    /// </summary>
    internal static class CoopPages
    {
        internal enum ItemKind { Section, Note, Banner, Row }
        internal enum ControlKind { Button, Check, Choice }

        internal sealed class Control
        {
            public ControlKind Kind;
            public string Text;
            public bool Enabled = true, Primary, On;
            /// <summary>A risky button: the first click turns it into CONFIRM, the second does it.</summary>
            public string ConfirmId;
            public string[] Choices;
            public int Chosen;
            public Func<int, int> ColourOf;
            public Action Click;
            public Action<int> Pick;
            /// <summary>Closes the COOP screen before acting (it opens something of the game's).</summary>
            public bool Closes;

            public string Signature() =>
                Kind + "/" + Text + "/" + Enabled + Primary + On + "/" + (Choices == null ? "" : string.Join("|", Choices) + "#" + Chosen +
                "#" + string.Join(",", Enumerable.Range(0, Choices.Length).Select(i => ColourOf == null ? "" : ColourOf(i).ToString()).ToArray()));
        }

        internal sealed class Item
        {
            public ItemKind Kind;
            /// <summary>Section: its title. Banner: the next step's title. Row: the row's main text (rich text).</summary>
            public string Title;
            /// <summary>Section: the muted note beside the title. Note and Banner: the paragraph. Row: the muted detail.</summary>
            public string Text;
            /// <summary>Row: a player's colour square before the title (-1 = none).</summary>
            public int Colour = -1;
            /// <summary>Row: the share of the row the seat choices may take.</summary>
            public float ChoiceShare = 0.5f;
            public readonly List<Control> Controls = new List<Control>();

            public string Signature() => Kind + "/" + Title + "/" + Text + "/" + Colour + "/" + string.Join(";", Controls.Select(c => c.Signature()).ToArray());
        }

        internal sealed class Page
        {
            public string Title;
            public readonly List<Item> Items = new List<Item>();

            internal Item Section(string title, string note = null) => Add(new Item { Kind = ItemKind.Section, Title = title, Text = note });
            internal Item Note(string text) => Add(new Item { Kind = ItemKind.Note, Text = text });
            internal Item Banner(string title, string text) => Add(new Item { Kind = ItemKind.Banner, Title = title, Text = text });
            internal Item Row(string title, string detail = null, int colour = -1) => Add(new Item { Kind = ItemKind.Row, Title = title, Text = detail, Colour = colour });
            Item Add(Item i) { Items.Add(i); return i; }
        }

        /// <summary>A row's detail with a note after it ("AS7-D   CHECKED OUT (Ryan)"); either may be missing.</summary>
        static string Note(string detail, string note) =>
            string.IsNullOrEmpty(note) ? detail : string.IsNullOrEmpty(detail) ? note : detail + "   " + note;

        internal static Control Button(string text, Action click, bool enabled = true, bool primary = false, string confirmId = null, bool closes = false) =>
            new Control { Kind = ControlKind.Button, Text = text, Click = click, Enabled = enabled, Primary = primary, ConfirmId = confirmId, Closes = closes };
        internal static Control Check(bool on, Action click, bool enabled = true) =>
            new Control { Kind = ControlKind.Check, On = on, Click = click, Enabled = enabled };
        internal static Control Choice(string[] names, int chosen, Func<int, int> colourOf, Action<int> pick, bool enabled) =>
            new Control { Kind = ControlKind.Choice, Choices = names, Chosen = chosen, ColourOf = colourOf, Pick = pick, Enabled = enabled };

        internal static string Signature(IList<Page> pages) => string.Join("\n", pages.Select(p => p.Title + ":" + string.Join("\n", p.Items.Select(i => i.Signature()).ToArray())).ToArray());

        // ---------------------------------------------------------------- state

        internal enum Tab { Players, Mechs, Cheats, Options, SelfTest }

        internal static bool InGame => UnityGameInstance.BattleTechGame?.Simulation != null || UnityGameInstance.BattleTechGame?.Combat != null;

        /// <summary>A party is open: hosting, or connected to a host (also while the party waits at the main menu).</summary>
        internal static bool InSession => CampaignSessionHost.Active != null || CampaignPermissions.IsClient;

        internal static bool Host => !CampaignPermissions.IsClient;

        /// <summary>UCU joins and hosts over Steam's relay (SteamSocketEndpoint.Selected: Steam running, no -netTransport lidgren).</summary>
        static bool SteamRelayOn()
        {
            try { return SteamSocketEndpoint.Selected; } catch { return false; }
        }

        internal static string Me => CyclePlayers.ActingId;

        /// <summary>
        /// Which tabs show. At the main menu: PLAYERS (the party and its seats), MECHS (the seats' Mechs, changed once a
        /// save is loaded) and OPTIONS; CHEATS and SELF TEST need a game.
        /// </summary>
        internal static bool Shown(Tab t) => InGame || t == Tab.Players || t == Tab.Mechs || t == Tab.Options;

        internal static string TabName(Tab t) => t == Tab.Mechs ? "MECHS" : t == Tab.SelfTest ? "SELF TEST" : t.ToString().ToUpperInvariant();

        internal static string Status()
        {
            int n = CoopMenu.Players().Count;
            if (!InGame) return !InSession ? "MAIN MENU  ·  NO PARTY YET" : "MAIN MENU  ·  PARTY OF " + n;
            if (CampaignPermissions.IsClient) return "PLAYING IN " + (CoopMenu.Players().FirstOrDefault(p => p.Host)?.Name ?? "THE HOST").ToUpperInvariant() + "'S CAMPAIGN";
            if (CampaignSessionHost.Active == null) return "NOT HOSTING YET";
            return "HOSTING  ·  " + n + (n == 1 ? " PLAYER" : " PLAYERS");
        }

        /// <summary>Who is in seat n (1-4): the player here, or the one remembered there who is away, or nobody.</summary>
        internal sealed class SeatInfo
        {
            public int Seat;
            public string Id, Name;
            public bool Here, You, Pretend, Host;
        }

        internal static SeatInfo SeatAt(int seat, List<CoopRules.SessionPlayer> players)
        {
            CoopRules.SessionPlayer p = players.FirstOrDefault(x => x.Seat == seat);
            if (p != null)
                return new SeatInfo { Seat = seat, Id = p.Id, Name = p.Name, Here = true, You = p.Id == Me, Pretend = SimulatedGuest.IsSimulated(p.Id), Host = p.Host };
            string away = seat >= 2 ? Seats.IdOf(seat) : null;
            return new SeatInfo { Seat = seat, Id = away, Name = away == null ? null : CoopMenu.NameOf(away) };
        }

        internal static string SeatName(SeatInfo s) => s.Name ?? (s.Seat == 1 ? "Host" : "Open seat");

        // ---------------------------------------------------------------- tabs

        /// <summary>The sub-tabs of a tab, built from the game's state now.</summary>
        internal static List<Page> Build(Tab tab, bool career)
        {
            switch (tab)
            {
                case Tab.Players: return Players();
                case Tab.Mechs: return Mechs();
                case Tab.Cheats: return Cheats();
                case Tab.Options: return Options();
                default: return SelfTestPages();
            }
        }

        static List<Page> Players()
        {
            var players = CoopMenu.Players();
            var pages = new List<Page>();

            var seats = new Page { Title = "SEATS" };
            pages.Add(seats);
            if (InSession || CoopCore.Settings.ImpersonatePlayer)
            {
                seats.Section("SEATS", Host ? "move a friend to another seat; they take its colour and Mechs" : "the host arranges the seats");
                for (int seat = 1; seat <= LanceSplit.MaxPlayers; seat++)
                {
                    SeatInfo info = SeatAt(seat, players);
                    string tags = (info.Host ? "HOST" : "") + (info.You ? (info.Host ? "  ·  YOU" : "YOU") : "") + (info.Id != null && !info.Here ? "AWAY" : "");
                    string who = "<b>PLAYER " + seat + "</b>   " + (info.Id == null && seat > 1 ? "<color=#9DA6AE>" + SeatName(info) + "</color>" : SeatName(info)) +
                                 (tags.Length > 0 ? "   <color=#9DA6AE>" + tags + "</color>" : "");
                    Item row = seats.Row(who, CoopRules.SeatHoldsText(seat), CoopRules.DefaultColour(seat - 1));
                    // Host: move a friend who is here to another seat (2-4). The host stays Player 1; pretend players keep theirs.
                    if (Host && seat >= 2 && info.Here && !info.Pretend)
                    {
                        var targets = new[] { 2, 3, 4 };
                        string id = info.Id;
                        row.ChoiceShare = 0.33f;
                        row.Controls.Add(Choice(targets.Select(t => "SEAT " + t).ToArray(), Array.IndexOf(targets, seat), i => targets[i] - 1,
                            i => Seats.Move(id, targets[i]), true));
                    }
                }
                // Host: kick or ban a friend who is here (each asks first).
                var guests = players.Where(p => !p.Host && !SimulatedGuest.IsSimulated(p.Id)).ToList();
                if (Host && InSession && guests.Count > 0)
                {
                    seats.Section("KICK OR BAN", "kick: out of the party, may come back on a new invite; ban: kept out of this campaign");
                    foreach (var g in guests)
                    {
                        string id = g.Id;
                        Item row = seats.Row(g.Name, g.Seat >= 1 ? "Player " + g.Seat : "no seat", g.Seat >= 1 ? CoopRules.DefaultColour(g.Seat - 1) : -1);
                        row.Controls.Add(Button("KICK", () => CoopMenu.Kick(id, ban: false), confirmId: "kick " + id));
                        row.Controls.Add(Button("BAN", () => CoopMenu.Kick(id, ban: true), confirmId: "ban " + id));
                    }
                }
                var unseated = players.Where(p => p.Seat == 0).ToList();
                if (unseated.Count > 0) seats.Note("Watching without a seat: " + string.Join(", ", unseated.Select(p => p.Name).ToArray()) + " (all four seats are taken).");
            }

            // Skirmish teams (SkirmishCoop only): the host puts each seat on Team 1 or Team 2.
            if (ModFlags.On(ModFlags.SkirmishCoop) && (InSession || CoopCore.Settings.ImpersonatePlayer))
            {
                var teams = new Page { Title = "TEAMS" };
                pages.Add(teams);
                teams.Section("SKIRMISH TEAMS", Host ? "put each seat on a team; all on Team 1 is co-op against the AI" : "the host picks the teams");
                var seated = new List<int>();
                for (int seat = 1; seat <= LanceSplit.MaxPlayers; seat++)
                {
                    SeatInfo info = SeatAt(seat, players);
                    if (info.Here || seat == 1) seated.Add(seat);
                    int s = seat;
                    Item row = teams.Row("<b>PLAYER " + seat + "</b>   " + SeatName(info), null, CoopRules.DefaultColour(seat - 1));
                    row.ChoiceShare = 0.33f;
                    row.Controls.Add(Choice(new[] { "TEAM 1", "TEAM 2" }, SkirmishTeams.TeamOf(seat) - 1, i => CoopRules.DefaultColour(i), i => SkirmishTeams.Set(s, i + 1), Host));
                }
                teams.Note(CoopRules.SkirmishTeamsText(SkirmishTeams.Plan, seated));
                teams.Note("Teams are kept for now: a skirmish still starts as co-op against the AI until team battles are built (SkirmishCoop docs\\design.md).");
            }

            if (Host)
            {
                var invite = new Page { Title = "INVITE" };
                pages.Add(invite);
                invite.Section("INVITE A FRIEND");
                bool canInvite = InGame && players.Count < LanceSplit.MaxPlayers;
                invite.Row(!InGame ? "At the main menu, invite from Steam: they join once your save loads"
                    : players.Count >= LanceSplit.MaxPlayers ? "The party is full (four players)" : "Invite a Steam friend into your party")
                    .Controls.Add(Button("INVITE FRIEND", CoopMenu.InviteFriend, canInvite, true));
                invite.Section("CONNECTION");
                invite.Row(CoopRules.ConnectionText(SteamRelayOn()));

                // UCU 2.4.4-5B moved its block list into a window opened from the MULTIPLAYER panel, which COOP replaces.
                if (CoopMenu.BlockedPlayersOpen != null)
                {
                    var blocked = new Page { Title = "BLOCKED" };
                    pages.Add(blocked);
                    blocked.Section("BLOCKED PLAYERS");
                    blocked.Row("See or unblock the players UCU keeps out of your games")
                        .Controls.Add(Button("BLOCKED PLAYERS", () => CoopMenu.OpenBlockedPlayers(), closes: true));
                }
            }
            return pages;
        }

        static List<Page> Mechs()
        {
            CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
            var players = CoopMenu.Players();
            bool editable = Host && InGame;
            var pages = new List<Page>();

            if (!InGame && !InSession)
            {
                var none = new Page { Title = "SEATS" };
                none.Section("SEATS");
                none.Note("No party yet. Load or start a save.");
                pages.Add(none);
                return pages;
            }

            var seatNames = Enumerable.Range(1, LanceSplit.MaxPlayers).Select(n => SeatAt(n, players)).ToList();
            string[] buttons = seatNames.Select(i => i.Host || i.Pretend || i.Id == null || string.IsNullOrEmpty(i.Name) ? "P" + i.Seat : "P" + i.Seat + " " + i.Name.ToUpperInvariant()).ToArray(); // the host is always P1

            if (InGame)
            {
                var lance = new Page { Title = "LANCE" };
                pages.Add(lance);
                if (combat == null)
                {
                    lance.Section("LANCE", "the seat that commands each Mech on the next contract");
                    var pilots = CoopMenu.PlannedPilots();
                    for (int slot = 0; slot < CoopRules.MinLanceSlots; slot++)
                    {
                        pilots.TryGetValue(slot, out var pm);
                        int pick = Mathf.Clamp((int)LanceSplit.Planned(slot), 1, LanceSplit.MaxPlayers) - 1;
                        int s = slot;
                        lance.Row(SlotTitle(slot, pm.pilot, pm.mech))
                            .Controls.Add(Choice(buttons, pick, i => i, i => CoopMenu.SetPlanned(s, LanceSplit.Seat(i + 1)), editable));
                    }
                }
                else
                {
                    lance.Section("LANCE", "this battle: the seat that commands each Mech");
                    for (int slot = 0; slot < CoopMenu.LanceSize(combat); slot++)
                    {
                        AbstractActor a = MechOwnership.ActorInSlot(combat, slot);
                        if (a == null) continue;
                        string now = MechOwnership.OwnerIdOf(combat, a), want = BattleSeats.IntendedOwner(combat, slot);
                        string pending = now != null && want != null && now != want ? "<color=#F5A31A>  changes hands after this turn</color>" : "";
                        int pick = Mathf.Clamp((int)LanceSplit.Planned(slot), 1, LanceSplit.MaxPlayers) - 1;
                        bool may = editable && (CampaignSessionHost.Active != null || CyclePlayers.Active(combat));
                        int s = slot;
                        lance.Row(SlotTitle(slot, a.GetPilot()?.Callsign, a.Nickname + pending))
                            .Controls.Add(Choice(buttons, pick, i => i, i =>
                            {
                                CoopMenu.SetPlanned(s, LanceSplit.Seat(i + 1));
                                MechOwnership.Assign(combat, a, BattleSeats.IntendedOwner(combat, s)); // now if it can; else BattleSeats does it between turns
                            }, may));
                    }
                }
                if (editable)
                {
                    var here = players.Where(p => p.Seat >= 1).Select(p => p.Seat).ToList();
                    lance.Section("QUICK");
                    lance.Row("Deal the Mechs out in turn to everyone here")
                        .Controls.Add(Button("SHARE EVENLY", () => CoopMenu.SetPlan(CoopRules.SharedPlan(here), "share evenly"), here.Count > 1));
                    lance.Row("Give every Mech to the host")
                        .Controls.Add(Button("ALL TO PLAYER 1", () => CoopMenu.SetPlan(CoopRules.SharedPlan(new[] { 1 }), "all to Player 1")));
                }
            }

            // What each seat holds from the ship: Mechs from the bay and MechWarriors (SeatGear, kept in the save). Whoever
            // sits in the seat later picks them up; the lance follows them (a slot goes to the seat owning its Mech or MechWarrior).
            SimGameState sim = UnityGameInstance.BattleTechGame?.Simulation;
            if (sim != null && combat == null)
            {
                int mySeat = Host ? 1 : Seats.Book.SeatOf(CoopMenu.LocalId);
                string[] gearNames = new[] { "NONE" }.Concat(buttons).ToArray();
                Func<int, int> gearColour = i => i == 0 ? 0 : i - 1;

                Control GearControl(bool pilot, string id, string label)
                {
                    int seat = LanceSplit.Gear.SeatOf(pilot, id);
                    if (Host) return Choice(gearNames, seat, gearColour, i => CoopMenu.GiveGear(pilot, id, i, label), true);
                    if (seat == 0) return Button("TAKE", () => CoopMenu.GiveGear(pilot, id, mySeat, label), mySeat >= 2);
                    if (seat == mySeat) return Button("GIVE BACK", () => CoopMenu.GiveGear(pilot, id, 0, label));
                    return Button("PLAYER " + seat, null, false);
                }

                var bay = new Page { Title = "BAY" };
                pages.Add(bay);
                bay.Section("MECH BAY", "the seat each Mech belongs to; its lance slot follows it");
                foreach (var kv in sim.ActiveMechs.OrderBy(k => k.Key))
                {
                    MechDef mech = kv.Value;
                    if (mech == null || string.IsNullOrEmpty(mech.GUID)) continue;
                    string label = mech.Description?.UIName ?? mech.Name;
                    int seat = LanceSplit.Gear.SeatOf(false, mech.GUID);
                    bay.Row(label, Note(mech.Chassis?.VariantName, CheckOutSync.RowNote(false, mech.GUID)), seat >= 1 ? CoopRules.DefaultColour(seat - 1) : -1)
                        .Controls.Add(GearControl(false, mech.GUID, label));
                }

                var crew = new Page { Title = "MECHWARRIORS" };
                pages.Add(crew);
                crew.Section("MECHWARRIORS", "the seat each MechWarrior belongs to; a slot with no seat's Mech follows its MechWarrior");
                foreach (Pilot p in new[] { sim.Commander }.Concat(sim.PilotRoster))
                {
                    string id = p?.pilotDef?.Description?.Id;
                    if (string.IsNullOrEmpty(id)) continue;
                    int seat = LanceSplit.Gear.SeatOf(true, id);
                    crew.Row(p.Callsign, CheckOutSync.RowNote(true, id), seat >= 1 ? CoopRules.DefaultColour(seat - 1) : -1)
                        .Controls.Add(GearControl(true, id, p.Callsign));
                }
            }

            // Each seat and what it holds: Mechs, or spectating. SPECTATE gives a seat's Mechs back to Player 1.
            var seatsPage = new Page { Title = "SEATS" };
            pages.Add(seatsPage);
            seatsPage.Section("SEATS", "a seat can have any number of Mechs, or none");
            foreach (SeatInfo info in seatNames)
            {
                Item row = seatsPage.Row("<b>PLAYER " + info.Seat + "</b>   " + SeatName(info), CoopRules.SeatHoldsText(info.Seat)
                    + CoopRules.SeatGearText(LanceSplit.Gear.Count(info.Seat, false), LanceSplit.Gear.Count(info.Seat, true)), CoopRules.DefaultColour(info.Seat - 1));
                bool spectating = LanceSplit.Spectates(LanceSplit.Seat(info.Seat), CoopRules.MinLanceSlots);
                if (editable && info.Seat >= 2 && !spectating)
                {
                    int seat = info.Seat;
                    row.Controls.Add(Button("SPECTATE", () =>
                    {
                        var plan = LanceSplit.Plan;
                        for (int i = 0; i < plan.Length; i++) if (plan[i] == LanceSplit.Seat(seat)) plan[i] = SlotOwner.Host;
                        CoopMenu.SetPlan(plan, "Player " + seat + " spectates");
                    }));
                }
            }
            return pages;
        }

        static string SlotTitle(int slot, string pilot, string mech) =>
            "<b>" + (slot + 1) + "</b>   " + (string.IsNullOrEmpty(pilot) && string.IsNullOrEmpty(mech) ? "<color=#9DA6AE>Mech " + (slot + 1) + "</color>"
                : (pilot ?? "") + (string.IsNullOrEmpty(mech) ? "" : "<color=#9DA6AE>  " + mech + "</color>"));

        static List<Page> Cheats()
        {
            CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
            var bay = new Page { Title = "MECH BAY" };
            bay.Section("REPAIR ALL", "each button asks once more before it acts");
            bay.Row("Every Mech in the Mech Bay fully repaired now", "Structure, armour, components. Free, no repair time.")
                .Controls.Add(Button("REPAIR ALL", RepairAll.Run, combat == null && (Host || GuestShip.GuestSends), confirmId: "repair"));
            if (combat != null) bay.Note("On the ship only.");

            var mission = new Page { Title = "MISSION" };
            mission.Section("WIN MISSION", "each button asks once more before it acts");
            mission.Row("Win this mission at the most the contract pays", "Every objective completes: full C-Bills, salvage share and reputation.")
                .Controls.Add(Button("WIN MISSION", () => WinMission.Win(combat, "COOP window"), combat != null && WinMission.Allowed(combat), confirmId: "win", closes: true));
            if (combat == null) mission.Note("In battle only.");
            return new List<Page> { bay, mission };
        }

        static List<Page> Options()
        {
            bool inBattle = UnityGameInstance.BattleTechGame?.Combat != null;
            var solo = new Page { Title = "SOLO TESTING" };
            solo.Section("SOLO TESTING");
            solo.Row("IMPERSONATE PLAYER").Controls.Add(Check(CoopCore.Settings.ImpersonatePlayer, () => CoopMenu.SetImpersonate(!CoopCore.Settings.ImpersonatePlayer), Host));
            if (CoopCore.Settings.ImpersonatePlayer)
            {
                var numbers = Enumerable.Range(1, CyclePlayers.Count).Select(n => "PLAYER " + n).ToArray();
                int acting = Mathf.Clamp(CyclePlayers.ActingPlayer, 1, CyclePlayers.Count) - 1;
                solo.Row("ACTING AS").Controls.Add(Choice(numbers, acting, i => CoopMenu.ColourOf(CyclePlayers.IdOf(i + 1), i), i => CoopMenu.SetActing(i + 1), true));
            }

            var gamePage = new Page { Title = "GAME" };
            gamePage.Section("GAME");
            gamePage.Row("SKIP INTROS").Controls.Add(Check(SkipIntros.On, () => SkipIntros.On = !SkipIntros.On));

            var display = new Page { Title = "DISPLAY" };
            display.Section("DISPLAY");
            display.Row("PLAYERS LIST ON SCREEN").Controls.Add(Check(CoopCore.Settings.ShowPlayersOverlay, () => CoopCore.Settings.ShowPlayersOverlay = !CoopCore.Settings.ShowPlayersOverlay));

            var about = new Page { Title = "ABOUT" };
            about.Section("ABOUT");
            about.Row(CoopCore.ProductName + " v" + CoopCore.ModVersion)
                .Controls.Add(Button("NEWS", ModNews.ShowNow));
            return new List<Page> { gamePage, solo, display, about };
        }

        static List<Page> SelfTestPages()
        {
            var run = new Page { Title = "RUN" };
            run.Section("SELF TEST");
            run.Row(SelfTest.Last.Count == 0 ? "Check that co-op is working in this game" : "Last run " + SelfTest.RanAt.ToString("HH:mm:ss"))
                .Controls.Add(Button("RUN SELF TEST", SelfTest.Run, true, true));
            var pages = new List<Page> { run };
            if (SelfTest.Last.Count == 0) return pages;

            var results = new Page { Title = "RESULTS" };
            results.Section("RESULTS", SelfTest.Last.Count(c => c.Result == SelfTest.Result.Pass) + " passed, " +
                                       SelfTest.Last.Count(c => c.Result == SelfTest.Result.Fail) + " failed, " +
                                       SelfTest.Last.Count(c => c.Result == SelfTest.Result.Skip) + " not checked here");
            foreach (SelfTest.Check c in SelfTest.Last)
            {
                string mark = c.Result == SelfTest.Result.Pass ? "<color=#5BD16A><b>PASS</b></color>"
                            : c.Result == SelfTest.Result.Fail ? "<color=#FF5A4F><b>FAIL</b></color>" : "<color=#9DA6AE>—</color>";
                results.Row(mark + "   " + c.Name, c.Detail);
            }
            pages.Add(results);
            return pages;
        }
    }
}
