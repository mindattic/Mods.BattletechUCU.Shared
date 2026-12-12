using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using NUnit.Framework;

/// <summary>
/// Proves every Harmony patch in the built mod lands on UCU's code. At game start Harmony matches each patch by
/// type + method name, and injects each Prefix/Postfix parameter by NAME and type (__instance, __result, or the
/// original's parameter names). A mismatch means that patch silently does nothing. These tests read both DLLs
/// (nothing runs) and fail on any mismatch, so after a UCU update they say exactly what broke.
/// Skipped unless the built mod and UCU's Assembly-CSharp.dll are found (see the .csproj for MOD_DLL / UCU_DIR).
/// </summary>
[TestFixture]
public class PatchTargetTests
{
    /// <summary>Skipped (Ignored) unless the built mod and UCU's Assembly-CSharp.dll are found.</summary>
    [SetUp]
    public void NeedsGameFiles()
    {
        string missing = GameFiles.Missing;
        if (missing != null) Assert.Ignore(missing);
    }

    static readonly Lazy<(ModuleDefinition mod, ModuleDefinition game)> Modules = new Lazy<(ModuleDefinition, ModuleDefinition)>(() =>
        (ModuleDefinition.ReadModule(GameFiles.ModDll, Reader()), ModuleDefinition.ReadModule(GameFiles.GameDll, Reader())));

    /// <summary>Finds Harmony (for [HarmonyPatch(..., MethodType.Getter)]) and the game's assemblies.</summary>
    static ReaderParameters Reader()
    {
        var resolver = new DefaultAssemblyResolver();
        string managed = Path.GetDirectoryName(GameFiles.GameDll);
        // ModTek's HarmonyX first: the game's own Managed folder carries an old 0Harmony 1.2 without the attribute
        // constructors the mod uses (a getter patch's [HarmonyPatch(typeof(T), "Name", MethodType.Getter)] then reads as bare).
        string modTek = Path.Combine(managed, "..", "..", "Mods", "ModTek", "lib");
        if (Directory.Exists(modTek)) resolver.AddSearchDirectory(modTek);
        resolver.AddSearchDirectory(managed);
        return new ReaderParameters { AssemblyResolver = resolver };
    }

    static ModuleDefinition Mod => Modules.Value.mod;
    static ModuleDefinition Game => Modules.Value.game;

    static IEnumerable<(TypeDefinition patch, TypeDefinition targetType, string methodName)> Patches()
    {
        foreach (TypeDefinition t in Mod.Types.SelectMany(AllTypes))
        {
            CustomAttribute a = t.CustomAttributes.FirstOrDefault(c => c.AttributeType.Name == "HarmonyPatch");
            if (a == null) continue;
            if (a.ConstructorArguments.Count == 0)
            {
                // [HarmonyPatch] + TargetMethod() => AccessTools.Method(AccessTools.TypeByName("Type"), "Method"): a Unity type reached by name.
                MethodDefinition target = t.Methods.SingleOrDefault(m => m.Name == "TargetMethod");
                if (target == null) { yield return (t, null, null); continue; } // reported as "target type not in UCU", never thrown
                string[] names = target.Body.Instructions.Where(i => i.OpCode == OpCodes.Ldstr).Select(i => (string)i.Operand).ToArray();
                yield return (t, names.Length == 2 ? Game.GetType(names[0]) : null, names.Length == 2 ? names[1] : null);
                continue;
            }
            var typeRef = (TypeReference)a.ConstructorArguments[0].Value;
            string method = a.ConstructorArguments.Count > 1 ? (string)a.ConstructorArguments[1].Value : null;
            // [HarmonyPatch(typeof(T), "Name", MethodType.Getter)] patches the property's getter, get_Name (MethodType.Getter = 1).
            if (method != null && a.ConstructorArguments.Count > 2 && a.ConstructorArguments[2].Type.Name == "MethodType")
            {
                int kind = Convert.ToInt32(a.ConstructorArguments[2].Value);
                if (kind == 1) method = "get_" + method; else if (kind == 2) method = "set_" + method;
            }
            yield return (t, Game.GetType(typeRef.FullName), method);
        }
    }

