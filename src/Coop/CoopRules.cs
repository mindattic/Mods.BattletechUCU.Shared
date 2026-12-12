using System;
using System.Collections.Generic;
using System.Linq;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop
{
    /// <summary>
    /// Everything the patches decide, as plain functions with no game types, so tests/ can check it without the game.
    /// The patches only read UCU's state, call these, and write the result back.
    /// </summary>
    public static class CoopRules
    {
        /// <summary>What a player with no Mechs is: they see everything and command nothing.</summary>
        public const string Spectating = "spectating";

        public const int MinLanceSlots = 4;

        /// <summary>The session size to host with: the MaxPlayers setting kept to 2-4 (UCU allows at most 4).</summary>
        public static int SessionSize(int setting) => Math.Max(2, Math.Min(LanceSplit.MaxPlayers, setting));

        /// <summary>Which guest the lance split uses: the one real guest; with nobody connected, the simulated one in test mode; otherwise none.</summary>
        public static string GuestForSplit(IList<string> connectedGuestIds, bool simulateGuest, string simulatedGuestId)
        {
            int count = connectedGuestIds == null ? 0 : connectedGuestIds.Count;
            if (count == 1) return string.IsNullOrEmpty(connectedGuestIds[0]) ? null : connectedGuestIds[0];
            if (count == 0 && simulateGuest) return simulatedGuestId;
            return null; // alone: UCU gives the host everything; 3+ players: UCU's manual assignment
        }

        /// <summary>
        /// The player id in each seat for the lance split (index 0 = seat 1, the host, always ""): the connected
        /// players in the seats the seat book gives them (it remembers each player's seat for the whole session).
        /// Alone with Impersonate Player: the pretend players in seats 2-4. A 5th player has no seat (they spectate).
        /// </summary>
        public static string[] SplitSeats(SeatBook book, IList<string> connectedInOrder, bool impersonate, IList<string> simulatedIds)
        {
            int connected = connectedInOrder == null ? 0 : connectedInOrder.Count(id => !string.IsNullOrEmpty(id));
            if (connected == 0)
            {
                var seats = new string[LanceSplit.MaxPlayers];
                seats[0] = "";
                if (impersonate && simulatedIds != null)
                    for (int i = 0; i < simulatedIds.Count && i + 1 < seats.Length; i++) seats[i + 1] = simulatedIds[i];
                return seats;
            }
            return (book ?? new SeatBook()).Seat(connectedInOrder);
        }

        /// <summary>The seat (Host, Guest, Player3, Player4) a player id sits in, from SplitSeats; None if no seat.</summary>
        public static SlotOwner SeatOf(string[] seats, string playerId, string hostId)
        {
            if (string.IsNullOrEmpty(playerId)) return SlotOwner.None;
            if (playerId == hostId || playerId == "") return SlotOwner.Host;
            for (int i = 1; seats != null && i < seats.Length; i++) if (seats[i] == playerId) return LanceSplit.Seat(i + 1);
            return SlotOwner.None;
        }

        /// <summary>
        /// Who sits in seats 2-4 (Players 2-4), kept for the whole co-op session so a player who drops out and comes
        /// back (or who follows the host through a load, a mission or the main menu) keeps their seat, colour and
        /// Mechs. A new player gets the lowest seat nobody connected holds, preferring one nobody has held.
        /// Memory only: nothing is saved.
        /// </summary>
        public sealed class SeatBook
        {
            readonly Dictionary<string, int> _seats = new Dictionary<string, int>(StringComparer.Ordinal);
            readonly object _lock = new object();

            /// <summary>The remembered seat (2-4) of a player, 0 if none.</summary>
            public int SeatOf(string id)
            {
                lock (_lock) return id != null && _seats.TryGetValue(id, out int s) ? s : 0;
            }

            public Dictionary<string, int> All()
            {
                lock (_lock) return new Dictionary<string, int>(_seats, StringComparer.Ordinal);
            }

            /// <summary>Guest side: the host's seat book.</summary>
            public void Replace(IDictionary<string, int> seats)
            {
                lock (_lock)
                {
                    _seats.Clear();
                    if (seats != null) foreach (var kv in seats) if (!string.IsNullOrEmpty(kv.Key) && kv.Value >= 2 && kv.Value <= LanceSplit.MaxPlayers) _seats[kv.Key] = kv.Value;
                }
            }

            public void Clear() { lock (_lock) _seats.Clear(); }

            /// <summary>
            /// The host puts a player in seat 2-4 (COOP > PLAYERS). Whoever is connected in that seat swaps into the
            /// mover's old seat; someone remembered there who isn't connected is forgotten (they get a free seat when
            /// they come back). Returns whether anything changed. Seats own the Mechs, so the mover takes that seat's.
            /// </summary>
            public bool Move(string id, int seat, ICollection<string> connected)
            {
                if (string.IsNullOrEmpty(id) || seat < 2 || seat > LanceSplit.MaxPlayers) return false;
                lock (_lock)
                {
                    int from = _seats.TryGetValue(id, out int f) ? f : 0;
                    if (from == seat) return false;
                    foreach (string other in _seats.Where(kv => kv.Value == seat && kv.Key != id).Select(kv => kv.Key).ToList())
                    {
                        if (from >= 2 && connected != null && connected.Contains(other)) _seats[other] = from;
                        else _seats.Remove(other);
                    }
                    _seats[id] = seat;
                    return true;
                }
            }

            /// <summary>
            /// Seats the connected players (in connection order) and remembers them: index 0 is the host (""),
            /// index n-1 the player id in seat n, null for an empty seat. Players with no seat left are not seated.
            /// </summary>
            public string[] Seat(IList<string> connectedInOrder)
            {
                var seats = new string[LanceSplit.MaxPlayers];
                seats[0] = "";
                if (connectedInOrder == null) return seats;
                var ids = connectedInOrder.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToList();
                lock (_lock)
                {
                    var unseated = new List<string>();
                    foreach (string id in ids)
                        if (_seats.TryGetValue(id, out int s) && seats[s - 1] == null) seats[s - 1] = id;
                        else unseated.Add(id);
                    foreach (string id in unseated)
                    {
                        int free = -1;
                        for (int i = 1; i < seats.Length && free < 0; i++) if (seats[i] == null && !_seats.ContainsValue(i + 1)) free = i;
                        for (int i = 1; i < seats.Length && free < 0; i++) if (seats[i] == null) free = i; // a seat held by someone gone
                        if (free < 0) { _seats.Remove(id); continue; }
                        foreach (string gone in _seats.Where(kv => kv.Value == free + 1).Select(kv => kv.Key).ToList()) _seats.Remove(gone);
                        seats[free] = id;
                        _seats[id] = free + 1;
                    }
                }
                return seats;
            }
        }

        /// <summary>The seat book for the guests: "ccoop|seats|v1|id:2,id:3" (ids with ':', ',' or '|' are skipped).</summary>
        public static string EncodeSeats(IDictionary<string, int> seats) =>
            SyncPrefix + "seats|v1|" + string.Join(",", (seats ?? new Dictionary<string, int>())
                .Where(c => !string.IsNullOrEmpty(c.Key) && c.Key.IndexOfAny(new[] { ':', ',', '|' }) < 0 && c.Value >= 2 && c.Value <= LanceSplit.MaxPlayers)
                .OrderBy(c => c.Value)
                .Select(c => c.Key + ":" + c.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray());

        /// <summary>Skirmish (SkirmishCoop, owner 2026-12-10): the host puts each of the four seats on a team. Two player
        /// teams; a seat's team is 1 or 2. All on Team 1 is co-op against the AI; any split is player against player.</summary>
        public const int SkirmishTeams = 2;

        /// <summary>A seat's team (1 or 2) from the plan; anything unknown or out of range is Team 1.</summary>
        public static int TeamOf(int[] teamBySeat, int seat) =>
            teamBySeat != null && seat >= 1 && seat < teamBySeat.Length && teamBySeat[seat] >= 1 && teamBySeat[seat] <= SkirmishTeams ? teamBySeat[seat] : 1;

        /// <summary>A new plan: every seat on Team 1 (co-op against the AI, as Skirmish co-op plays now).</summary>
        public static int[] NewTeamPlan() => Enumerable.Repeat(1, LanceSplit.MaxPlayers + 1).ToArray();

        /// <summary>The team plan for the guests: "ccoop|teams|v1|1,2,1,2" (seats 1-4 in order).</summary>
        public static string EncodeTeams(int[] teamBySeat) =>
            SyncPrefix + "teams|v1|" + string.Join(",", Enumerable.Range(1, LanceSplit.MaxPlayers).Select(s => TeamOf(teamBySeat, s).ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray());

        /// <summary>The plan in a teams message, or null if it isn't one. Bad or missing entries are Team 1.</summary>
        public static int[] DecodeTeams(string payload)
        {
            const string head = SyncPrefix + "teams|v1|";
            if (payload == null || !payload.StartsWith(head, StringComparison.Ordinal)) return null;
            int[] plan = NewTeamPlan();
            string[] parts = payload.Substring(head.Length).Split(',');
            for (int s = 1; s <= LanceSplit.MaxPlayers && s - 1 < parts.Length; s++)
                if (int.TryParse(parts[s - 1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int t) && t >= 1 && t <= SkirmishTeams) plan[s] = t;
            return plan;
        }

        /// <summary>What the plan means for the seats that have a player: co-op against the AI, or who plays whom.</summary>
        public static string SkirmishTeamsText(int[] teamBySeat, IEnumerable<int> seated)
        {
            var seats = (seated ?? Enumerable.Empty<int>()).Where(s => s >= 1 && s <= LanceSplit.MaxPlayers).Distinct().OrderBy(s => s).ToList();
            if (seats.Count == 0) return "No players seated yet.";
            var byTeam = seats.GroupBy(s => TeamOf(teamBySeat, s)).OrderBy(g => g.Key).ToList();
            string Names(IEnumerable<int> g) => string.Join(", ", g.Select(s => "Player " + s).ToArray());
            if (byTeam.Count == 1) return "CO-OP: " + Names(byTeam[0]) + " together against the AI.";
            return "PVP: Team 1 (" + Names(byTeam[0]) + ") against Team 2 (" + Names(byTeam[1]) + ").";
        }

        /// <summary>The seats in a seats message, or null if it isn't one. Bad entries are skipped.</summary>
        public static Dictionary<string, int> DecodeSeats(string payload)
        {
            const string head = SyncPrefix + "seats|v1|";
            if (payload == null || !payload.StartsWith(head, StringComparison.Ordinal)) return null;
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string entry in payload.Substring(head.Length).Split(','))
            {
                int colon = entry.LastIndexOf(':');
                if (colon <= 0 || !int.TryParse(entry.Substring(colon + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int s)) continue;
                if (s < 2 || s > LanceSplit.MaxPlayers) continue;
                result[entry.Substring(0, colon)] = s;
            }
            return result;
        }

        /// <summary>
        /// A co-op battle save's launch owners (one per deployed Mech, by player id) rewritten by the lance plan: each
        /// slot to the player in its planned seat if that player is on the record's roster, else to the host.
        /// seatOf: a player's seat (2-4, 0 = none). Returns whether anything is on the roster to seat.
        /// </summary>
        public static bool RewriteOwnersBySeat(List<string> launchOwners, IList<string> roster, string hostId, Func<string, int> seatOf)
        {
            if (launchOwners == null || roster == null || string.IsNullOrEmpty(hostId) || seatOf == null) return false;
            var bySeat = new string[LanceSplit.MaxPlayers + 1];
            foreach (string id in roster)
            {
                if (string.IsNullOrEmpty(id) || string.Equals(id, hostId, StringComparison.Ordinal)) continue;
                int s = seatOf(id);
                if (s >= 2 && s <= LanceSplit.MaxPlayers && bySeat[s] == null) bySeat[s] = id;
            }
            if (bySeat.All(string.IsNullOrEmpty)) return false;
            for (int i = 0; i < launchOwners.Count; i++)
            {
                int planned = (int)LanceSplit.Planned(i);
                launchOwners[i] = planned >= 2 && planned < bySeat.Length && bySeat[planned] != null ? bySeat[planned] : hostId;
            }
            return true;
        }

        /// <summary>Two players: the host and one guest.</summary>
        public static List<string> ApplySplit(List<string> slotOwners, int setupSlotCount, string guestId) =>
            string.IsNullOrEmpty(guestId) ? new List<string>() : ApplySplit(slotOwners, setupSlotCount, new[] { "", guestId });

        /// <summary>
        /// Sets UCU's slot-owner list from the lance plan, for at least four slots: each slot goes to the player in its
        /// planned seat, or the host ("") when that seat is empty. seats: SplitSeats (index 0 = the host).
        /// Returns the player ids whose "ready" must be cleared (old and new owner of each changed slot, as UCU's
        /// SetSlotOwner does); empty when nothing changed.
        /// </summary>
        public static List<string> ApplySplit(List<string> slotOwners, int setupSlotCount, string[] seats)
        {
            if (slotOwners == null) throw new ArgumentNullException(nameof(slotOwners));
            var unready = new List<string>();
            if (seats == null || seats.Skip(1).All(string.IsNullOrEmpty)) return unready;
            int slotCount = Math.Max(MinLanceSlots, setupSlotCount);
            Func<SlotOwner, bool> present = s => (int)s >= 1 && (int)s <= seats.Length && !string.IsNullOrEmpty(seats[(int)s - 1]);
            for (int slot = 0; slot < slotCount; slot++)
            {
                SlotOwner owner = LanceSplit.OwnerOf(slot, slotHasMech: true, seatPresent: present);
                string wanted = owner == SlotOwner.Host ? "" : seats[(int)owner - 1];
                while (slotOwners.Count <= slot) slotOwners.Add("");
                if (slotOwners[slot] == wanted) continue;
                unready.Add(slotOwners[slot]);
                unready.Add(wanted);
                slotOwners[slot] = wanted;
            }
            return unready;
        }

        /// <summary>
        /// Guest: whether the host's campaign snapshot is for another campaign than the one this game has loaded (the
        /// host loaded a different save, or went from Campaign to Career): then it must be loaded fresh, not applied
        /// on top. Unknown ids (empty) are never "other".
        /// </summary>
        public static bool IsOtherCampaign(string loadedInstance, bool loadedCareer, string snapshotInstance, bool snapshotCareer)
        {
            if (string.IsNullOrEmpty(loadedInstance) || string.IsNullOrEmpty(snapshotInstance)) return false;
            return !string.Equals(loadedInstance, snapshotInstance, StringComparison.Ordinal) || loadedCareer != snapshotCareer;
        }

        /// <summary>
        /// Loading a battle save: UCU reopens co-op only if the campaign's co-op record is for this contract and this
        /// host. Otherwise (a single-player battle save, a different battle, or a save the guest made) the mod writes
        /// one, so any battle save opens a co-op session.
        /// </summary>
        public static bool NeedsCoopRecord(string recordContract, string recordHost, string contract, string hostId) =>
            !string.Equals(recordContract, contract, StringComparison.Ordinal) || !string.Equals(recordHost, hostId, StringComparison.Ordinal);

        /// <summary>The launch owners written for a battle save that had no co-op record: the host has every Mech until Player 2 joins.</summary>
        public static List<string> HostOwnsAll(string hostId, int slotCount)
        {
            var owners = new List<string>();
            for (int i = 0; i < Math.Max(MinLanceSlots, slotCount); i++) owners.Add(hostId);
            return owners;
        }

        /// <summary>The lance slots (0-based) Player 2 takes when they join, under the plan (none: they spectate).</summary>
        public static List<int> GuestSlots(int slotCount) => SlotsOf(SlotOwner.Guest, slotCount);

        /// <summary>The lance slots (0-based) a seat takes under the plan (none: that player spectates).</summary>
        public static List<int> SlotsOf(SlotOwner seat, int slotCount)
        {
            var slots = new List<int>();
            for (int i = 0; i < Math.Max(MinLanceSlots, slotCount); i++) if (LanceSplit.Planned(i) == seat) slots.Add(i);
            return slots;
        }

        /// <summary>What a joining player gets: "Mechs 3-4", or that they spectate until the host gives them one.</summary>
        public static string GuestGetsText(bool inBattle)
        {
            var given = Enumerable.Range(2, LanceSplit.MaxPlayers - 1).Where(p => !LanceSplit.Spectates(LanceSplit.Seat(p), MinLanceSlots)).ToList();
            if (given.Count == 0) return "they spectate until you give them a Mech (COOP > MECHS)";
            return "they take the Mechs planned for them (" + string.Join(", ", given.Select(p => "Player " + p + ": " + SlotsText(LanceSplit.Seat(p))).ToArray()) + ")" +
                   (inBattle ? " between Mech turns" : "") + (given.Count < LanceSplit.MaxPlayers - 1 ? "; anyone with none spectates" : "");
        }

        /// <summary>Who has which Mechs under the plan, for the help: "Player 1 has Mechs 1-4; Players 2-4 spectate until given a Mech".</summary>
        public static string LanceText(int players)
        {
            players = Math.Max(1, Math.Min(LanceSplit.MaxPlayers, players));
            var parts = new List<string>();
            var watching = new List<int>();
            for (int p = 1; p <= players; p++)
            {
                if (p > 1 && LanceSplit.Spectates(LanceSplit.Seat(p), MinLanceSlots)) { watching.Add(p); continue; }
                parts.Add("Player " + p + " has Mechs " + SlotsText(LanceSplit.Seat(p)));
            }
            if (watching.Count == 1) parts.Add("Player " + watching[0] + " spectates until given a Mech (COOP > MECHS)");
            else if (watching.Count > 1) parts.Add("Players " + (watching.Count == players - 1 && watching[0] == 2 ? "2-" + players : string.Join(", ", watching.Select(w => w.ToString()).ToArray())) + " spectate until given a Mech (COOP > MECHS)");
            return string.Join("; ", parts.ToArray());
        }

        /// <summary>
        /// Whether a player connecting during a hosted or loaded co-op battle may join it: never the host or a banned player;
        /// someone already in the battle always may (a rejoin); anyone else while there are fewer than three others.
        /// </summary>
        public static bool CanJoinBattle(string playerId, string hostId, bool banned, bool alreadyInBattle, int connectedGuests)
        {
            if (string.IsNullOrEmpty(playerId) || banned || string.Equals(playerId, hostId, StringComparison.Ordinal)) return false;
            return alreadyInBattle || connectedGuests < LanceSplit.MaxPlayers - 1;
        }

        /// <summary>Solo test: which pretend player (1 or 2) a Mech at this position in your team belongs to; 0 = not yours.</summary>
        public static int PretendPlayerOf(int teamIndex) =>
            teamIndex < 0 ? 0 : (int)LanceSplit.OwnerOf(teamIndex, slotHasMech: true, guestConnected: true);

        /// <summary>Solo test: whether a Mech is shown as the other pretend player's (dimmed, not selectable).</summary>
        public static bool IsOtherPretendPlayers(int teamIndex, int actingPlayer)
        {
            int owner = PretendPlayerOf(teamIndex);
            return owner != 0 && owner != actingPlayer;
        }

        /// <summary>The next of `players` pretend players (1, 2, ... players, then 1 again).</summary>
        public static int NextPlayer(int actingPlayer, int players) =>
            players < 2 ? 1 : actingPlayer < 1 || actingPlayer >= players ? 1 : actingPlayer + 1;

        /// <summary>Solo test: the pretend player (1 or 2) of a Mech, after any hand-overs; 0 = not yours.</summary>
        public static int PretendPlayerOf(int teamIndex, IDictionary<int, int> handedOver)
        {
            if (teamIndex < 0) return 0;
            return handedOver != null && handedOver.TryGetValue(teamIndex, out int p) ? p : PretendPlayerOf(teamIndex);
        }


        /// <summary>
        /// The co-op help shown once at the start of a battle. role: 1 = host, 2 = guest, 0 = solo test (ImpersonatePlayer).
        /// waitingForPlayer2: the host loaded a battle save and nobody has joined yet. Everything is done with the mouse.
        /// </summary>
        public static string HelpText(int role, bool waitingForPlayer2)
        {
            var lines = new List<string>();
            return HelpText(role, waitingForPlayer2, 2);
        }

        /// <summary>As above, for a session of `players` players (2-4; the solo test's pretend players count).</summary>
        public static string HelpText(int role, bool waitingForPlayer2, int players)
        {
            var lines = new List<string>();
            if (role == 0)
                lines.Add("Solo test: you play every player. " + LanceText(players) + ". Click PLAY AS under the players list to switch which player you are.");
            else
                lines.Add("Co-op: " + LanceText(players) + ". You are Player " + role + (role == 1 ? " (the host)." : "."));
            lines.Add("Portrait borders show who controls each Mech in their seat's colour: by default blue = P1, orange = P2, red = P3, green = P4 (each seat can pick another in COOP > PLAYERS). Other players' Mechs are dimmed and can't be selected.");
            lines.Add("The chat panel in the corner reports what each player's Mechs do: moves, attacks and targets.");
            if (waitingForPlayer2)
                lines.Add("Your friend can join this battle now: in Steam, right-click them > Invite to Game (they accept from their main menu). Until then you control every Mech; once they're in, " + GuestGetsText(true) + ".");
            lines.Add("Esc > COOP (or click the players list): who's here, colours, " + (role == 2 ? "who has which Mech" : "give Mechs to a player") + ", win the mission" + (role == 2 ? " (host)." : "."));
            lines.Add("Save as usual. Saves are the game's own; the mod writes nothing into them. Any save, even one made mid-battle, can be loaded in co-op.");
            return string.Join("\n\n", lines.ToArray());
        }

        /// <summary>
        /// HOW TO PLAY: the COOP introduction (main menu > CAMPAIGN or CAREER > COOP, and the first tab of the COOP window).
        /// Steps in play order; each is (title, text). Mouse only: no keys are named.
        /// </summary>
        /// <summary>An "off" value of a launch option such as skip-intro=0 (UCU's own words: 0, false, off).</summary>
        public static bool IsOffWord(string v) => v == "0" || string.Equals(v, "false", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "off", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// The one message COOP shows (owner, 2026-12-10: the step-by-step guide is off for now; HowToPlay and NextStep
        /// stay for when it comes back).
        /// </summary>
        public static string IntroText(string name, string version) =>
            name + " v" + version + " uses Steam Invite to gather a group of players into a party. Once you have a party, select COOP from the main menu to configure which player controls which seat in the Campaign or Career screens.";

        /// <summary>
        /// The rules popup for one co-op mod (owner, 2026-12-10: no tutorial text on the COOP pages; each loaded mod
        /// explains its rules in its own section of the startup NEWS popup (ModNews), shown again from OPTIONS > ABOUT > NEWS.
        /// Short lines, no keys: every control is a click.
        /// </summary>
        public static (string title, string text) ModRules(bool career, string version)
        {
            string mode = career ? "Career" : "Campaign";
            return (mode.ToUpperInvariant() + " COOP v" + version,
                "Up to four players share one " + mode + ".\n\n"
                + "\u2022 The host loads or starts a " + mode + " save. Friends join with Steam's Invite to Game, on the ship or mid-battle.\n"
                + "\u2022 Players take seats 1-4 in the order they join; the host can move them. Each seat commands the Mechs it is given in COOP > MECHS; a seat with none watches.\n"
                + "\u2022 A seat owns Mechs from the bay and MechWarriors (COOP > MECHS, WHO PILOTS WHAT: the host gives them, a player can TAKE free ones). They stay with the seat until the game closes, so whoever sits there next carries on; nothing is put in the save.\n"
                + "\u2022 Everyone has every ship screen. A seat's Mechs and MechWarriors are changed only by that seat's player. Whoever is working on a Mech or training a MechWarrior has it CHECKED OUT (shown in the PARTY panel), and parts a build in progress uses stay reserved for it.\n"
                + "\u2022 Everyone sees the conversations and events; only the host answers them.\n"
                + "\u2022 Saves are the game's own, written exactly as always; nothing co-op is kept in them. Anyone may save. After loading, the host assigns the seats again.\n"
                + "\u2022 Load a mode whose co-op mod isn't installed and co-op pauses and hides; the party stays together.");
        }

        public static IList<(string title, string text)> HowToPlay(bool career)
        {
            string mode = career ? "Career" : "Campaign";
            return new List<(string, string)>
            {
                ("1  START YOUR PARTY (HOST)", "Choose NEW " + mode.ToUpperInvariant() + " or LOAD " + mode.ToUpperInvariant() + " below. Whoever starts the game is the host, Player 1: the host's game is the one that counts, and everyone else plays in it. The party opens by itself as soon as the save is on screen."),
                ("2  GATHER YOUR TEAM", "Up to four players: you and three friends. Invite them through Steam (right-click a friend > Invite to Game) or with COOP > PLAYERS > INVITE FRIEND. They're let in automatically, on the ship or in the middle of a battle. Everyone needs UCU and this mod. The team stays together: when the host loads another save (Campaign or Career, on the ship or mid-battle), finishes a mission or goes back to the main menu and starts again, everyone follows."),
                ("3  JOINING A FRIEND", "Accept the host's invite in Steam. Your game joins by itself (from the main menu too: it waits until the host has a save loaded). There is nothing to set up, and you can't break the host's game: you play in theirs."),
                ("4  SEATS", "The party has four seats, Players 1-4, each with its own colour: blue, orange, red and green to start; each seat can pick another in COOP > PLAYERS, never one another seat has. The host is Player 1; friends take the next free seat when they join and keep it when they drop out and come back. The host can move a friend to another seat in COOP > PLAYERS; they swap if it's taken."),
                ("5  ASSIGN MECHS", "Seats own Mechs, not people. In COOP > MECHS the host picks a seat for each lance Mech: a seat can have any number of Mechs, or none. Whoever sits in a seat commands its Mechs; an empty seat's Mechs are the host's until someone sits there. The plan lasts until the game closes (through loads and missions); it is never put in the save, so after starting the game again the host assigns the seats again."),
                ("6  SPECTATORS", "A seat with no Mechs is a spectator: they see the battle, the ship, the conversations and the videos, and command nothing until their seat gets a Mech. New players start as spectators."),
                ("7  CHANGE IT ANY TIME", "Seats and Mechs can be changed whenever you like: COOP is under Esc on the ship and in battle, on the players list at the left edge, and on the main menu under CAMPAIGN or CAREER. On the ship the lance screen follows at once; in battle a Mech changes hands between Mech turns."),
                ("8  ON THE SHIP", "Everyone has every screen: Mech Bay, Store, Barracks, Engineering, Star Map, contracts. A seat's Mechs and MechWarriors are changed only by that seat's player. Whoever is working on a Mech or a MechWarrior has it CHECKED OUT until they finish (the PARTY panel shows it); the others wait, so nobody overwrites anyone. Only the host picks answers in conversations; everyone watches."),
                ("9  SAVING", "Use the game's own saves, in any mode: the mod writes nothing into them. Any save, even one made mid-battle, can be loaded and played together again; the host then assigns the seats and their Mechs (they last until the game closes)."),
                ("10  IF SOMETHING IS STUCK", "COOP > CHEATS: REPAIR ALL on the ship; WIN MISSION in battle (every objective done, the most the contract pays)."),
            };
        }

        /// <summary>
        /// The player colours (owner, 2026-12-11): one palette in the style of the first two, bright and the same strength
        /// (each channel 40, 9F or FF). P1 starts blue, P2 orange, P3 red, P4 green (the first four); each seat may pick
        /// another from the palette in COOP > PLAYERS, never one another seat has (SeatColour, NextColour).
        /// </summary>
        public static readonly string[] ColourNames = { "Blue", "Orange", "Red", "Green", "Yellow", "Cyan", "Purple", "Magenta", "Lime", "Pink" };
        public static readonly string[] ColourHex = { "409FFF", "FF9F40", "FF4040", "40FF40", "FFFF40", "40FFFF", "9F40FF", "FF40FF", "9FFF40", "FF409F" };

        /// <summary>The key a seat's picked colour is kept under (and sent to the guests by): "P1".."P4".</summary>
        public static string SeatColourKey(int seat) => "P" + seat;

        /// <summary>A seat's colour: the one picked for it, else its default (P1 blue, P2 orange, P3 red, P4 green).</summary>
        public static int SeatColour(IDictionary<string, int> picked, int seat) =>
            picked != null && picked.TryGetValue(SeatColourKey(seat), out int c) && c >= 0 && c < ColourHex.Length ? c : DefaultColour(seat - 1);

        /// <summary>The colours the other seats (1-4, not `seat`) have now.</summary>
        public static HashSet<int> OtherSeatColours(IDictionary<string, int> picked, int seat) =>
            new HashSet<int>(Enumerable.Range(1, LanceSplit.MaxPlayers).Where(s => s != seat).Select(s => SeatColour(picked, s)));

        /// <summary>The colour a player starts with: their place in the player list (host first).</summary>
        public static int DefaultColour(int playerIndex) => ((playerIndex % ColourHex.Length) + ColourHex.Length) % ColourHex.Length;

        /// <summary>Clicking a player's colour box: the next colour, skipping colours other players have, if any is free.</summary>
        public static int NextColour(int current, ICollection<int> takenByOthers)
        {
            for (int step = 1; step <= ColourHex.Length; step++)
            {
                int c = (current + step) % ColourHex.Length;
                if (takenByOthers == null || !takenByOthers.Contains(c)) return c;
            }
            return (current + 1) % ColourHex.Length;
        }

        /// <summary>A colour as red, green, blue (0-1) for the portrait border.</summary>
        public static float[] Rgb(int colour)
        {
            string h = ColourHex[DefaultColour(colour)];
            return new[] { 0, 2, 4 }.Select(i => Convert.ToInt32(h.Substring(i, 2), 16) / 255f).ToArray();
        }

        /// <summary>
        /// A small solid square of the colour in the game's popup text: a highlighted word in its own colour (no special
        /// glyph needed), shrunk so the highlight is about the height of a capital letter instead of a whole line.
        /// </summary>
        public static string ColourBox(int colour)
        {
            string h = ColourHex[DefaultColour(colour)];
            return "<size=55%><mark=#" + h + "FF><color=#" + h + ">MM</color></mark></size>";
        }

        /// <summary>Popup text reads left-aligned (the game's popups centre everything).</summary>
        public static string LeftAligned(string body) => "<align=left>" + (body ?? "") + "</align>";

        // ---- The COOP menu's look: one heading colour, grey help text, rows laid out in columns (TextMeshPro tags). ----

        public const string HeadingColour = "F5B942"; // BattleTech's amber
        public const string MutedColour = "9AA4AD";

        /// <summary>A section heading, with an optional grey note after it: "PLAYERS   next contract".</summary>
        public static string Heading(string title, string note = null) =>
            "<b><color=#" + HeadingColour + ">" + title + "</color></b>" + (string.IsNullOrEmpty(note) ? "" : "   " + Muted(note));

        /// <summary>Secondary text (help lines, notes): grey.</summary>
        public static string Muted(string text) => "<color=#" + MutedColour + ">" + text + "</color>";

        /// <summary>Text from the given column on (percent of the popup's width), so rows line up as a table.</summary>
        public static string Column(int percent) => "<pos=" + percent + "%>";

        /// <summary>"Mechs 1, 2", "Mech 3" or "spectating" (a player with no Mechs watches).</summary>
        public static string MechsText(IList<int> mechSlots) =>
            mechSlots == null || mechSlots.Count == 0 ? Spectating
                : (mechSlots.Count == 1 ? "Mech " : "Mechs ") + string.Join(", ", mechSlots.Select(m => (m + 1).ToString()).ToArray());

        /// <summary>One player row: [square] name (host, grey) | their Mechs.</summary>
        public static string PlayerRow(string name, int colour, bool host, IList<int> mechSlots) =>
            ColourBox(colour) + "  " + (string.IsNullOrEmpty(name) ? "Player" : name) + (host ? "  " + Muted("host") : "") +
            Column(55) + MechsText(mechSlots);

        /// <summary>The corner player list: only in a co-op session with someone else there (or the impersonated Player 2),
        /// on the ship or in battle (not at the main menu or while loading).</summary>
        /// <remarks>Owner, 2026-12-11: the PARTY panel is always there, like the battle log: alone, at the main menu and in
        /// every session, so the seats, Steam ids and Mechs can always be seen. Only a loading screen hides it.
        /// inSession, inGame and players are kept for callers.</remarks>
        public static bool ShowPlayersOverlay(bool enabled, bool inSession, bool inGame, bool loading, int players) =>
            enabled && !loading;

        /// <summary>The corner player list's text (IMGUI rich text): a coloured square, the name, host/you, their Mechs.</summary>
        public static string PlayersOverlayText(IList<(string name, int colour, bool host, bool you, IList<int> mechs)> players) =>
            string.Join("\n", PlayersOverlayRows(players).Select(r => r.colour < 0 ? r.text : "<color=#" + ColourHex[DefaultColour(r.colour)] + ">\u25A0</color> " + r.text).ToArray());

        /// <summary>The corner player list as rows: the "COOP" heading (colour -1), then per player its colour and its text
        /// (name, host/you, Mechs). The list draws each player's colour as a badge (BadgeSide) in front of the text.</summary>
        public static List<(int colour, string text)> PlayersOverlayRows(IList<(string name, int colour, bool host, bool you, IList<int> mechs)> players,
            IList<string> checkedOut = null)
        {
            var rows = new List<(int colour, string text)> { (-1, "<b>COOP</b>") };
            for (int i = 0; i < players.Count; i++)
            {
                var p = players[i];
                string tags = p.host && p.you ? " (host, you)" : p.host ? " (host)" : p.you ? " (you)" : "";
                string mechs = p.mechs == null || p.mechs.Count == 0 ? Spectating
                    : (p.mechs.Count == 1 ? "Mech " : "Mechs ") + string.Join(", ", p.mechs.Select(m => (m + 1).ToString()).ToArray());
                rows.Add((DefaultColour(p.colour), (string.IsNullOrEmpty(p.name) ? "Player" : p.name) + tags + "   " + mechs));
                // What they are working on right now (CheckOuts), on its own line under them.
                string busy = checkedOut != null && i < checkedOut.Count ? checkedOut[i] : null;
                if (!string.IsNullOrEmpty(busy)) rows.Add((-1, "      " + busy));
            }
            return rows;
        }

        /// <summary>One seat of the PARTY panel: who sits there, their Steam id, and the Mechs they pilot.</summary>
        public sealed class PartySeat
        {
            /// <summary>1-4: P1 is the host.</summary>
            public int Seat;
            /// <summary>The seat's colour, an index into ColourHex.</summary>
            public int Colour;
            /// <summary>Null: an open seat.</summary>
            public string Name, SteamId;
            public bool Host, You, Away, Pretend;
            /// <summary>The Mechs they pilot, each "Mech" or "Mech (MechWarrior)".</summary>
            public IList<string> Mechs;
            /// <summary>What they have checked out now (CheckOuts), or null.</summary>
            public string Busy;
        }

        /// <summary>
        /// The PARTY panel (owner, 2026-12-11): always P1-P4 in order, each in its seat's colour (the badge and the "P1"),
        /// then the player's name, host/you/away, and their Steam id; under them one line per Mech they pilot, or
        /// "spectating"; an open seat says so. Rows are (colour, text): colour -1 is a line with no badge.
        /// </summary>
        public static List<(int colour, string text)> PartyRows(IList<PartySeat> seats)
        {
            var rows = new List<(int colour, string text)>();
            foreach (PartySeat s in (seats ?? new List<PartySeat>()).OrderBy(x => x.Seat))
            {
                int colour = DefaultColour(s.Colour);
                string label = "<color=#" + ColourHex[colour] + "><b>P" + s.Seat + "</b></color>";
                if (s.Name == null) { rows.Add((colour, label + "   open seat")); continue; }
                var tags = new List<string>();
                if (s.Host) tags.Add("host");
                if (s.You) tags.Add("you");
                if (s.Pretend) tags.Add("pretend");
                if (s.Away) tags.Add("away");
                string steam = s.Pretend ? "" : "   Steam " + (string.IsNullOrEmpty(s.SteamId) ? "unknown" : s.SteamId);
                rows.Add((colour, label + "   " + s.Name + (tags.Count > 0 ? " (" + string.Join(", ", tags.ToArray()) + ")" : "") + steam));
                if (s.Mechs == null || s.Mechs.Count == 0) rows.Add((-1, "      " + Spectating));
                else foreach (string m in s.Mechs) rows.Add((-1, "      <color=#" + ColourHex[colour] + ">\u25B8</color> " + m));
                if (!string.IsNullOrEmpty(s.Busy)) rows.Add((-1, "      " + s.Busy));
            }
            return rows;
        }

        /// <summary>
        /// A player's colour badge (owner, 2026-12-10): a perfect square as wide as the letter M in the text beside it, in
        /// whole pixels, with a 1 px white border, then a gap of half an M before the text. It takes its own space, so it
        /// never overlaps the text or anything else. <paramref name="mWidth"/> is the M's width in pixels.
        /// </summary>
        public static int BadgeSide(float mWidth) => Math.Max(6, (int)Math.Round(mWidth));

        /// <summary>The space after a badge, before its text: half an M, at least 3 px.</summary>
        public static int BadgeGap(float mWidth) => Math.Max(3, (int)Math.Round(mWidth * 0.5f));

        /// <summary>A player in the session, as the Cooperative menu lists them.</summary>
        public sealed class SessionPlayer
        {
            public string Id, Name;
            public bool Host;
            /// <summary>Player number 1-4 (1 = host), 0 = no seat (spectates).</summary>
            public int Seat;
            public override string ToString() => Name + (Host ? " (host)" : "") + " [" + Id + "]";
        }

        /// <summary>A row of UCU's roster (CampaignRosterEntry): who has been in the session, and whether they're connected now.</summary>
        public sealed class RosterRow
        {
            public string Id, Handle;
            public bool Connected;
            public RosterRow(string id, string handle, bool connected) { Id = id; Handle = handle; Connected = connected; }
        }

        /// <summary>
        /// The players to list: the host first, then everyone connected now, in roster order, each once.
        /// UCU's roster never includes the host (CampaignSessionHost.GetRoster skips them), and also keeps players who
        /// were here before and left (not connected): those aren't listed.
        /// Host side: hostId/hostName are you. Guest side: you're in the roster; hostId may be unknown (null), then
        /// "HOST" stands in. Solo test (simulatedId set) with nobody connected: the simulated Player 2 is listed.
        /// </summary>
        public static List<SessionPlayer> SessionPlayers(string hostId, string hostName, IEnumerable<RosterRow> roster,
            string simulatedId = null, string simulatedName = null) =>
            SessionPlayers(hostId, hostName, roster, string.IsNullOrEmpty(simulatedId) ? null : new[] { (simulatedId, simulatedName) });

        /// <summary>As above, with any number of pretend players (Impersonate Player: Players 2-4), listed only when nobody is connected.</summary>
        public static List<SessionPlayer> SessionPlayers(string hostId, string hostName, IEnumerable<RosterRow> roster, IList<(string id, string name)> simulated)
        {
            var list = new List<SessionPlayer> { new SessionPlayer { Id = string.IsNullOrEmpty(hostId) ? "HOST" : hostId, Name = string.IsNullOrEmpty(hostName) ? "Host" : hostName, Host = true } };
            if (roster != null)
                foreach (RosterRow r in roster)
                    if (r != null && r.Connected && !string.IsNullOrEmpty(r.Id) && list.All(p => p.Id != r.Id))
                        list.Add(new SessionPlayer { Id = r.Id, Name = string.IsNullOrEmpty(r.Handle) ? r.Id : r.Handle });
            if (list.Count == 1 && simulated != null)
                foreach (var (id, name) in simulated)
                    if (!string.IsNullOrEmpty(id)) list.Add(new SessionPlayer { Id = id, Name = string.IsNullOrEmpty(name) ? id : name });
            return list;
        }

        /// <summary>
        /// AutoHost: whether to open the co-op session now. Only on the ship with a loaded campaign, not as a guest,
        /// not if a session is already open, not while the ship is moving (UCU refuses then), and once per loaded campaign.
        /// </summary>
        public static bool ShouldAutoHost(bool enabled, bool alreadyTriedThisCampaign, bool uiReady, bool inBattle, bool isGuest, bool hosting, bool shipMoving) =>
            enabled && !alreadyTriedThisCampaign && uiReady && !inBattle && !isGuest && !hosting && !shipMoving;

        /// <summary>
        /// Drop in, drop out at any time (owner, 2026-12-11): a contract about to start while nobody hosts (CONTINUE on the
        /// game's pre-mission save relaunches the mission without ever showing the ship, so the ship's auto-host never ran)
        /// is hosted first, without asking or waiting, so UCU makes the battle co-op and a friend can join it mid-battle.
        /// </summary>
        /// <summary>The battle log line when Impersonate Player switches who you play (owner, 2026-12-11).</summary>
        public static string SwitchedPlayerLine(string player) => "Now playing as " + player + ".";

        public static bool ShouldHostBeforeContract(bool enabled, bool modeOn, bool isGuest, bool hosting) =>
            enabled && modeOn && !isGuest && !hosting;

        /// <summary>
        /// The host loaded another save with a friend connected (the session survives loads): send the friend the new
        /// campaign once it is up on the ship. Not for the first campaign the session saw, not while loading or moving.
        /// </summary>
        public static bool ShouldResendCampaign(bool hosting, bool friendConnected, bool hadCampaign, bool sameCampaign, bool uiReady, bool shipMoving) =>
            hosting && friendConnected && hadCampaign && !sameCampaign && uiReady && !shipMoving;

        /// <summary>
        /// The host presses LOAD in the Esc menu (ship or battle). UCU asks "END THE SESSION?" and closes it before the load
        /// screen opens, which drops the whole party. The party follows the host through loads instead: open the load
        /// screen and keep the session (the friends load the host's save with them). Only for the host, with co-op on for
        /// this game and FollowHostAcrossSaves.
        /// </summary>
        public static bool HostLoadKeepsParty(string button, bool hosting, bool isGuest, bool coopOn, bool followHost) =>
            button == "Load_Campaign" && hosting && !isGuest && coopOn && followHost;

        /// <summary>
        /// Guest: UCU sent this game to the main menu with a popup (CampaignSessionClient.GoToMainMenu). Rejoin the same
        /// Steam host by itself when the connection dropped ("CONNECTION LOST": the link failed, or the host's game closed
        /// or restarted) or a mid-battle rejoin failed; never after being removed, after the host closed the campaign on
        /// purpose, or when this game couldn't load the campaign (rejoining would fail the same way).
        /// </summary>
        public static bool ShouldAutoRejoin(string title, ulong knownSteamHost, bool enabled, bool leaving) =>
            enabled && !leaving && knownSteamHost != 0 && (title == "CONNECTION LOST" || title == "REJOIN FAILED");

        /// <summary>
        /// GuestCanSave: UCU refused a save only because the game is networked (GameInstance.CanSave: IsMultiplayer and not
        /// the campaign host). A Campaign or Career game loaded on this PC may always be saved into this PC's own save folder,
        /// with the game's own rules for when (start of a Mech's turn, no events): as the guest, while joining, after the
        /// connection dropped, or while hosting in a state UCU doesn't count as "campaign host". Multiplayer skirmish (no
        /// campaign loaded) stays unsaveable, as in UCU.
        /// </summary>
        public static bool MaySaveLocally(bool enabled, bool isMultiplayer, bool campaignLoaded, bool alreadySaving) =>
            enabled && isMultiplayer && campaignLoaded && !alreadySaving;

        /// <summary>
        /// COOP > PLAYERS > INVITE, CONNECTION: how friends reach this game. With Steam on, Invite to Game connects through
        /// Steam's relay (the host also listens on Steam P2P), so no port forwarding or VPN is needed; joining by IP address
        /// is the only way that needs them. Without Steam, Invite to Game can't work.
        /// </summary>
        public static string ConnectionText(bool steamRelay) =>
            steamRelay
                ? "Steam relay: friends who accept your invite connect through Steam. No port forwarding or VPN needed"
                : "Steam is off: start the game from Steam (without -netTransport lidgren) so invites work";

        /// <summary>The players list keeps a place of its own on each kind of screen (their layouts differ).</summary>
        public static string OverlayScreenKey(bool inBattle, bool onShip) => inBattle ? "Battle" : onShip ? "Ship" : "Menu";

        /// <summary>The note shown while the guest rejoins by itself.</summary>
        public static string RejoiningText(int waitSeconds) =>
            "Your game rejoins the host by itself" +
            (waitSeconds > 0 ? ", trying for up to " + (waitSeconds >= 120 ? waitSeconds / 60 + " minutes" : waitSeconds + " seconds") : "") +
            ". Press Continue and stay on Join Campaign; leave it to stop.";

        /// <summary>The COOP menu's tab line under its summary.</summary>
        public static string MenuTabsText(bool host) =>
            host ? "PLAYERS: invite, colours.  MECHS: who has which Mech.  CHEATS: repair all, win the mission.  OPTIONS: try co-op alone."
                 : "PLAYERS: who is here.  MECHS: who has which Mech.  CHEATS: repair all, win the mission (host).";

        /// <summary>The CHEATS tab's text: what WIN MISSION does, or why they aren't offered.</summary>
        public static string CheatsText(bool inBattle, bool allowed)
        {
            if (!inBattle) return ShipCheatsText(true, false);
            if (!allowed) return "In co-op only the host can end the mission: ask them (COOP > CHEATS).";
            return "WIN MISSION: every objective completes and the mission ends as a victory paying the most the contract can (full C-Bills, salvage share and reputation), then the usual results and salvage.\n\n" +
                   "It asks first. In co-op your friend's game follows yours.";
        }

        /// <summary>OPTIONS on the ship while impersonating: who your Mech Bay clicks count as.</summary>
        public static string ActingAsText(int actingPlayer) =>
            "ACTING AS: " + (actingPlayer >= 2 ? "P" + actingPlayer : "P1 (you, the host)") +
            ". Your refits, repairs and training count as this player's, so you can try one player per Mech alone: work on a Mech, switch, and try to change it.";

        /// <summary>The CHEATS tab on the ship.</summary>
        public static string ShipCheatsText(bool mayRepair, bool guest) =>
            "Shortcuts for testing, or when something is stuck. Each asks first.\n\n" +
            (mayRepair
                ? "REPAIR ALL: every Mech in the Mech Bay is fully repaired (structure, armour, components) right now, free and with no repair time." +
                  (guest ? " Your click goes to the host's game, which repairs them." : "")
                : "REPAIR ALL needs full control of the ship: the host gives it in UCU's MULTIPLAYER panel.") +
            "\n\nIn battle this tab has WIN MISSION (win with every objective done, at the maximum pay).";

        public const string RepairAllConfirmText =
            "Every Mech in the Mech Bay is repaired at once and for free: structure, armour and damaged components. " +
            "Repairs already queued in the Mech Bay stay queued (cancel them there for a refund). In co-op it repairs both players' Mechs.";

        /// <summary>After REPAIR ALL.</summary>
        public static string RepairedText(int mechs) =>
            mechs == 1 ? "1 Mech repaired." : mechs + " Mechs repaired.";

        /// <summary>AutoAcceptJoins: a join request from a friend is let in unless that player is banned.</summary>
        public static bool ShouldAutoAccept(bool enabled, string playerId, bool banned) =>
            enabled && !string.IsNullOrEmpty(playerId) && !banned;

        /// <summary>The words "COOP:" goes on a save name with: only once somebody has actually joined (hosting alone isn't co-op).</summary>
        public static bool IsCoopSession(bool isGuest, int connectedGuests, bool player2SeatTaken) =>
            isGuest || connectedGuests > 0 || player2SeatTaken;

        /// <summary>
        /// One lance row of the Cooperative menu: "[box] 1. Behemoth - Atlas AS7-D: Gideonkain". The box is the colour
        /// of the player who controls it, the same colour as that Mech's portrait border in battle.
        /// </summary>
        public static string LanceRow(int slot, string pilot, string mech, string ownerName, int ownerColour)
        {
            // Slot | [square] player | pilot - Mech (known only on the lance screen or in battle).
            string who = string.IsNullOrEmpty(pilot) ? "" : pilot;
            string what = string.IsNullOrEmpty(mech) ? "" : (who.Length > 0 ? " - " : "") + mech;
            string owner = string.IsNullOrEmpty(ownerName) ? "nobody" : ownerName;
            return "<b>" + (slot + 1) + "</b>" + Column(5) + ColourBox(ownerColour) + "  " + owner +
                   (who.Length + what.Length > 0 ? Column(55) + Muted(who + what) : "");
        }

        /// <summary>
        /// The label of a lance slot's button: its number and the whole pilot name, upper case, and unique (the popup
        /// refuses duplicates). Never cut: text that doesn't fit scrolls (Marquee), owner's rule 2026-12-10.
        /// </summary>
        public static string LanceButton(int slot, string pilot) =>
            string.IsNullOrEmpty(pilot) ? (slot + 1).ToString() : (slot + 1) + " " + pilot.ToUpperInvariant();

        /// <summary>The marquee (TextScroll, in Common so every mod's screens share it): speed in pixels a second at 1080p.</summary>
        public const float MarqueeSpeed = TextScroll.Speed;
        public const float MarqueeRest = TextScroll.Rest, MarqueeHold = TextScroll.Hold;
        public const int MarqueeBlinks = TextScroll.Blinks;
        public const float MarqueeBlink = TextScroll.Blink;

        /// <summary>Text that doesn't fit scrolls, never wraps or is cut (owner's rule, 2026-12-10): see <see cref="TextScroll.At"/>.</summary>
        public static (float Offset, bool Visible) Marquee(float overflow, float speed, double time) => TextScroll.At(overflow, speed, time);

        /// <summary>
        /// Clicking a Mech in battle (the popup menu's ASSIGN MECHS): the next seated player's seat (1-4) after the Mech's
        /// planned seat, so the plan changes and BattleSeats hands the Mech over. Players with no seat (0) are spectators
        /// and are never chosen. 0 if no other seat is filled.
        /// </summary>
        public static int NextSeat(int plannedSeat, IEnumerable<int> filledSeats)
        {
            List<int> seats = (filledSeats ?? Enumerable.Empty<int>()).Where(s => s >= 1 && s <= LanceSplit.MaxPlayers).Distinct().OrderBy(s => s).ToList();
            if (!seats.Contains(1)) seats.Insert(0, 1); // the host always has seat 1
            int i = seats.IndexOf(plannedSeat);
            int next = seats[(i + 1) % seats.Count];
            return next == plannedSeat ? 0 : next;
        }

        /// <summary>
        /// HostedBattlesAreCoop: a contract launched while hosting with nobody connected starts as a co-op battle (so a
        /// friend can join mid-battle). UCU already does this when a guest is connected. Not while Impersonate Player is on.
        /// </summary>
        public static bool HostedBattleIsCoop(bool enabled, bool hosting, int connectedGuests, bool impersonating) =>
            enabled && hosting && connectedGuests == 0 && !impersonating;

        /// <summary>
        /// Who may win the mission (escape hatch). In a real co-op battle only the host: the host's game decides the
        /// campaign and brings the guest back with the results; a guest ending only their own game would break lockstep.
        /// Single player and the solo test: you.
        /// </summary>
        public static bool CanWinMission(bool coopBattle, bool isHost) => !coopBattle || isHost;

        /// <summary>Players in the earlier list who aren't in the new one.</summary>
        public static List<string> Left(ICollection<string> before, ICollection<string> now) =>
            (before ?? new string[0]).Where(id => !string.IsNullOrEmpty(id) && (now == null || !now.Contains(id))).Distinct().ToList();

        /// <summary>What the host is told when a friend leaves (UCU gives their Mechs to the host in battle).</summary>
        public static string LeftText(string name, bool inBattle) =>
            (string.IsNullOrEmpty(name) ? "A player" : name) + " has left." +
            (inBattle ? " You control their Mechs; if they rejoin they get them back between Mech turns." : "");

        /// <summary>The friend's message while their game waits for a host who hasn't loaded a save yet.</summary>
        public static string WaitingText(int waitSeconds) =>
            "The host isn't hosting yet (still at their main menu?). Your game keeps trying for " +
            (waitSeconds >= 120 ? waitSeconds / 60 + " minutes" : waitSeconds + " seconds") +
            " and joins as soon as they load a save. Leave Join Campaign to stop.";

        /// <summary>Messages this mod sends the guest over UCU's campaign channel start with this (UCU ignores unknown ones).</summary>
        public const string SyncPrefix = "ccoop|";

        /// <summary>The host's colours for the guest: "ccoop|colours|v1|id:colour,id:colour" (ids with ':' or ',' are skipped).</summary>
        public static string EncodeColours(IDictionary<string, int> colours) =>
            SyncPrefix + "colours|v1|" + string.Join(",", (colours ?? new Dictionary<string, int>())
                .Where(c => !string.IsNullOrEmpty(c.Key) && c.Key.IndexOfAny(new[] { ':', ',', '|' }) < 0)
                .OrderBy(c => c.Key, StringComparer.Ordinal)
                .Select(c => c.Key + ":" + DefaultColour(c.Value)).ToArray());

        /// <summary>The colours in a colours message, or null if it isn't one. Bad entries are skipped.</summary>
        public static Dictionary<string, int> DecodeColours(string payload)
        {
            const string head = SyncPrefix + "colours|v1|";
            if (payload == null || !payload.StartsWith(head, StringComparison.Ordinal)) return null;
            var result = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string entry in payload.Substring(head.Length).Split(','))
            {
                int colon = entry.LastIndexOf(':');
                if (colon <= 0 || !int.TryParse(entry.Substring(colon + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int c)) continue;
                if (c < 0 || c >= ColourHex.Length) continue;
                result[entry.Substring(0, colon)] = c;
            }
            return result;
        }

        /// <summary>
        /// The lance slots (1-based, first four, or more if planned) a role gets under the current plan, for text:
        /// "1-2", "3-4", "1, 3", or "none".
        /// </summary>
        public static string SlotsText(SlotOwner who, int slots = MinLanceSlots)
        {
            var mine = new List<int>();
            for (int i = 0; i < slots; i++) if (LanceSplit.Planned(i) == who) mine.Add(i + 1);
            if (mine.Count == 0) return "none";
            bool run = mine.Count > 1 && mine[mine.Count - 1] - mine[0] == mine.Count - 1;
            return run ? mine[0] + "-" + mine[mine.Count - 1] : string.Join(", ", mine.Select(m => m.ToString()).ToArray());
        }

        /// <summary>
        /// The players in seat order (the host, then Players 2-4; anyone with no seat last), numbering them with seatOf.
        /// </summary>
        public static List<SessionPlayer> InSeatOrder(List<SessionPlayer> players, Func<string, int> seatOf)
        {
            if (players == null) return new List<SessionPlayer>();
            foreach (SessionPlayer p in players) p.Seat = p.Host ? 1 : seatOf == null ? 0 : seatOf(p.Id);
            return players.Select((p, i) => (p, i)).OrderBy(x => x.p.Seat == 0 ? int.MaxValue : x.p.Seat).ThenBy(x => x.i).Select(x => x.p).ToList();
        }

        /// <summary>
        /// The lance slots (0-based, first `slots`) a seat controls on the ship, given which seats are here: its planned
        /// slots, and for the host also those planned for a seat nobody is in.
        /// </summary>
        public static List<int> ShipSlotsOf(int seat, ICollection<int> seatsHere, int slots = MinLanceSlots)
        {
            var mine = new List<int>();
            for (int i = 0; i < slots; i++)
            {
                SlotOwner owner = LanceSplit.OwnerOf(i, slotHasMech: true, seatPresent: s => seatsHere != null && seatsHere.Contains((int)s));
                if ((int)owner == seat) mine.Add(i);
            }
            return mine;
        }

        /// <summary>
        /// In battle (host, once a second): who a lance Mech should belong to under the plan, or null to leave it.
        /// The planned seat's player if they're connected, else the host. A Mech whose owner has disconnected is left
        /// alone: UCU and its rejoin wait decide those, and give it back when they return.
        /// </summary>
        public static string BattleOwnerFor(string occupantOfPlannedSeat, bool occupantConnected, string hostId, string current, bool currentConnected)
        {
            if (string.IsNullOrEmpty(hostId)) return null;
            bool currentIsHost = string.Equals(current, hostId, StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(current) && !currentIsHost && !currentConnected) return null;
            string want = !string.IsNullOrEmpty(occupantOfPlannedSeat) && occupantConnected ? occupantOfPlannedSeat : hostId;
            return string.Equals(want, current, StringComparison.Ordinal) ? null : want;
        }

        /// <summary>
        /// SHARE EVENLY (COOP > MECHS): the first `slots` Mechs dealt in turn to the seats given (in order, the host
        /// first), so four Mechs and two players are 1, 3 / 2, 4. With no seats given, everything is the host's.
        /// </summary>
        public static SlotOwner[] SharedPlan(IList<int> seats, int slots = MinLanceSlots)
        {
            var order = (seats ?? new int[0]).Where(s => s >= 1 && s <= LanceSplit.MaxPlayers).Distinct().OrderBy(s => s).ToList();
            if (!order.Contains(1)) order.Insert(0, 1);
            var plan = LanceSplit.Plan;
            for (int i = 0; i < slots && i < plan.Length; i++) plan[i] = LanceSplit.Seat(order[i % order.Count]);
            return plan;
        }

        /// <summary>What a seat holds, for the COOP window: "Mechs 1, 3", or "Spectator" when it has none.</summary>
        /// <summary>What a seat holds from the ship (SeatGear), after SeatHoldsText: "; bay: 2 Mechs, 1 MechWarrior", or "".</summary>
        public static string SeatGearText(int mechs, int pilots)
        {
            if (mechs <= 0 && pilots <= 0) return "";
            var parts = new List<string>();
            if (mechs > 0) parts.Add(mechs + (mechs == 1 ? " Mech" : " Mechs"));
            if (pilots > 0) parts.Add(pilots + (pilots == 1 ? " MechWarrior" : " MechWarriors"));
            return "; owns " + string.Join(", ", parts.ToArray());
        }

        public static string SeatHoldsText(int seat, int slots = MinLanceSlots)
        {
            string s = SlotsText(LanceSplit.Seat(seat), slots);
            if (s == "none") return "Spectator";
            return (s.Length == 1 ? "Mech " : "Mechs ") + s;
        }

        /// <summary>
        /// The one next thing to do, for the banner on top of COOP > PLAYERS: forming the party, filling it, giving
        /// out Mechs, or (for a guest) which seat they're in and what they command.
        /// players: everyone connected, the host included. playersWithMechs: of the others, how many have a Mech.
        /// mySeat/myMechs: the guest's own seat (0 = none) and Mechs (1-based text, empty = spectating).
        /// </summary>
        public static (string title, string text) NextStep(bool guest, bool atMainMenu, bool inSession, int players, int playersWithMechs, int mySeat, string myMechs)
        {
            if (guest)
            {
                if (!inSession)
                    return ("JOIN A FRIEND'S PARTY", "Ask the host to invite you: in Steam they right-click you and choose Invite to Game. Accept it in Steam and your game joins by itself, at the main menu, on the ship or mid-battle. You need UCU and this mod; nothing else to set up.");
                if (atMainMenu)
                    return ("WAITING FOR THE HOST", "You're in the party. The host is choosing the next save; your game follows as soon as they load one.");
                if (mySeat == 0)
                    return ("YOU'RE WATCHING", "All four seats are taken, so you watch. If a seat frees up, the host can move you into it.");
                if (string.IsNullOrEmpty(myMechs))
                    return ("YOU ARE PLAYER " + mySeat, "You're spectating: you see everything and command nothing yet. The host gives your seat Mechs in COOP > MECHS, any time.");
                return ("YOU ARE PLAYER " + mySeat, "You command " + myMechs + ". The host can change seats and Mechs any time; on the ship it shows on the lance screen at once.");
            }
            if (!inSession)
                return atMainMenu
                    ? ("OPEN YOUR PARTY", "Choose NEW or LOAD under CAMPAIGN or CAREER. Your party opens by itself once the save is on screen, and you are Player 1, the host.")
                    : ("OPENING YOUR PARTY", "Your party opens by itself once the ship stops moving. INVITE FRIEND below opens it now.");
            if (atMainMenu)
                return players >= 2
                    ? ("YOUR PARTY IS WAITING", "Everyone is still connected. Load a save or start a new one and they follow you into it.")
                    : ("OPEN YOUR PARTY", "Choose NEW or LOAD under CAMPAIGN or CAREER. Your party opens by itself once the save is on screen.");
            if (players < 2)
                return ("INVITE YOUR FRIENDS", "Your party is open, with room for three more. INVITE FRIEND below, or in Steam right-click a friend and choose Invite to Game. They're let in by themselves and take the next free seat.");
            if (playersWithMechs == 0)
                return ("GIVE THEM MECHS", "Everyone who joined is spectating. Open MECHS and choose a seat for each Mech: a seat can have any number of Mechs, or none.");
            return ("PARTY READY", players + " players. Change seats here and Mechs under MECHS any time: on the ship for the next contract, in battle between Mech turns.");
        }

        /// <summary>The popup's click on a planned Mech: the next seat that's here (1, 2, ... then 1 again).</summary>
        public static SlotOwner NextSeat(SlotOwner current, ICollection<int> seatsHere)
        {
            var here = (seatsHere ?? new int[0]).Where(s => s >= 1 && s <= LanceSplit.MaxPlayers).Distinct().OrderBy(s => s).ToList();
            if (!here.Contains(1)) here.Insert(0, 1);
            int next = here.FirstOrDefault(s => s > (int)current);
            return LanceSplit.Seat(next == 0 ? here[0] : next);
        }

        /// <summary>The plan for the log: "Player 1 Mechs 1-2, Player 2 3-4, Player 3 none, Player 4 none".</summary>
        public static string PlanText() =>
            string.Join(", ", Enumerable.Range(1, LanceSplit.MaxPlayers).Select(p => "Player " + p + (p == 1 ? " Mechs " : " ") + SlotsText(LanceSplit.Seat(p))).ToArray());

        /// <summary>The host's lance plan for the guests: "ccoop|plan|v1|HHG34..." (H = Player 1, G = Player 2, 3, 4).</summary>
        public static string EncodePlan(SlotOwner[] plan) => SyncPrefix + "plan|v1|" + PlanLetters(plan);

        /// <summary>The plan as one letter per slot: H = Player 1 (host), G = Player 2, 3, 4.</summary>
        public static string PlanLetters(SlotOwner[] plan) =>
            new string((plan ?? LanceSplit.DefaultPlan()).Select(o => o == SlotOwner.Player3 ? '3' : o == SlotOwner.Player4 ? '4' : o == SlotOwner.Guest ? 'G' : 'H').ToArray());

        /// <summary>
        /// The seats' Mechs travel inside the game's own save as one company tag ("BattletechUCU_plan_HG34HHHH"; saves from SeamlessCoop carry "SeamlessCoop_plan_", still read): tags are
        /// plain text labels the save already holds, so solo and vanilla games load it as usual and ignore it. No new file.
        /// </summary>
        public const string PlanTagPrefix = "BattletechUCU_plan_", OldPlanTagPrefix = "SeamlessCoop_plan_";

        /// <summary>A plan tag, current or from a SeamlessCoop save.</summary>
        public static bool IsPlanTag(string t) => t != null && (t.StartsWith(PlanTagPrefix, StringComparison.Ordinal) || t.StartsWith(OldPlanTagPrefix, StringComparison.Ordinal));

        /// <summary>The company tag for a plan, or null for the default plan (no tag: a solo save stays as it was).</summary>
        public static string PlanTag(SlotOwner[] plan)
        {
            string letters = PlanLetters(plan);
            return letters == PlanLetters(LanceSplit.DefaultPlan()) ? null : PlanTagPrefix + letters;
        }

        /// <summary>The plan in a save's company tags, or null if it has none (then the default: every Mech the host's).</summary>
        public static SlotOwner[] ReadPlanTag(IEnumerable<string> tags)
        {
            string tag = tags?.FirstOrDefault(t => t != null && t.StartsWith(PlanTagPrefix, StringComparison.Ordinal))
                         ?? tags?.FirstOrDefault(t => t != null && t.StartsWith(OldPlanTagPrefix, StringComparison.Ordinal));
            if (tag == null) return null;
            string letters = tag.Substring(tag.StartsWith(PlanTagPrefix, StringComparison.Ordinal) ? PlanTagPrefix.Length : OldPlanTagPrefix.Length);
            return DecodePlan(SyncPrefix + "plan|v1|" + letters);
        }

        /// <summary>The plan in a plan message, or null if it isn't one.</summary>
        public static SlotOwner[] DecodePlan(string payload)
        {
            const string head = SyncPrefix + "plan|v1|";
            if (payload == null || !payload.StartsWith(head, StringComparison.Ordinal)) return null;
            var plan = LanceSplit.DefaultPlan();
            string rest = payload.Substring(head.Length);
            for (int i = 0; i < plan.Length && i < rest.Length; i++)
                if (rest[i] == 'H') plan[i] = SlotOwner.Host;
                else if (rest[i] == 'G') plan[i] = SlotOwner.Guest;
                else if (rest[i] == '3') plan[i] = SlotOwner.Player3;
                else if (rest[i] == '4') plan[i] = SlotOwner.Player4;
            return plan;
        }

        /// <summary>The label of a lance slot's button on the ship: the owner's colour, the slot and the pilot.</summary>
        public static string PlanButton(int slot, string pilot, int ownerColour) => ColourBox(ownerColour) + " " + LanceButton(slot, pilot);

        /// <summary>
        /// Whether a conversation starting on the host is sent to the guest as a story conversation: UCU sends group
        /// (story) conversations; the mod adds one-on-one crew chats (MirrorCrewChats).
        /// </summary>
        public static bool MirrorAsStory(bool isGroup, bool mirrorCrewChats) => isGroup || mirrorCrewChats;

        /// <summary>
        /// What the company looks like on the ship, for telling each player what the other changed. Mechs by GUID
        /// (name and a loadout signature), pilots by GUID (callsign and a skills/injury signature), storage by item name.
        /// </summary>
        public sealed class ShipState
        {
            public readonly Dictionary<string, (string name, string loadout)> Mechs = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
            public readonly Dictionary<string, (string callsign, string skills)> Pilots = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> Items = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        /// <summary>
        /// One line per change between two looks at the ship, said as "who did it" ("GunGreenEyes hired Medusa.").
        /// Storage lines are left out when a Mech was refit (a refit moves items in and out of storage), and at most
        /// a few items are named.
        /// </summary>
        public static List<string> DescribeChanges(ShipState before, ShipState after, string who)
        {
            var lines = new List<string>();
            if (before == null || after == null) return lines;
            who = string.IsNullOrEmpty(who) ? "Your partner" : who;
            bool refit = false;
            foreach (var m in after.Mechs)
            {
                if (!before.Mechs.TryGetValue(m.Key, out var old)) lines.Add(who + " added " + m.Value.name + " to the Mech bay.");
                else if (old.loadout != m.Value.loadout) { lines.Add(who + " refit " + m.Value.name + "."); refit = true; }
                else if (old.name != m.Value.name) lines.Add(who + " renamed " + old.name + " to " + m.Value.name + ".");
            }
            foreach (var m in before.Mechs)
                if (!after.Mechs.ContainsKey(m.Key)) lines.Add(who + " removed " + m.Value.name + " from the Mech bay.");
            foreach (var p in after.Pilots)
            {
                if (!before.Pilots.TryGetValue(p.Key, out var old)) lines.Add(who + " hired " + p.Value.callsign + ".");
                else if (old.skills != p.Value.skills) lines.Add(who + " trained " + p.Value.callsign + ".");
                else if (old.callsign != p.Value.callsign) lines.Add(who + " renamed " + old.callsign + " to " + p.Value.callsign + ".");
            }
            foreach (var p in before.Pilots)
                if (!after.Pilots.ContainsKey(p.Key)) lines.Add(who + " dismissed " + p.Value.callsign + ".");
            if (!refit)
            {
                var gained = new List<string>();
                var lost = new List<string>();
                foreach (string item in after.Items.Keys.Union(before.Items.Keys).OrderBy(k => k, StringComparer.Ordinal))
                {
                    int was = before.Items.TryGetValue(item, out int b) ? b : 0, now = after.Items.TryGetValue(item, out int a) ? a : 0;
                    if (now > was) gained.Add((now - was) + "x " + item);
                    else if (now < was) lost.Add((was - now) + "x " + item);
                }
                if (gained.Count > 0) lines.Add(who + " added to storage: " + Few(gained) + ".");
                if (lost.Count > 0) lines.Add(who + " took from storage: " + Few(lost) + ".");
            }
            return lines;
        }

        static string Few(List<string> items) =>
            string.Join(", ", items.Take(4).ToArray()) + (items.Count > 4 ? " and " + (items.Count - 4) + " more" : "");

        /// <summary>
        /// Who made the change the watcher just saw. Host: the guest, if one of their requests was handled in the last
        /// few seconds; otherwise the host (not announced to themselves). Guest: the host, unless the guest's own
        /// request was sent in the last few seconds. Null = it was you: say nothing.
        /// </summary>
        public static string ChangedBy(bool isHost, double secondsSincePartnerRequest, double secondsSinceOwnRequest, string partnerName)
        {
            const double window = 5;
            if (isHost) return secondsSincePartnerRequest >= 0 && secondsSincePartnerRequest < window ? partnerName ?? "Your partner" : null;
            return secondsSinceOwnRequest >= 0 && secondsSinceOwnRequest < window ? null : partnerName ?? "The host";
        }

        /// <summary>The host went to the main menu with the team connected: "ccoop|status|v1|menu".</summary>
        public const string HostAtMenuMessage = SyncPrefix + "status|v1|menu";

        /// <summary>What the team is told while the host is at the main menu.</summary>
        public const string HostAtMenuText =
            "The host is at the main menu choosing the next game. Stay here: you're still in the team, and your game follows as soon as they load a Campaign or Career save or start a new one.";

        /// <summary>
        /// Host: whether to tell the team it's at the main menu now: hosting with someone connected, no campaign loaded
        /// (not mid-load), and not told yet since the last campaign was up.
        /// </summary>
        public static bool ShouldTellHostAtMenu(bool hosting, int connected, bool campaignLoaded, bool loading, bool alreadyTold) =>
            hosting && connected > 0 && !campaignLoaded && !loading && !alreadyTold;

        /// <summary>The host's hello to a guest who connects: its mod version and player id.</summary>
        public static string EncodeHello(string modVersion, string hostId) => SyncPrefix + "hello|v1|" + modVersion + "|" + hostId;

        /// <summary>(version, hostId) from a hello, or null if it isn't one. The id may be empty.</summary>
        public static string[] DecodeHello(string payload)
        {
            const string head = SyncPrefix + "hello|v1|";
            if (payload == null || !payload.StartsWith(head, StringComparison.Ordinal)) return null;
            string rest = payload.Substring(head.Length);
            int bar = rest.IndexOf('|');
            return bar < 0 ? new[] { rest, "" } : new[] { rest.Substring(0, bar), rest.Substring(bar + 1) };
        }

        /// <summary>The guest's warning when the host runs another version of this mod (null when they match).</summary>
        public static string VersionMismatchText(string hostVersion, string myVersion) =>
            string.IsNullOrEmpty(hostVersion) || string.Equals(hostVersion, myVersion, StringComparison.Ordinal) ? null
            : "The host has Campaign Co-op " + hostVersion + " and you have " + (string.IsNullOrEmpty(myVersion) ? "another version" : myVersion) +
              ". Install the same version on both PCs, or battles may not stay in step.";

        /// <summary>One installed BattletechUCU mod: its short name ("BattleMechs", or a Mech model folder "CAB-IS-CivilWar"), version, and imported Mechs (count and a fingerprint of their files; 0 and "" for none).</summary>
        public sealed class ModEntry
        {
            public string Name = "", Version = "", Hash = "";
            public int Mechs;
        }

        /// <summary>The host's installed mods, sent to a guest who connects: "ccoop|mods|v1|Name:version:mechs:hash;...".</summary>
        public static string EncodeModSet(IEnumerable<ModEntry> mods) =>
            SyncPrefix + "mods|v1|" + string.Join(";", mods.OrderBy(m => m.Name, StringComparer.Ordinal)
                .Select(m => Clean(m.Name) + ":" + Clean(m.Version) + ":" + m.Mechs + ":" + Clean(m.Hash)).ToArray());

        static string Clean(string s) => (s ?? "").Replace(":", "").Replace(";", "").Replace("|", "");

        /// <summary>The mods in a mods message, or null if it isn't one. Bad entries are skipped.</summary>
        public static List<ModEntry> DecodeModSet(string payload)
        {
            const string head = SyncPrefix + "mods|v1|";
            if (payload == null || !payload.StartsWith(head, StringComparison.Ordinal)) return null;
            var list = new List<ModEntry>();
            foreach (string item in payload.Substring(head.Length).Split(';'))
            {
                string[] f = item.Split(':');
                if (f.Length != 4 || f[0].Length == 0 || !int.TryParse(f[2], out int mechs)) continue;
                list.Add(new ModEntry { Name = f[0], Version = f[1], Mechs = mechs, Hash = f[3] });
            }
            return list;
        }

        /// <summary>
        /// The guest's warning when its BattletechUCU mods or imported Mechs differ from the host's (null when they match):
        /// one line per difference, then what to do. A Mech, weapon or part the guest doesn't have can hang the guest's game.
        /// </summary>
        public static string ModSetMismatchText(IList<ModEntry> host, IList<ModEntry> mine)
        {
            if (host == null || mine == null) return null;
            var lines = new List<string>();
            var have = mine.ToDictionary(m => m.Name, StringComparer.Ordinal);
            var theirs = host.ToDictionary(m => m.Name, StringComparer.Ordinal);
            foreach (ModEntry h in host.OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                if (!have.TryGetValue(h.Name, out ModEntry m))
                {
                    lines.Add("- " + h.Name + (IsModelFolder(h.Name) ? " (Mech models)" : "") + ": the host has it, you don't.");
                    continue;
                }
                if (h.Version != m.Version) lines.Add("- " + h.Name + ": the host has " + h.Version + ", you have " + m.Version + ".");
                if (h.Mechs != m.Mechs || h.Hash != m.Hash)
                    lines.Add("- " + h.Name + ": the host has " + MechCount(h.Mechs) + " imported, you have " + MechCount(m.Mechs) +
                              (h.Mechs == m.Mechs ? " (different files)." : "."));
            }
            foreach (ModEntry m in mine.OrderBy(x => x.Name, StringComparer.Ordinal))
                if (!theirs.ContainsKey(m.Name) && !IsModelFolder(m.Name)) lines.Add("- " + m.Name + ": you have it, the host doesn't."); // extra models do no harm
            if (lines.Count == 0) return null;
            return "Your mods don't match the host's. Your game can hang when it loads one of the host's Mechs, weapons or parts that you don't have:\n" +
                   string.Join("\n", lines.ToArray()) +
                   "\n\nInstall the same mods as the host. For imported Mechs, copy the host's BattleMechs\\imported folder into the same folder on your PC; " +
                   "Mech model folders (CAB-...) come from BattletechModders on GitHub. Then restart the game.";
        }

        /// <summary>
        /// A BattletechUCU mod's name from its game folder, the Mods.BattletechUCU. prefix already taken off: the folder is
        /// named by the mod and the UCU release (owner, 2026-12-11: "BattleMechs.2.4.6-5B"); an older install has no release.
        /// </summary>
        public static string ModFolderName(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return folder ?? "";
            var m = System.Text.RegularExpressions.Regex.Match(folder, @"^(.+?)\.\d+\.\d+\.\d+-\w+$");
            return m.Success ? m.Groups[1].Value : folder;
        }

        /// <summary>A Community Asset Bundle folder in Mods (the imported Mechs' models), as the mod check lists it.</summary>
        public static bool IsModelFolder(string name) => name != null && name.StartsWith("CAB-", StringComparison.OrdinalIgnoreCase);

        static string MechCount(int n) => n == 0 ? "no Mechs" : n == 1 ? "1 Mech" : n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " Mechs";

        /// <summary>Told to a friend who accepts an invite from inside a campaign (UCU ignores it there).</summary>
        /// <summary>The popup when a Steam invite is accepted while in a game: JOIN goes to the main menu and joins by itself.</summary>
        public const string JoinInviteTitle = "JOIN YOUR FRIEND?";

        public static string JoinInviteText(bool alreadyAGuest, bool inBattle) =>
            "You accepted a Steam invite. To join, your game goes to the main menu and joins your friend from there, by itself.\n\n" +
            (alreadyAGuest
                ? "You leave the co-op game you're in now (its host keeps playing)."
                : "Your own campaign closes: anything since your last save " + (inBattle ? "(including this battle) " : "") + "is lost. Choose NOT NOW and save first if you want to keep it, then accept the invite again.");

        /// <summary>Fallback if going to the main menu fails: do it by hand.</summary>
        public static string InviteIgnoredText(bool alreadyAGuest) =>
            alreadyAGuest
                ? "You accepted an invite, but you're already in someone's co-op game. Leave it first (Esc > Quit to main menu), then accept the invite again."
                : "You accepted an invite, but you're in your own campaign. Go to the main menu (Esc > Quit to main menu, no need to save), then accept the invite again from Steam.";

        /// <summary>INVITE FRIEND when Steam's overlay isn't available (the game wasn't started through Steam, or the
        /// overlay is off): the mod opens the friends list in Steam instead.</summary>
        public const string InviteWithoutOverlayText =
            "Steam's in-game overlay isn't available, so its invite list can't open here. Your friends list is open in Steam: "
            + "right-click your friend > Invite to Game. (Start the game through Steam, with the Steam overlay on, and INVITE FRIEND opens the list in the game.)";

        /// <summary>The chat line in a battle the host plays alone: it can still be joined.</summary>
        public static string JoinableLine() =>
            "Co-op: a friend can join this battle (in Steam, right-click them > Invite to Game); " + GuestGetsText(true) + ". Esc > COOP for more.";

        public enum LobbyStep { Nothing, Open, HandOver, Close }

        /// <summary>
        /// InviteFromMainMenu: the Steam lobby the mod opens at the main menu so Invite to Game works before a save is
        /// loaded. Opened at the main menu (no campaign, no battle, not hosting, not a guest). Kept while a campaign loads
        /// (the auto-host session takes over the same lobby, so invites already sent stay valid), handed over once hosting.
        /// Closed for anything else: joining someone as a guest, a skirmish battle, or a campaign without AutoHost.
        /// </summary>
        public static LobbyStep MenuLobby(bool open, bool campaignLoaded, bool inBattle, bool hosting, bool isGuest, bool autoHost)
        {
            bool atMenu = !campaignLoaded && !inBattle && !hosting && !isGuest;
            if (!open) return atMenu ? LobbyStep.Open : LobbyStep.Nothing;
            if (atMenu) return LobbyStep.Nothing;
            if (isGuest) return LobbyStep.Close;
            if (hosting) return LobbyStep.HandOver;
            if (campaignLoaded && autoHost) return LobbyStep.Nothing; // loading: auto-host is about to open the session
            return LobbyStep.Close;
        }

        /// <summary>What the host is told when a friend connects.</summary>
        public static string ConnectedText(string name, bool inBattle) =>
            (string.IsNullOrEmpty(name) ? "A player" : name) + " has connected." +
            " " + Capital(GuestGetsText(inBattle)) + ". Esc > COOP shows who's here.";

        static string Capital(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>Guest: whether to keep retrying a Steam host who isn't hosting yet (they're still at their main menu).</summary>
        public static bool KeepWaitingForHost(DateTime since, DateTime now, int waitSeconds) =>
            waitSeconds > 0 && since != default(DateTime) && now >= since && (now - since).TotalSeconds < waitSeconds;


        /// <summary>
        /// Everything UCU lets the host grant a guest on the ship (BattleTech.Network.CampaignPermission): MechBay 0x1,
        /// Starmap 0x2, Store 0x4, Engineering 0x8, Mechwarriors 0x10, Contracts 0x20, FullControl 0x40, Decisions 0x100.
        /// Never Host (0x80): UCU keeps that for the host's own game.
        /// </summary>
        public const int GuestShipGrant = 0x1 | 0x2 | 0x4 | 0x8 | 0x10 | 0x20 | 0x40 | 0x100;

        /// <summary>A negotiated share at the top of its slider (the game stores them as 0..1).</summary>
        public const float MaxShare = 1f;

        /// <summary>Why Player 2's conversation choice isn't taken.</summary>
        public const string WatchConversationText = "The host makes the choices in conversations; you're watching.";

        /// <summary>The refusal when a MechWarrior is checked out to someone else.</summary>
        public static string PilotBusyText(string who) =>
            (string.IsNullOrEmpty(who) ? "The other player" : who) + " is training this MechWarrior right now. Try again when they confirm or reset.";

        /// <summary>WHO PILOTS WHAT: whose a Mech or MechWarrior is, as its button says: "P1"-"P4", or "NOBODY".</summary>
        public static string OwnerLabel(int seat) => seat >= 1 && seat <= LanceSplit.MaxPlayers ? "P" + seat : "NOBODY";

        /// <summary>WHO PILOTS WHAT: the host's click gives it to the next one: NOBODY, P1, P2, P3, P4, NOBODY.</summary>
        public static int NextOwner(int seat) => seat >= 0 && seat < LanceSplit.MaxPlayers ? seat + 1 : 0;

        /// <summary>WHO PILOTS WHAT's players list: "2 Mechs, 1 MechWarrior", or "nothing yet".</summary>
        public static string OwnsText(int mechs, int pilots)
        {
            var parts = new List<string>();
            if (mechs > 0) parts.Add(mechs + (mechs == 1 ? " Mech" : " Mechs"));
            if (pilots > 0) parts.Add(pilots + (pilots == 1 ? " MechWarrior" : " MechWarriors"));
            return parts.Count == 0 ? "nothing yet" : string.Join(", ", parts.ToArray());
        }

        /// <summary>The refusal when a Mech or MechWarrior belongs to another seat (SeatGear.EditBlocked).</summary>
        public static string SeatOwnsText(int seat, string who, bool pilot) =>
            "This " + (pilot ? "MechWarrior" : "Mech") + " belongs to P" + seat + (string.IsNullOrEmpty(who) ? "" : " (" + who + ")") +
            ", so only they can change it. The host can give it to another seat in COOP > MECHS.";

        /// <summary>A player's check-outs in one line: "CHECKED OUT: Atlas AS7-D, Glitch", or null for none.</summary>
        public static string CheckedOutText(IEnumerable<string> names)
        {
            var list = (names ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrEmpty(n)).ToList();
            return list.Count == 0 ? null : "CHECKED OUT: " + string.Join(", ", list.ToArray());
        }

        /// <summary>
        /// Reads which MechWarrior a UCU Barracks request is about: "v1;op;version;pilotId;..." for levelup, dismiss and
        /// customize. False for hire (an applicant, nobody's yet) and anything malformed.
        /// </summary>
        public static bool TryReadPilotRequest(string args, out string op, out string pilotId)
        {
            op = null;
            pilotId = null;
            string[] f = (args ?? "").Split(';');
            if (f.Length < 4 || f[0] != "v1") return false;
            op = f[1];
            if (op != "levelup" && op != "dismiss" && op != "customize") return false;
            try { pilotId = Uri.UnescapeDataString(f[3]); } catch (UriFormatException) { return false; }
            return pilotId.Length > 0;
        }

        /// <summary>Whether a guest's current grant (UCU's flags) lacks anything of the full ship grant.</summary>
        public static bool NeedsGuestGrant(int current) => (current & GuestShipGrant) != GuestShipGrant;

        /// <summary>The request kind the guest sends for ship actions UCU keeps for the host (expenditure, alliances, heraldry).</summary>
        public const string ShipRequestKind = "CCoop";

        /// <summary>UCU's FullControl flag: what a guest needs for the mod's ship requests.</summary>
        public const int FullControlFlag = 0x40;

        /// <summary>Whether a guest with these UCU flags may send the mod's ship requests.</summary>
        public static bool MayUseShipRequests(int flags) => (flags & FullControlFlag) != 0;

        /// <summary>
        /// A guest's ship request as UCU's request payload carries it: "op;field;field", every part escaped so it holds no
        /// '|' (UCU splits its payload on it) and no ';'.
        /// </summary>
        public static string EncodeShipRequest(string op, params string[] fields) =>
            string.Join(";", new[] { op }.Concat(fields ?? new string[0]).Select(f => Uri.EscapeDataString(f ?? "")).ToArray());

        /// <summary>Reads EncodeShipRequest's text back; false for empty or malformed text.</summary>
        public static bool TryDecodeShipRequest(string args, out string op, out string[] fields)
        {
            op = null;
            fields = new string[0];
            if (string.IsNullOrEmpty(args)) return false;
            try
            {
                string[] parts = args.Split(';').Select(Uri.UnescapeDataString).ToArray();
                if (parts[0].Length == 0) return false;
                op = parts[0];
                fields = parts.Skip(1).ToArray();
                return true;
            }
            catch (UriFormatException) { return false; }
        }

        /// <summary>Why the other player can't change a Mech someone has already refitted or repaired.</summary>
        public static string ClaimedText(string claimantName, bool untilNextContract = false) =>
            (string.IsNullOrEmpty(claimantName) ? "The other player" : claimantName) +
            " has already worked on this Mech, so only they can change it" + (untilNextContract ? " until the next contract." : ".");
    }

    /// <summary>
    /// Who has worked on which Mech on the ship. The first player to refit or repair a Mech claims it, and the other
    /// player can't change it (Mech Lab, repair, scrap, store, move), so two players never edit the same Mech. The host
    /// keeps this store (the guest's changes are requests the host's game carries out), and a claim no longer counts
    /// once its player has left.
    /// </summary>
    /// <summary>
    /// Pilot check-out (the Barracks): while one player is training a MechWarrior (has skill points picked but not
    /// confirmed), nobody else may train, dismiss or customise them. Checked in again on confirm, reset, picking another
    /// MechWarrior or leaving the Barracks, and when the player leaves the game. Each player holds at most one.
    /// </summary>
    public sealed class PilotCheckouts
    {
        readonly Dictionary<string, string> _holder = new Dictionary<string, string>(StringComparer.Ordinal);

        public int Count => _holder.Count;

        /// <summary>Every check-out: pilot ID and who has it.</summary>
        public List<KeyValuePair<string, string>> All() => _holder.ToList();

        public string HolderOf(string pilotId) =>
            pilotId != null && _holder.TryGetValue(pilotId, out string who) ? who : null;

        /// <summary>The player (still here) who has this MechWarrior checked out, if it isn't `me`; else null.</summary>
        public string BlockerFor(string pilotId, string me, Func<string, bool> isPresent)
        {
            string who = HolderOf(pilotId);
            if (who == null || string.Equals(who, me, StringComparison.Ordinal)) return null;
            return isPresent == null || isPresent(who) ? who : null;
        }

        /// <summary>Checks a MechWarrior out to `me` (giving back any other `me` held). Returns who blocks it, or null if `me` now has it.</summary>
        public string CheckOut(string pilotId, string me, Func<string, bool> isPresent)
        {
            if (string.IsNullOrEmpty(pilotId) || string.IsNullOrEmpty(me)) return null;
            string blocker = BlockerFor(pilotId, me, isPresent);
            if (blocker != null) return blocker;
            CheckInAll(me);
            _holder[pilotId] = me;
            return null;
        }

        /// <summary>Gives a MechWarrior back, if `me` has them.</summary>
        public bool CheckIn(string pilotId, string me)
        {
            if (pilotId == null || HolderOf(pilotId) != me) return false;
            return _holder.Remove(pilotId);
        }

        /// <summary>Gives back everything `me` has checked out. Returns how many.</summary>
        public int CheckInAll(string me)
        {
            var mine = _holder.Where(kv => kv.Value == me).Select(kv => kv.Key).ToList();
            foreach (string id in mine) _holder.Remove(id);
            return mine.Count;
        }

        public void Clear() => _holder.Clear();
    }

    /// <summary>
    /// What each seat holds, kept with the company (owner, 2026-12-10): specific Mechs from the bay and specific
    /// MechWarriors. A seat is a set of choices, not a person. Whoever sits in it later, even after a save, a quit and
    /// a different friend joining, picks up the seat's Mechs and MechWarriors as the last occupant left them.
    ///
    /// The lance follows the gear: a lance slot goes to the seat that owns its Mech, else the seat that owns its
    /// MechWarrior, else the lance plan as before (SlotSeat). The host may give anything to any seat. A player may take
    /// an unowned Mech or MechWarrior for their own seat, or give back one of their own (MayGive). Mechs are keyed by
    /// MechDef.GUID and MechWarriors by their pilot ID, both kept in the save. In the save the gear is one company tag
    /// per item (Tags/ReadTags, "BattletechUCU_gear_m3_<guid>"); guests get the whole book as one message (Encode/Decode).
    /// </summary>
    public sealed class SeatGear
    {
        public const string TagPrefix = "BattletechUCU_gear_";
        const string WirePrefix = CoopRules.SyncPrefix + "gear|v1|";
        readonly Dictionary<string, int> _mechs = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, int> _pilots = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly object _lock = new object();

        Dictionary<string, int> Book(bool pilot) => pilot ? _pilots : _mechs;

        /// <summary>The seat (1-4) that holds this Mech (pilot = false) or MechWarrior (pilot = true); 0 when none does.</summary>
        public int SeatOf(bool pilot, string id)
        {
            lock (_lock) return !string.IsNullOrEmpty(id) && Book(pilot).TryGetValue(id, out int s) ? s : 0;
        }

        /// <summary>Gives a Mech or MechWarrior to seat 1-4; seat 0 gives it back to no one. True if anything changed.</summary>
        public bool Give(bool pilot, string id, int seat)
        {
            if (string.IsNullOrEmpty(id) || seat < 0 || seat > LanceSplit.MaxPlayers) return false;
            lock (_lock)
            {
                var book = Book(pilot);
                book.TryGetValue(id, out int before);
                if (before == seat) return false;
                if (seat == 0) book.Remove(id); else book[id] = seat;
                return true;
            }
        }

        /// <summary>How many Mechs (or MechWarriors) a seat holds.</summary>
        public int Count(int seat, bool pilot)
        {
            lock (_lock) return Book(pilot).Values.Count(v => v == seat);
        }

        public bool IsEmpty { get { lock (_lock) return _mechs.Count == 0 && _pilots.Count == 0; } }

        public void Clear() { lock (_lock) { _mechs.Clear(); _pilots.Clear(); } }

        /// <summary>Forgets Mechs sold or scrapped and MechWarriors dismissed or killed. True if anything was dropped.</summary>
        public bool Prune(Func<string, bool> mechExists, Func<string, bool> pilotExists)
        {
            lock (_lock)
            {
                var gone = _mechs.Keys.Where(k => !mechExists(k)).Select(k => (false, k))
                    .Concat(_pilots.Keys.Where(k => !pilotExists(k)).Select(k => (true, k))).ToList();
                foreach (var (pilot, k) in gone) Book(pilot).Remove(k);
                return gone.Count > 0;
            }
        }

        /// <summary>
        /// The seat that commands a lance slot: the seat holding its Mech, else the one holding its MechWarrior, else the
        /// planned seat (the lance plan, as before the gear existed).
        /// </summary>
        public int SlotSeat(string mechGuid, string pilotId, int planned)
        {
            int m = SeatOf(false, mechGuid);
            if (m > 0) return m;
            int p = SeatOf(true, pilotId);
            return p > 0 ? p : planned;
        }

        /// <summary>
        /// Whether a player may move a Mech or MechWarrior from seat `current` (0 = none) to seat `wanted` (0 = none).
        /// The host may do anything. A seated player (2-4) may take an unowned one for their own seat, or give back their own.
        /// </summary>
        public static bool MayGive(bool isHost, int mySeat, int current, int wanted)
        {
            if (wanted < 0 || wanted > LanceSplit.MaxPlayers) return false;
            if (isHost) return true;
            if (mySeat < 2 || mySeat > LanceSplit.MaxPlayers) return false;
            return (current == 0 && wanted == mySeat) || (current == mySeat && wanted == 0);
        }

        /// <summary>
        /// Whether a seat's Mech or MechWarrior is closed to a player (owner, 2026-12-11: the host assigns players to
        /// seats, and each seat's player changes their own Mechs and MechWarriors, so nobody overwrites another's work).
        /// Unowned gear (ownerSeat 0) is open to all, with check-outs; a seat's own player may always change it. Anyone
        /// else is kept out while that seat's player is here; when nobody sits in the seat, the host (seat 1) may.
        /// </summary>
        public static bool EditBlocked(int ownerSeat, int mySeat, bool ownerPresent)
        {
            if (ownerSeat < 1 || ownerSeat > LanceSplit.MaxPlayers || ownerSeat == mySeat) return false;
            return ownerPresent || mySeat != 1;
        }

        /// <summary>Company tags for the save: one per item, "BattletechUCU_gear_m3_<guid>" or "..._p2_<pilot id>".</summary>
        public List<string> Tags()
        {
            lock (_lock)
                return _mechs.Select(kv => TagPrefix + "m" + kv.Value + "_" + kv.Key)
                    .Concat(_pilots.Select(kv => TagPrefix + "p" + kv.Value + "_" + kv.Key))
                    .OrderBy(t => t, StringComparer.Ordinal).ToList();
        }

        public static bool IsTag(string tag) => tag != null && tag.StartsWith(TagPrefix, StringComparison.Ordinal);

        /// <summary>Replaces the book with the gear tags among a save's company tags (others are ignored).</summary>
        public void ReadTags(IEnumerable<string> tags)
        {
            var items = new List<(bool, string, int)>();
            foreach (string t in tags ?? Enumerable.Empty<string>())
                if (IsTag(t) && TryItem(t.Substring(TagPrefix.Length), '_', out var item)) items.Add(item);
            Replace(items);
        }

        /// <summary>The whole book as one host-to-guest message: "ccoop|gear|v1|m3=<guid>|p2=<pilot id>|...".</summary>
        public string Encode()
        {
            lock (_lock)
                return WirePrefix + string.Join("|", _mechs.Select(kv => "m" + kv.Value + "=" + kv.Key)
                    .Concat(_pilots.Select(kv => "p" + kv.Value + "=" + kv.Key)).ToArray());
        }

        /// <summary>Reads Encode's message; null when the payload isn't one.</summary>
        public static List<(bool pilot, string id, int seat)> Decode(string payload)
        {
            if (payload == null || !payload.StartsWith(WirePrefix, StringComparison.Ordinal)) return null;
            var items = new List<(bool, string, int)>();
            foreach (string part in payload.Substring(WirePrefix.Length).Split('|'))
                if (TryItem(part, '=', out var item)) items.Add(item);
            return items;
        }

        public void Replace(IEnumerable<(bool pilot, string id, int seat)> items)
        {
            lock (_lock)
            {
                _mechs.Clear();
                _pilots.Clear();
                foreach (var (pilot, id, seat) in items ?? Enumerable.Empty<(bool, string, int)>())
                    if (!string.IsNullOrEmpty(id) && seat >= 1 && seat <= LanceSplit.MaxPlayers) Book(pilot)[id] = seat;
            }
        }

        // "m3_<id>" (tag) or "m3=<id>" (wire): kind letter, seat digit, separator, id.
        static bool TryItem(string text, char separator, out (bool pilot, string id, int seat) item)
        {
            item = default;
            if (text == null || text.Length < 4 || (text[0] != 'm' && text[0] != 'p') || text[2] != separator) return false;
            int seat = text[1] - '0';
            if (seat < 1 || seat > LanceSplit.MaxPlayers) return false;
            item = (text[0] == 'p', text.Substring(3), seat);
            return true;
        }
    }

    /// <summary>
    /// What each player has checked out right now (owner, 2026-12-11): a Mech open in someone's Mech Lab (UCU's lock) or
    /// a MechWarrior someone is training (PilotCheckouts). The host's game knows; it sends the list to every guest
    /// ("ccoop|out|v1|m=<guid>=<player>|p=<pilot id>=<player>", ids escaped), and the PARTY panel and COOP > MECHS show
    /// "CHECKED OUT" so everyone sees who is working on what.
    /// </summary>
    public sealed class CheckOuts
    {
        const string WirePrefix = CoopRules.SyncPrefix + "out|v1|";
        readonly List<(bool pilot, string id, string player)> _items = new List<(bool, string, string)>();

        public CheckOuts() { }

        public CheckOuts(IEnumerable<(bool pilot, string id, string player)> items)
        {
            foreach (var it in items ?? Enumerable.Empty<(bool, string, string)>())
                if (!string.IsNullOrEmpty(it.id) && !string.IsNullOrEmpty(it.player)) _items.Add(it);
            _items.Sort((a, b) => string.CompareOrdinal((a.pilot ? "p" : "m") + a.id, (b.pilot ? "p" : "m") + b.id));
        }

        public IList<(bool pilot, string id, string player)> Items => _items.AsReadOnly();

        /// <summary>Who has this Mech (pilot = false) or MechWarrior checked out, or null.</summary>
        public string HolderOf(bool pilot, string id) =>
            _items.Where(i => i.pilot == pilot && i.id == id).Select(i => i.player).FirstOrDefault();

        /// <summary>A player's check-outs: Mechs first, then MechWarriors.</summary>
        public List<(bool pilot, string id)> Of(string player) =>
            _items.Where(i => i.player == player).OrderBy(i => i.pilot).Select(i => (i.pilot, i.id)).ToList();

        public string Encode() =>
            WirePrefix + string.Join("|", _items.Select(i => (i.pilot ? "p=" : "m=") + Uri.EscapeDataString(i.id) + "=" + Uri.EscapeDataString(i.player)).ToArray());

        /// <summary>Reads Encode's message; null when the payload isn't one.</summary>
        public static CheckOuts Decode(string payload)
        {
            if (payload == null || !payload.StartsWith(WirePrefix, StringComparison.Ordinal)) return null;
            var items = new List<(bool, string, string)>();
            foreach (string part in payload.Substring(WirePrefix.Length).Split('|'))
            {
                string[] f = part.Split('=');
                if (f.Length != 3 || (f[0] != "m" && f[0] != "p")) continue;
                try { items.Add((f[0] == "p", Uri.UnescapeDataString(f[1]), Uri.UnescapeDataString(f[2]))); }
                catch (UriFormatException) { }
            }
            return new CheckOuts(items);
        }
    }

    public sealed class MechClaims
    {
        readonly Dictionary<string, string> _byMech = new Dictionary<string, string>(StringComparer.Ordinal);

        public int Count => _byMech.Count;

        /// <summary>The player who has claimed a Mech, or null.</summary>
        public string ClaimantOf(string mechGuid) =>
            !string.IsNullOrEmpty(mechGuid) && _byMech.TryGetValue(mechGuid, out string who) ? who : null;

        /// <summary>
        /// Records that a player changed a Mech. The first player keeps it while they are still here (isPresent);
        /// returns whether this player now holds the claim.
        /// </summary>
        public bool Claim(string mechGuid, string playerId, Func<string, bool> isPresent)
        {
            if (string.IsNullOrEmpty(mechGuid) || string.IsNullOrEmpty(playerId)) return false;
            string was = ClaimantOf(mechGuid);
            if (was != null && was != playerId && isPresent != null && isPresent(was)) return false;
            _byMech[mechGuid] = playerId;
            return true;
        }

        /// <summary>The player (still here) whose claim keeps `me` from changing a Mech, or null if `me` may change it.</summary>
        public string BlockerFor(string mechGuid, string me, Func<string, bool> isPresent)
        {
            string who = ClaimantOf(mechGuid);
            if (who == null || string.Equals(who, me, StringComparison.Ordinal)) return null;
            return isPresent == null || isPresent(who) ? who : null;
        }

        public void Clear() => _byMech.Clear();

        /// <summary>Forgets one Mech's claim (the in-game self test cleans up after itself).</summary>
        public void Release(string mechGuid) { if (mechGuid != null) _byMech.Remove(mechGuid); }
    }
}
