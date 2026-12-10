using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Mods.BattletechUCU.MechCommander.Coop;
using Mods.BattletechUCU.MechCommander.Shared;
using NUnit.Framework;

/// <summary>
/// UCU's own code, run: the parts of Assembly-CSharp the mod hands data to that don't need the Unity engine
/// (the co-op map, the co-op record, the join gate, the campaign-channel decoders). Loaded from UCU_DIR and called by
/// reflection, so these show what the real game does with what the mod produces, not what its IL looks like.
/// Skipped when UCU's DLL isn't there.
/// </summary>
[TestFixture]
public class UcuRuntimeTests
{
    static Assembly _ucu;

    [SetUp]
    public void NeedsUcu()
    {
        if (!File.Exists(GameFiles.GameDll)) Assert.Ignore("UCU's Assembly-CSharp.dll not found (set UCU_DIR)");
        if (_ucu == null)
        {
            string dir = Path.GetDirectoryName(GameFiles.GameDll);
            AssemblyLoadContext.Default.Resolving += (ctx, name) =>
            {
                string p = Path.Combine(dir, name.Name + ".dll");
                return File.Exists(p) ? ctx.LoadFromAssemblyPath(p) : null;
            };
            _ucu = AssemblyLoadContext.Default.LoadFromAssemblyPath(GameFiles.GameDll);
        }
    }