    static IEnumerable<TypeDefinition> AllTypes(TypeDefinition t) => new[] { t }.Concat(t.NestedTypes.SelectMany(AllTypes));

    static string Plain(TypeReference t) => (t is ByReferenceType b ? b.ElementType : t).FullName;

    /// <summary>The UCU methods a patch can mean: those with its name, narrowed to the overload when the attribute names its
    /// argument types ([HarmonyPatch(typeof(T), "Name", new[] { typeof(string), typeof(string) })]).</summary>
    static List<MethodDefinition> Targets(TypeDefinition patch, TypeDefinition type, string method)
    {
        var found = type.Methods.Where(m => m.Name == method).ToList();
        CustomAttribute a = patch.CustomAttributes.FirstOrDefault(c => c.AttributeType.Name == "HarmonyPatch");
        var args = a?.ConstructorArguments.FirstOrDefault(c => c.Type is ArrayType at && at.ElementType.Name == "Type");
        if (args?.Value is CustomAttributeArgument[] list)
        {
            string[] wanted = list.Select(x => ((TypeReference)x.Value).FullName).ToArray();
            found = found.Where(m => m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(wanted)).ToList();
        }
        return found;
    }

    [Test]
    public void TheModHasTheExpectedPatches()
    {
        string[] names = Patches().Select(p => p.patch.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.That(names, Is.EqualTo(new[]
        {
            "AnyBattleSaveOpensCoopPatch", "CoopHelpPatch", "BindLoadedLancePatch", "BattleStartPatch",
            "CyclePlayersNamePatch", "CyclePlayersOwnershipPatch", "FixedLanceSplitPatch", "GuestSavePatch",
            "NoWaitOnBattleLoadPatch", "Player2SeatAcceptPatch", "Player2SeatConnectPatch", "Player2SeatRosterPatch",
            "OwnerColorPatch", "ReloadByRolePatch", "SimulatedGuestButtonsPatch",
            "SimulatedGuestHandlePatch", "SimulatedGuestIsConnectedPatch",
            // v1.4: Steam invites, the Cooperative menu, auto-host and auto-accept
            "AnnounceConnectedPatch", "AutoAcceptJoinPatch", "CoopMenuButtonPatch",
            "GuestWaitDonePatch", "GuestWaitRetryPatch", "GuestWaitStartPatch", "InviteTickPatch",
            "HostedBattleIsCoopPatch", "HostedBattleSeatPatch", "SyncReceivePatch", "InviteWhileHostingPatch",
            // v2.4.3-5B: Win Mission pays the maximum; Player 2 watches conversations; no campaign MULTIPLAYER on the main menu
            "MaxRewardsPatch", "GuestConversationClickPatch", "GuestConversationChoicePatch", "MainMenuCampaignMultiplayerPatch", "MainMenuCoopButtonPatch",
            // pilot check-out
            "PilotCheckoutClickPatch", "PilotCheckinSetPatch", "PilotCheckinResetPatch", "PilotCheckinClosePatch", "PilotCheckinReplyPatch",
            "PilotHostConfirmPatch", "PilotHostDismissPatch", "PilotGuestRequestPatch",
            // four players: the team follows the host to another campaign or to Career
            "FollowHostToOtherCampaignPatch",
            // from v6 (merged): crew chats to the guests, notices of what the others changed
            "CrewChatMirrorPatch", "PartnerRequestPatch", "OwnRequestPatch",
            // v2.4.3-5B: UCU's co-op battle-load fixes installed at the main menu (a co-op battle-save load hung)
            "EarlyCoopLoadersPatch",
            // v2.4.3-5B: Player 2 gets every ship screen; one editor per Mech
            "GuestAccessPatch", "MechClaimHeldPatch", "MechClaimLabPatch", "MechClaimGuestRequestPatch", "MechClaimHostActionPatch",
            "MechClaimGuestRefitPatch", "MechClaimGuestRepairPatch", "MechClaimHostRefitPatch", "MechClaimHostRepairPatch",
            "GuestShipRequestRouterPatch", "GuestExpenditurePatch", "GuestExpenditureButtonPatch", "GuestFormAlliancePatch",
            "GuestBreakAlliancePatch", "GuestAllianceButtonsPatch", "GuestHeraldryPatch", "GuestSaveAndQuitPatch", "GuestLoadPatch",
            // v2.4.4-5B: skip intros (UCU's SkipIntro.Enabled, on by default)
            "SkipIntroEnabledPatch",
            // v2.4.5-5B: the host's Esc > Load keeps the party (UCU ended the session first)
            "HostLoadKeepsPartyPatch",
            // v2.4.5-5B: a dropped guest rejoins the same Steam host by itself
            "AutoRejoinPatch",
            // a hosted skirmish is co-op only with SkirmishCoop
            "SkirmishGatePatch",
            // drop in, drop out: every contract is hosted before it starts (CONTINUE into a mission skipped the ship)
            "HostBeforeContractPatch",
            // Skirmish from the ship: never resolved as a contract; its results go back to the ship
            "SkirmishNeverResolvedPatch", "SkirmishBackToShipPatch",
        }.OrderBy(n => n, StringComparer.Ordinal)));
    }

    /// <summary>EarlyCoopLoadersPatch runs UCU's own arm/disarm actions, found through these AppDomain keys; turning
    /// IsCoopCombat on is what would otherwise install them, mid-load.</summary>
    [Test]
    public void UcuCoopLoaderKeysAreUnchanged()
    {
        TypeDefinition gate = Game.GetType("BattleTechPort.CombatSavesRuntimeGate");
        Assert.That(gate, Is.Not.Null, "UCU's CombatSavesRuntimeGate is gone");
        string[] keys = gate.Fields.Where(f => f.HasConstant).Select(f => f.Constant as string).ToArray();
        Assert.That(keys, Does.Contain("BattleTech.UCU.CoopCombat.v1"));
        Assert.That(keys, Does.Contain("BattleTech.UCU.CoopSaveAdapters.Arm.v1"));
        Assert.That(keys, Does.Contain("BattleTech.UCU.CoopSaveAdapters.Disarm.v1"));
        MethodDefinition setter = Game.GetType("BattleTech.Network.Client.NetworkGameInstance").Methods.Single(m => m.Name == "set_IsCoopCombat");
        Assert.That(setter.Body.Instructions.Any(i => i.Operand is MethodReference r && r.Name == "NoteCoopCombat"), Is.True);
    }

    /// <summary>
    /// Storage parts in a build in progress are checked out (owner, 2026-12-10: no PPC taken from under a player): UCU's
    /// Mech Lab claims them with the host on every loadout change (ValidateLoadout -> CMP11SyncClaims -> SetClaim) and
    /// rolls a drop back when another player holds the last one. The mod relies on that; this fails if UCU drops it.
    /// The lance follows the seats' gear through CampaignSetupSlot.mechGuid / pilotGuid (FixedLanceSplitPatch.FollowGear).
    /// </summary>
    [Test]
    public void UcuChecksOutStoragePartsOfABuildInProgress()
    {
        MethodDefinition validate = Game.GetType("BattleTech.UI.MechLabPanel").Methods.Single(m => m.Name == "ValidateLoadout");
        Assert.That(validate.Body.Instructions.Any(i => i.Operand is MethodReference r && r.Name == "CMP11SyncClaims"), Is.True);
        MethodDefinition sync = Game.GetType("BattleTech.UI.MechLabPanel").Methods.Single(m => m.Name == "CMP11SyncClaims");
        Assert.That(sync.Body.Instructions.Any(i => i.Operand is MethodReference r && r.Name == "SetClaim"), Is.True);
        TypeDefinition slot = Game.GetType("BattleTech.Network.CampaignSetupSlot");
        Assert.That(slot.Properties.Select(p => p.Name), Is.SupersetOf(new[] { "slot", "mechGuid", "pilotGuid" }));
    }

    /// <summary>
    /// The guest watches the host's conversations (GuestConversationClickPatch): UCU plays the host's choice on the
    /// guest by clicking the answer itself (DriveReplay sets applyingTape around SGDialogOption.OnClick, which asks
    /// InterceptOptionClick). The patch must let that click through, so it reads both static flags by name.
    /// </summary>
    [Test]
    public void UcuReplaysTheHostsConversationChoiceThroughTheClick()
    {
        TypeDefinition story = Game.GetType("BattleTech.Network.Client.CampaignStoryClient");
        foreach (string flag in new[] { "replaying", "applyingTape" })
            Assert.That(story.Fields.Any(f => f.Name == flag && f.IsStatic && f.FieldType.FullName == "System.Boolean"), Is.True, flag);
        MethodDefinition drive = story.Methods.Single(m => m.Name == "DriveReplay");
        Assert.That(drive.Body.Instructions.Any(i => i.Operand is MethodReference r && r.Name == "OnClick" && r.DeclaringType.Name == "SGDialogOption"), Is.True);
        MethodDefinition click = Game.GetType("BattleTech.UI.SGDialogOption").Methods.Single(m => m.Name == "OnClick");
        Assert.That(click.Body.Instructions.Any(i => i.Operand is MethodReference r && r.Name == "InterceptOptionClick"), Is.True);
    }

    [Test]
    public void EveryPatchTargetExistsOnce()
    {
        var problems = new List<string>();
        foreach (var (patch, type, method) in Patches())
        {
            if (type == null) { problems.Add(patch.Name + ": target type not in UCU"); continue; }
            int n = Targets(patch, type, method).Count;
            if (n != 1) problems.Add(patch.Name + ": " + type.Name + "." + method + " has " + n + " overloads in UCU (expected 1)");
        }
        Assert.That(problems, Is.Empty);
    }

    [Test]
    public void EveryInjectedParameterMatchesByNameAndType()
    {
        var problems = new List<string>();
        int checkedParams = 0;
        foreach (var (patch, type, methodName) in Patches())
        {
            var targets = type == null ? new List<MethodDefinition>() : Targets(patch, type, methodName);
            MethodDefinition target = targets.Count == 1 ? targets[0] : null;
            if (target == null) continue; // reported by EveryPatchTargetExistsOnce
            foreach (MethodDefinition hook in patch.Methods.Where(m => m.Name == "Prefix" || m.Name == "Postfix"))
            {
                if (hook.Name == "Prefix" && hook.ReturnType.FullName != "System.Void" && hook.ReturnType.FullName != "System.Boolean")
                    problems.Add(patch.Name + ".Prefix must return void or bool");
                foreach (ParameterDefinition p in hook.Parameters)
                {
                    checkedParams++;
                    string where = patch.Name + "." + hook.Name + "(" + p.Name + ")";
                    if (p.Name == "__instance")
                    {
                        if (target.IsStatic) problems.Add(where + ": target is static");
                        else if (Plain(p.ParameterType) != type.FullName && Plain(p.ParameterType) != "System.Object") problems.Add(where + ": is " + Plain(p.ParameterType) + ", target is " + type.FullName);
                    }
                    else if (p.Name == "__result")
                    {
                        if (Plain(p.ParameterType) != target.ReturnType.FullName) problems.Add(where + ": is " + Plain(p.ParameterType) + ", target returns " + target.ReturnType.FullName);
                    }
                    else
                    {
                        ParameterDefinition orig = target.Parameters.SingleOrDefault(o => o.Name == p.Name);
                        if (orig == null) problems.Add(where + ": " + type.Name + "." + methodName + " has no parameter named " + p.Name + " (has: " + string.Join(", ", target.Parameters.Select(o => o.Name)) + ")");
                        else if (Plain(p.ParameterType) != Plain(orig.ParameterType) && Plain(p.ParameterType) != "System.Object") problems.Add(where + ": is " + Plain(p.ParameterType) + ", original is " + Plain(orig.ParameterType));
                    }
                }
            }
        }
        Assert.That(problems, Is.Empty);
        Assert.That(checkedParams >= 10, Is.True, "only " + checkedParams + " parameters checked");
    }

    /// <summary>Private UCU fields read through AccessTools.FieldRefAccess&lt;T, F&gt;("name") and methods through AccessTools.Method(typeof(T), "name").</summary>
    [Test]
    public void EveryPrivateFieldAndMethodLookedUpByNameExists()
    {
        var problems = new List<string>();
        int found = 0;
        foreach (MethodDefinition m in Mod.Types.SelectMany(AllTypes).SelectMany(t => t.Methods).Where(m => m.HasBody))
        {
            var ins = m.Body.Instructions;
            for (int i = 0; i < ins.Count; i++)
            {
                if (ins[i].OpCode != OpCodes.Call || !(ins[i].Operand is MethodReference called) || called.DeclaringType.Name != "AccessTools") continue;
                if (called.Name == "FieldRefAccess" && called is GenericInstanceMethod g && i > 0 && ins[i - 1].Operand is string field)
                {
                    found++;
                    TypeDefinition owner = Game.GetType(g.GenericArguments[0].FullName);
                    FieldDefinition f = owner?.Fields.SingleOrDefault(x => x.Name == field);
                    if (f == null) problems.Add(m.DeclaringType.Name + ": field " + g.GenericArguments[0].Name + "." + field + " not in UCU");
                    else if (f.FieldType.FullName != g.GenericArguments[1].FullName) problems.Add(m.DeclaringType.Name + ": field " + field + " is " + f.FieldType.FullName + ", mod expects " + g.GenericArguments[1].FullName);
                }
                else if (called.Name == "Method" && Back<string>(ins, i, 4) is string method && Back<TypeReference>(ins, i, 6) is TypeReference tr)
                {
                    found++;
                    TypeDefinition owner = Game.GetType(tr.FullName);
                    if (owner == null || owner.Methods.Count(x => x.Name == method) != 1) problems.Add(m.DeclaringType.Name + ": method " + tr.Name + "." + method + " not found once in UCU");
                }
            }
        }
        Assert.That(problems, Is.Empty);
        Assert.That(found >= 5, Is.True, "only " + found + " name lookups found; the IL scan may be broken");
    }

    /// <summary>The nearest ldstr/ldtoken operand of type T in the few instructions before a call (optional args push ldnull after the name).</summary>
    static T Back<T>(Mono.Collections.Generic.Collection<Instruction> ins, int i, int max) where T : class
    {
        for (int k = i - 1; k >= 0 && k >= i - max; k--) if (ins[k].Operand is T t) return t;
        return null;
    }

    /// <summary>UCU's own behaviour the any-battle-save patches rely on.</summary>
    [Test]
    public void UcuRejoinMachineryTheModReliesOnExists()
    {
        TypeDefinition host = Game.GetType("BattleTech.Network.Server.CampaignSessionHost");
        // A rejoining player gets their launch slots back between activations, and the battle is sent to them.
        Assert.That((host.Methods).Count(m => m.Name == "RestoreRejoinSlots"), Is.EqualTo(1));
        Assert.That((host.Methods).Count(m => m.Name == "QueueRejoin"), Is.EqualTo(1));
        // TryResumeFromSave reads the co-op record the mod writes; ApplyReload turns it into the session.
        MethodDefinition resume = host.Methods.Single(m => m.Name == "TryResumeFromSave");
        Assert.That((resume.Body.Instructions).Any(i => i.Operand is MethodReference r && r.Name == "Load" && r.DeclaringType.Name == "CampaignCoopRecord"), Is.True);
        // The game calls TryResumeFromSave whenever a battle save loads.
        TypeDefinition gi = Game.GetType("BattleTech.GameInstance");
        MethodDefinition launch = gi.Methods.Single(m => m.Name == "LaunchContractFromSave");
        Assert.That((launch.Body.Instructions).Any(i => i.Operand is MethodReference r && r.Name == "TryResumeFromSave"), Is.True);
        // The co-op map the mod edits.
        TypeDefinition map = Game.GetType("BattleTech.Network.CoopUnitMap");
        foreach (string m in new[] { "BindSlot", "ReassignOwner", "get_SlotOwners", "get_GuidBySlot", "get_OwnersByUnitGuid", "get_LocalPlayerId" }) Assert.That((map.Methods).Count(x => x.Name == m), Is.EqualTo(1));
        // F5-F8 send the changed map the way UCU sends it to a rejoining player; the guest's game adopts any such map.
        Assert.That((host.Methods).Count(m => m.Name == "SendRejoinCoopState" && m.Parameters.Count == 2), Is.EqualTo(1));
        Assert.That((host.Methods).Count(m => m.Name == "RecordLaunchSlots" && m.IsPublic), Is.EqualTo(1));
        // F12 does what the game's own debug "complete all contract objectives" does.
        TypeDefinition objective = Game.GetType("BattleTech.Framework.ContractObjectiveGameLogic");
        Assert.That((objective.Methods).Count(m => m.Name == "SucceedObjective" && m.IsPublic && m.Parameters.Count == 0), Is.EqualTo(1));
        TypeDefinition debugHud = Game.GetType("BattleTech.UI.CombatDebugHUD");
        MethodDefinition debugWin = debugHud.Methods.Single(m => m.Name == "DEBUG_CompleteAllContractObjectives");
        Assert.That((debugWin.Body.Instructions).Any(i => i.Operand is MethodReference r && r.Name == "SucceedObjective"), Is.True);
        // The co-op help uses the game's own popup.
        TypeDefinition popup = Game.GetType("BattleTech.UI.GenericPopupBuilder");
        Assert.That((popup.Methods).Any(m => m.Name == "Create" && m.IsStatic && m.Parameters.Count == 2 && m.Parameters[0].ParameterType.FullName == "System.String"), Is.True);
        Assert.That((Game.GetType("BattleTech.Network.Client.CampaignSessionClient").Methods).Any(m => m.Name == "NameOfPlayer" && m.IsStatic && m.IsPublic), Is.True);
        // Portrait borders are coloured through CombatHUDPortrait.Frame.
        Assert.That((Game.GetType("BattleTech.UI.CombatHUDPortrait").Fields).Count(f => f.Name == "Frame"), Is.EqualTo(1));
    }

    [Test]
    public void ModTekEntryPointExists()
    {
        string json = File.ReadAllText(Path.Combine(GameFiles.RepoRoot, "mod.json"));
        string entry = System.Text.RegularExpressions.Regex.Match(json, "\"DLLEntryPoint\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
        int dot = entry.LastIndexOf('.');
        TypeDefinition t = Mod.GetType(entry.Substring(0, dot));
        MethodDefinition init = t?.Methods.SingleOrDefault(m => m.Name == entry.Substring(dot + 1));
        Assert.That(init, Is.Not.Null);
        Assert.That(init.IsPublic && init.IsStatic, Is.True);
        Assert.That(init.Parameters.Select(p => p.ParameterType.FullName), Is.EqualTo(new[] { "System.String", "System.String" }));
    }
}
