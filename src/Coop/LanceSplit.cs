using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop
{
    /// <summary>
    /// Who controls a lance slot in a co-op session: a seat, never a stored player id. Seat 1 is the host (Player 1);
    /// seats 2-4 are the other players in the order they first joined this session (UCU's roster order), so a seat
    /// stays the same player for the whole session even if they drop out and come back. Up to four players.
    /// </summary>
    public enum SlotOwner
    {
        /// <summary>The slot holds no Mech, so nobody controls it.</summary>
        None = 0,
        /// <summary>Player 1, the host.</summary>
        Host = 1,
        /// <summary>Player 2: the first other player to join.</summary>
        Guest = 2,
        Player3 = 3,
        Player4 = 4,
    }

    /// <summary>
    /// Ticket E3.1: the one rule for the lance split. With GuestStartsSpectating (the mod's default, NewPlayersSpectate)
    /// the host starts with every slot and a new player is a spectator until the host gives them a Mech; without it,
    /// the classic split: host = slots 0-1 (Mechs 1-2), guest = slots 2-3 (Mechs 3-4). The host changes it per slot
    /// in COOP > MECHS (Plan).
    /// Pure: no game types, so it is unit-tested on its own (tests/) and every patch (lance screen, save load,
    /// rejoin) asks this one function.
    /// </summary>
    public static class LanceSplit
    {
        public const int HostSlots = 2;

        /// <summary>The most players in one session (UCU's own limit): the host and three others.</summary>
        public const int MaxPlayers = 4;

        /// <summary>The Mechs and MechWarriors each seat holds (kept in the save; see SeatGear).</summary>
        public static readonly SeatGear Gear = new SeatGear();

        /// <summary>Seat n (1-4) as a SlotOwner; anything else is None.</summary>
        public static SlotOwner Seat(int player) => player >= 1 && player <= MaxPlayers ? (SlotOwner)player : SlotOwner.None;

        /// <summary>Gives a slot to a seat for the next contract (COOP > MECHS). Returns whether it changed.</summary>
        public static bool SetPlanned(int slotIndex, SlotOwner who)
        {
            if (slotIndex < 0 || slotIndex >= PlanSlots || who == SlotOwner.None) return false;
            if (_plan[slotIndex] == who) return false;
            var next = Plan;
            next[slotIndex] = who;
            _plan = next;
            return true;
        }

        /// <summary>Whether a seat has no planned Mech in the first `slots` slots: that player spectates.</summary>
        public static bool Spectates(SlotOwner who, int slots)
        {
            for (int i = 0; i < slots; i++) if (Planned(i) == who) return false;
            return true;
        }

        /// <summary>
        /// The owner of a slot when only some seats are filled: the planned seat if that player is here, else the host
        /// (a Mech planned for someone who isn't here is the host's until they are).
        /// </summary>
        public static SlotOwner OwnerOf(int slotIndex, bool slotHasMech, System.Func<SlotOwner, bool> seatPresent)
        {
            if (slotIndex < 0 || !slotHasMech) return SlotOwner.None;
            SlotOwner planned = Planned(slotIndex);
            return planned == SlotOwner.Host || (seatPresent != null && seatPresent(planned)) ? planned : SlotOwner.Host;
        }
        public const int PlanSlots = 8;

        /// <summary>New players start with no Mechs (spectators) until the host assigns one. False: the classic 1-2 / 3-4 split.</summary>
        public static bool GuestStartsSpectating { get; private set; }

        static SlotOwner[] _plan = DefaultPlan();

        /// <summary>Sets how a session starts (NewPlayersSpectate) and resets the plan to it.</summary>
        public static void UseDefaults(bool guestStartsSpectating)
        {
            GuestStartsSpectating = guestStartsSpectating;
            _plan = DefaultPlan();
        }

        /// <summary>The default plan: every slot the host's (new players spectate), or host Mechs 1-2 and the guest the rest.</summary>
        public static SlotOwner[] DefaultPlan()
        {
            var plan = new SlotOwner[PlanSlots];
            for (int i = 0; i < PlanSlots; i++) plan[i] = GuestStartsSpectating || i < HostSlots ? SlotOwner.Host : SlotOwner.Guest;
            return plan;
        }

        /// <summary>Whether the guest has no planned Mech in the first `slots` slots: they spectate.</summary>
        public static bool GuestSpectates(int slots) => Spectates(SlotOwner.Guest, slots);

        /// <summary>
        /// Who gets each lance slot when a guest is connected, set in the Cooperative menu before a contract
        /// (ASSIGN MECHS on the ship). Replaced whole, never edited in place.
        /// </summary>
        public static SlotOwner[] Plan => (SlotOwner[])_plan.Clone();

        public static void SetPlan(SlotOwner[] plan)
        {
            var next = DefaultPlan();
            if (plan != null) for (int i = 0; i < PlanSlots && i < plan.Length; i++) if (plan[i] != SlotOwner.None) next[i] = plan[i];
            _plan = next;
        }

        /// <summary>Clicking a slot in ASSIGN MECHS on the ship: it goes to the other player. Returns the new owner.</summary>
        public static SlotOwner TogglePlanned(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= PlanSlots) return SlotOwner.None;
            var next = Plan;
            next[slotIndex] = next[slotIndex] == SlotOwner.Host ? SlotOwner.Guest : SlotOwner.Host;
            _plan = next;
            return next[slotIndex];
        }

        /// <summary>The planned owner of a slot (with a guest connected).</summary>
        public static SlotOwner Planned(int slotIndex) =>
            slotIndex < 0 ? SlotOwner.None : slotIndex < PlanSlots ? _plan[slotIndex] : GuestStartsSpectating ? SlotOwner.Host : SlotOwner.Guest;

        /// <param name="slotIndex">Zero-based lance slot (0 = Mech 1).</param>
        /// <param name="slotHasMech">Whether a Mech is in that slot.</param>
        /// <param name="guestConnected">Whether a guest is in the session. With no guest the host controls everything.</param>
        public static SlotOwner OwnerOf(int slotIndex, bool slotHasMech, bool guestConnected)
        {
            if (slotIndex < 0 || !slotHasMech) return SlotOwner.None;
            if (!guestConnected) return SlotOwner.Host;
            return Planned(slotIndex);
        }

        /// <summary>
        /// Ticket E3.4: whether a loaded co-op battle should still hold the guest's units for them.
        /// UCU gives an absent player's units to the host after its own timeout; this waits as long as the setting says.
        /// </summary>
        public static bool KeepWaitingForGuest(double secondsWaited, int waitLimitSeconds)
        {
            if (waitLimitSeconds <= 0) return true; // 0 or less: wait for the guest without limit
            return secondsWaited < waitLimitSeconds;
        }
    }
}