    static Type T(string name) => _ucu.GetType(name, throwOnError: true);
    static object Call(Type t, string method, params object[] args) => t.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, args);
    static object Call(object o, string method, params object[] args) => o.GetType().GetMethod(method).Invoke(o, args);
    static T Get<T>(object o, string prop) => (T)o.GetType().GetProperty(prop).GetValue(o);

    const string Map = "BattleTech.Network.CoopUnitMap";
    const string Host = "host-id", Guest = "76561198000000002";

    /// <summary>A bound 4-Mech co-op map, the way UCU builds it at launch.</summary>
    static object NewMap(string local, params string[] owners)
    {
        object map = Activator.CreateInstance(T(Map));
        map.GetType().GetProperty("LocalPlayerId").SetValue(map, local);
        var slots = Get<List<string>>(map, "SlotOwners");
        slots.AddRange(owners);
        for (int i = 0; i < owners.Length; i++) Call(map, "BindSlot", i, "mech-" + i);
        return map;
    }

    static object GuestAdopts(object hostMap) =>
        Call(T(Map), "FromRejoinPayload", (string)Call(hostMap, "ToRejoinPayload"), Guest);

    [Test]
    public void TheLanceSplitBecomesTheGuestsMechsOnTheGuestsGame()
    {
        // The mod's split (host 1-2, guest 3-4), put in UCU's map, sent the way UCU sends it, read by the guest's UCU.
        var owners = new List<string>();
        CoopRules.ApplySplit(owners, 4, Guest); // "", "", guest, guest: UCU's ResolveSlotOwners turns "" into the host
        string[] launched = owners.Select(o => string.IsNullOrEmpty(o) ? Host : o).ToArray();
        object guestMap = GuestAdopts(NewMap(Host, launched));
        Assert.That(guestMap, Is.Not.Null);
        Assert.That(Get<List<string>>(guestMap, "SlotOwners"), Is.EqualTo(new[] { Host, Host, Guest, Guest }));
        var byUnit = Get<Dictionary<string, string>>(guestMap, "OwnersByUnitGuid");
        Assert.That(byUnit["mech-2"], Is.EqualTo(Guest));
        Assert.That(byUnit["mech-0"], Is.EqualTo(Host));
    }

    [Test]
    public void HandingAMechOverReachesTheGuestsGame()
    {
        // MechOwnership.Assign: change SlotOwners and OwnersByUnitGuid on the host's map, then SendRejoinCoopState.
        object hostMap = NewMap(Host, Host, Host, Guest, Guest);
        Get<List<string>>(hostMap, "SlotOwners")[1] = Guest;
        Get<Dictionary<string, string>>(hostMap, "OwnersByUnitGuid")["mech-1"] = Guest;
        object guestMap = GuestAdopts(hostMap);
        Assert.That(Get<Dictionary<string, string>>(guestMap, "OwnersByUnitGuid")["mech-1"], Is.EqualTo(Guest));
        Assert.That(Get<List<string>>(guestMap, "SlotOwners"), Is.EqualTo(new[] { Host, Guest, Guest, Guest }));
        Assert.That(Get<string>(guestMap, "LocalPlayerId"), Is.EqualTo(Guest), "the guest's game knows which Mechs are its own");
    }

    [Test]
    public void ABattleSaveWithoutPlayer2GivesTheHostEverythingUntilTheyJoin()
    {
        // NoWaitOnBattleLoadPatch: UCU's ReassignOwner(absent guest -> host).
        object map = NewMap(Host, Host, Host, Guest, Guest);
        int moved = (int)Call(map, "ReassignOwner", Guest, Host);
        Assert.That(moved, Is.EqualTo(2));
        Assert.That(Get<List<string>>(map, "SlotOwners").All(o => o == Host));
        Assert.That(Get<Dictionary<string, string>>(map, "OwnersByUnitGuid").Values.All(o => o == Host));
    }

    [Test]
    public void TheCoopRecordTheModWritesForAnyBattleSaveIsOneUcuCanReload()
    {
        // AnyBattleSaveOpensCoopPatch writes LaunchOwners = host x4 and no bindings yet; UCU's ApplyReload turns it into
        // "cmp9|coop|v1|owners|bindings" and throws if that doesn't parse.
        string owners = string.Join(",", CoopRules.HostOwnsAll(Host, CoopRules.MinLanceSlots));
        object reloaded = Call(T(Map), "FromRejoinPayload", "cmp9|coop|v1|" + owners + "|", Host);
        Assert.That(reloaded, Is.Not.Null, "UCU must accept a record whose Mechs aren't bound yet");
        Assert.That(Get<List<string>>(reloaded, "SlotOwners").Count, Is.EqualTo(CoopRules.MinLanceSlots));

        // After BindLoadedLancePatch: bindings in UCU's "slot:guid" form, sorted ordinally as the patch writes them.
        object bound = Call(T(Map), "FromRejoinPayload", "cmp9|coop|v1|" + owners + "|0:a;1:b;2:c;3:d", Host);
        Assert.That(Get<Dictionary<int, string>>(bound, "GuidBySlot")[2], Is.EqualTo("c"));
    }

    [Test]
    public void TheCoopRecordHasTheFieldsTheModFills()
    {
        object record = Activator.CreateInstance(T("BattleTech.Network.Server.CampaignCoopRecord"));
        foreach (string list in new[] { "Roster", "LaunchOwners", "Bindings" })
            Assert.That(record.GetType().GetProperty(list)?.GetValue(record) ?? record.GetType().GetField(list)?.GetValue(record), Is.InstanceOf<List<string>>(), list);
        foreach (string text in new[] { "ContractGuid", "HostPlayerId" })
            Assert.That((object)record.GetType().GetProperty(text) ?? record.GetType().GetField(text), Is.Not.Null, text);
    }

    [Test]
    public void TheJoinGatesAcceptLetsAWaitingFriendIn()
    {
        // AutoAcceptJoinPatch calls JoinGate.Accept(playerId) on the request UCU just raised.
        Type gateType = T("BattleTech.Network.Server.CampaignJoinGate");
        object gate = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(gateType);
        foreach (FieldInfo f in gateType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            if (f.GetValue(gate) == null && f.FieldType.GetConstructor(Type.EmptyTypes) != null && !f.FieldType.IsAbstract) f.SetValue(gate, Activator.CreateInstance(f.FieldType));

        Type pendingType = T("BattleTech.Network.Server.CampaignJoinGate+PendingJoin");
        object pending = Activator.CreateInstance(pendingType, nonPublic: true);
        pendingType.GetProperty("PlayerID").SetValue(pending, Guest);
        var byPlayer = (IDictionary)gateType.GetField("_pendingByPlayer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(gate);
        byPlayer[Guest] = pending;

        Assert.That((bool)Call(gate, "Accept", "someone-else"), Is.False, "only a waiting request can be accepted");
        Assert.That((bool)Call(gate, "Accept", Guest), Is.True);
        Assert.That((bool)pendingType.GetProperty("Approved").GetValue(pending), Is.True);

        pendingType.GetProperty("Approved").SetValue(pending, false);
        pendingType.GetProperty("Denied").SetValue(pending, true);
        Assert.That((bool)Call(gate, "Accept", Guest), Is.False, "a denied (e.g. banned) request stays denied");
    }

    [Test]
    public void AGameWithoutTheModIgnoresTheModsMessages()
    {
        // A guest's UCU tries a payload it doesn't recognise as a tick, then as a snapshot; both must refuse, not crash.
        var payloads = new[]
        {
            CoopRules.EncodeColours(new Dictionary<string, int> { [Host] = 0, [Guest] = 1 }),
            CoopRules.EncodeHello("v2", Host),
        };
        Type tick = T("BattleTech.Network.Models.Messages.CampaignTickNetworkMessage");
        Type snapshot = T("BattleTech.Network.Models.Messages.CampaignSnapshotNetworkMessage");
        foreach (string p in payloads)
        {
            Assert.That(Call(tick, "Decode", p), Is.Null, "tick: " + p);
            Assert.That((bool)Call(snapshot, "IsLegacyPayload", p), Is.False, "legacy: " + p);
            Assert.That(Call(snapshot, "Decode", p), Is.Null, "snapshot: " + p);
        }
    }

    [Test]
    public void ARosterRowHasWhatTheMenuReads()
    {
        object row = Activator.CreateInstance(T("BattleTech.Network.Server.CampaignRosterEntry"));
        row.GetType().GetProperty("playerId").SetValue(row, Guest);
        row.GetType().GetProperty("handle").SetValue(row, "GunGreenEyes");
        row.GetType().GetProperty("connected").SetValue(row, true);
        var listed = CoopRules.SessionPlayers(Host, "Gideonkain", new[]
        {
            new CoopRules.RosterRow(Get<string>(row, "playerId"), Get<string>(row, "handle"), Get<bool>(row, "connected")),
        });
        Assert.That(listed.Select(p => p.Name), Is.EqualTo(new[] { "Gideonkain", "GunGreenEyes" }));
    }
}
