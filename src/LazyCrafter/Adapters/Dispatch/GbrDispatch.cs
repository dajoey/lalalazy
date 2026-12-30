using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using LazyCrafter.Core;

namespace LazyCrafter.Adapters.Dispatch;

/// <summary>
/// Hands a gather list to GatherBuddyReborn (Plan §Phase 5 task 2, Scope §3.4 "Gather").
/// <para>
/// Two ways in. A GBR with the automation IPC (checked on 7.5.8.38 and 7.5.8.39) gets a run through <see cref="GbrGatherIpc"/>: a
/// temporary list GBR deletes itself, the player's other lists off meanwhile, and per-item progress. An older GBR gets
/// the reflection hand-off below, whose list LazyCrafter deletes when the gather ends.
/// </para>
/// <para>
/// The crafting IPC is NOT used (decision 2026-12-09, review round 1 on the 0.1.7.17 re-pin): GBR's reshaped
/// crafting IPC (proposed as PR #662, folded upstream in #692, merge 0cd89a4e) adds its gather list with
/// <c>AutoGatherList.Enabled = false</c> and marks it <c>CreatedByCraftingIpc</c>, and the auto-gather list manager
/// only drives enabled lists — an IPC-created list would park every dispatch in the gather wait with auto-gather
/// running and nothing to gather. LazyCrafter also has no way to enable an IPC-owned list over the IPC surface
/// (there is no enable channel, and the IPC refuses lists it does not own). The pinned reflection hand-off
/// therefore creates the list itself, flips <c>Enabled</c>, and starts auto-gather.
/// </para>
/// <para>
/// The reflection hand-off into the loaded plugin:
/// <c>GatherBuddy.Crafting.CraftingGatherBridge.CreatePersistentGatherList(string, Dictionary&lt;uint,int&gt;)</c>
/// (public static; builds an <c>AutoGatherList</c> named <paramref name="listName"/>, <c>Enabled = false</c>, resolves each
/// id through <c>GameData.Gatherables</c> then <c>Fishes</c>, adds it via <c>AutoGatherListsManager.AddList</c>).
/// The list is then found through <c>GatherBuddy.AutoGatherListsManager</c> (internal instance field) → <c>.Lists</c>, its
/// <c>Enabled</c> flipped on, <c>SetActiveItems()</c> + <c>Save()</c> called, and auto-gather started with the public IPC
/// <c>GatherBuddyReborn.SetAutoGatherEnabled(true)</c>. Any earlier list of the same name is deleted first
/// (<c>DeleteList</c>) so re-dispatching does not stack quantities.
/// </para>
/// Member names pinned in <see cref="Pin"/> against GBR 7.5.0 source (github FFXIV-CombatReborn/GatherBuddyReborn @ 4d16b9d,
/// 2026-07-29); the installed client build (7.5.8.13) re-verified with GuardProbe (2026-12-09). The #692 tree changes none
/// of the pinned member names — it adds <c>CreatedByCraftingIpc</c> to <c>AutoGatherList</c> and refactors the bridge body.
/// </summary>
public sealed class GbrDispatch
{
    public const string InternalName = "GatherBuddyReborn";
    public const string ListName = "LazyCrafter";

    private const string Bridge = "GatherBuddy.Crafting.CraftingGatherBridge";
    private const string PluginType = "";                                    // the plugin instance type (GatherBuddy.GatherBuddy)
    internal const string ListsManager = "GatherBuddy.AutoGather.Lists.AutoGatherListsManager";
    private const string GatherList = "GatherBuddy.AutoGather.Lists.AutoGatherList";

    public static readonly ReflectionGuard.Pin Pin = new(
        InternalName,
        MinVersion: new Version(7, 5, 0),
        MaxVerified: new Version(7, 6, 0),
        VerifiedAgainst: "GBR 7.5.0 source (4d16b9d, 2026-07-29); installed 7.5.5, re-verified 7.5.8.13 (2026-12-09)",
        Members:
        [
            new(Bridge, "CreatePersistentGatherList", ReflectionGuard.MemberKind.StaticMethod, [typeof(string), typeof(Dictionary<uint, int>)]),
            new(PluginType, "AutoGatherListsManager", ReflectionGuard.MemberKind.Field),
            new(ListsManager, "Lists", ReflectionGuard.MemberKind.Property),
            new(ListsManager, "DeleteList", ReflectionGuard.MemberKind.Method),
            new(ListsManager, "SetActiveItems", ReflectionGuard.MemberKind.Method),
            new(ListsManager, "Save", ReflectionGuard.MemberKind.Method),
            new(GatherList, "Name", ReflectionGuard.MemberKind.Property),
            new(GatherList, "Enabled", ReflectionGuard.MemberKind.Property),
            new(GatherList, "Items", ReflectionGuard.MemberKind.Property),
        ]);

    private readonly ReflectionGuard _guard;
    private readonly IChatGui _chat;
    private readonly IPluginLog _log;
    private readonly ICallGateSubscriber<bool, object> _setEnabled;
    private readonly ICallGateSubscriber<bool> _isEnabled;
    private readonly ICallGateSubscriber<string> _statusText;
    private readonly ICallGateSubscriber<bool> _isWaiting;
    private readonly GbrGatherIpc _ipc;

    /// <summary>The automation-IPC run in progress; <c>null</c> when none, or when the reflection hand-off was used.</summary>
    private string? _runId;
    private bool _reflectionRun;
    private bool _legacyListsCleaned;

    /// <summary>What a gather looks like right now. <paramref name="Items"/> is empty when GBR has no per-item report.</summary>
    public sealed record Progress(bool Running, bool Waiting, string StatusText, IReadOnlyList<GbrGatherRun.Item> Items);

    /// <summary>Items of the last hand-off GBR would not take, with its reason.</summary>
    public IReadOnlyList<GbrGatherRun.Rejection> Rejected { get; private set; } = [];

    /// <summary>Why the last hand-off was refused; <c>null</c> when it was not, or when only the reflection guard said so in chat.</summary>
    public string? Refusal { get; private set; }

    public GbrDispatch(IDalamudPluginInterface pi, ReflectionGuard guard, IChatGui chat, IPluginLog log)
    {
        _guard = guard;
        _chat = chat;
        _log = log;
        _setEnabled = pi.GetIpcSubscriber<bool, object>($"{InternalName}.SetAutoGatherEnabled");
        _isEnabled = pi.GetIpcSubscriber<bool>($"{InternalName}.IsAutoGatherEnabled");
        _statusText = pi.GetIpcSubscriber<string>($"{InternalName}.GetAutoGatherStatusText");
        _isWaiting = pi.GetIpcSubscriber<bool>($"{InternalName}.IsAutoGatherWaiting");
        _ipc = new GbrGatherIpc(pi, log);
    }

    public bool Installed => _guard.InstalledVersion(InternalName, out var loaded) is not null && loaded;

    /// <summary>Auto-gather running (IPC). <c>false</c> when GBR is absent or the call fails.</summary>
    private bool IsAutoGatherEnabled()
    {
        try { return _isEnabled.InvokeFunc(); }
        catch (Exception ex) { _log.Debug("GatherBuddyReborn.IsAutoGatherEnabled unavailable: {Msg}", ex.Message); return false; }
    }

    private string StatusText()
    {
        try { return _statusText.InvokeFunc(); }
        catch { return ""; }
    }

    private bool IsWaiting()
    {
        try { return _isWaiting.InvokeFunc(); }
        catch { return false; }
    }

    /// <summary>
    /// Have GBR gather <paramref name="materials"/> (itemId → total to hold). Must run on the framework thread (GBR
    /// mutates its list manager unguarded). Returns the number of items GBR accepted, or -1 after a refused hand-off
    /// (already reported to chat). Follow with <see cref="Poll"/>, and <see cref="End"/> once it stops running.
    /// </summary>
    public int Dispatch(Dictionary<uint, int> materials, Func<uint, string> itemName)
    {
        Rejected = [];
        Refusal = null;
        if (materials.Count == 0) return 0;
        Stop();   // a run left over from an interrupted dispatch would make GBR refuse this one as busy
        // `/lcraft guard` simulates an unsupported GBR, which is the reflection guard's refusal to give.
        return !_guard.Overrides.ContainsKey(InternalName) && _ipc.Supported()
            ? DispatchViaIpc(materials, itemName)
            : DispatchViaReflection(materials, itemName);
    }

    /// <summary>The hand-off through GBR's automation IPC.</summary>
    private int DispatchViaIpc(Dictionary<uint, int> materials, Func<uint, string> itemName)
    {
        var start = _ipc.Start(materials);
        if (start.RunId is null) return Refuse(start.Error ?? "no reason given");
        _runId = start.RunId;
        Rejected = start.Rejected;
        if (!_legacyListsCleaned)
        {
            _legacyListsCleaned = true;
            RemoveOwnLists();   // the list an earlier reflection hand-off left behind
        }
        var count = materials.Count - Rejected.Count;
        var skipped = Rejected.Count == 0 ? "" : $" Not gatherable, skipped: {string.Join(", ", Rejected.Select(r => itemName(r.ItemId)))}.";
        _chat.Print($"[LazyCrafter] GBR: gathering {count} item{(count == 1 ? "" : "s")}.{skipped}");
        return count;
    }

    /// <summary>The state of the gather started by <see cref="Dispatch"/>.</summary>
    public Progress Poll()
    {
        if (_runId is { } id && _ipc.Status() is { } s)
            return new Progress(s.Active && s.RunId == id, s.Waiting, s.StatusText, s.Items);
        return new Progress(IsAutoGatherEnabled(), IsWaiting(), StatusText(), []);
    }

    /// <summary>
    /// Close a gather that stopped running. Returns GBR's own account of it, or <c>null</c> when it has none (reflection
    /// hand-off, or GBR was reloaded). The reflection hand-off's list is deleted here; GBR deletes an IPC run's list itself.
    /// </summary>
    public GbrGatherRun.Result? End()
    {
        var result = _runId is { } id ? _ipc.Result(id) : null;
        if (_reflectionRun) RemoveOwnLists();
        _runId = null;
        _reflectionRun = false;
        return result;
    }

    /// <summary>Stop the gather LazyCrafter started and remove its list. Does nothing when there is none.</summary>
    public void Stop()
    {
        if (_runId is { } id) _ipc.Stop(id);
        if (_reflectionRun)
        {
            try { _setEnabled.InvokeAction(false); }
            catch (Exception ex) { _log.Debug("GatherBuddyReborn.SetAutoGatherEnabled(false) failed: {Msg}", ex.Message); }
            RemoveOwnLists();
        }
        _runId = null;
        _reflectionRun = false;
    }

    /// <summary>Stop on plugin unload. Only an IPC run: nothing could pick it up again, and it would block the next dispatch as busy.</summary>
    public void StopOrphan()
    {
        if (_runId is not null) Stop();
    }

    /// <summary>Delete every "LazyCrafter" list from GBR. Quiet: a GBR that cannot be reached is only logged.</summary>
    private void RemoveOwnLists()
    {
        try
        {
            if (_guard.Require(Pin, "GBR list cleanup", quiet: true) is not { } r) return;
            if (r.Field(ReflectionGuard.Key(PluginType, "AutoGatherListsManager")).GetValue(r.Plugin) is not { } manager) return;
            RemoveOwnLists(r, manager);
        }
        catch (Exception ex) { _log.Warning(ex, "GBR: could not remove the '{Name}' gather list", ListName); }
    }

    private void RemoveOwnLists(ReflectionGuard.Resolved r, object manager)
    {
        var deleteList = r.Method(ReflectionGuard.Key(ListsManager, "DeleteList"));
        foreach (var old in FindLists(manager, r.Property(ReflectionGuard.Key(ListsManager, "Lists")), r.Property(ReflectionGuard.Key(GatherList, "Name"))).ToList())
        {
            deleteList.Invoke(manager, [old]);   // saves GBR's lists and refreshes the active items itself
            _log.Information("GBR: deleted previous '{Name}' gather list", ListName);
        }
    }

    /// <summary>The hand-off into the loaded plugin, for a GBR without the automation IPC. See the class docstring.</summary>
    private int DispatchViaReflection(Dictionary<uint, int> materials, Func<uint, string> itemName)
    {
        var r = _guard.Require(Pin, "GBR gather");
        if (r is null) return -1;

        try
        {
            var manager = r.Field(ReflectionGuard.Key(PluginType, "AutoGatherListsManager")).GetValue(r.Plugin);
            if (manager is null) return Refuse("GBR's AutoGatherListsManager is null (plugin still loading?)");

            var listsProp = r.Property(ReflectionGuard.Key(ListsManager, "Lists"));
            var nameProp = r.Property(ReflectionGuard.Key(GatherList, "Name"));
            var enabledProp = r.Property(ReflectionGuard.Key(GatherList, "Enabled"));
            var itemsProp = r.Property(ReflectionGuard.Key(GatherList, "Items"));
            var deleteList = r.Method(ReflectionGuard.Key(ListsManager, "DeleteList"));
            var setActive = r.Method(ReflectionGuard.Key(ListsManager, "SetActiveItems"));
            var save = r.Method(ReflectionGuard.Key(ListsManager, "Save"));

            // Remove any previous LazyCrafter list so quantities do not stack across dispatches.
            RemoveOwnLists(r, manager);

            r.Method(ReflectionGuard.Key(Bridge, "CreatePersistentGatherList")).Invoke(null, [ListName, materials]);

            var created = FindLists(manager, listsProp, nameProp).FirstOrDefault();
            if (created is null)
            {
                // CreatePersistentGatherList logs and returns silently when none of the ids are gatherable.
                return Refuse($"GBR did not create the list - none of {string.Join(", ", materials.Keys.Take(5).Select(itemName))} is in its gatherable/fish tables");
            }

            var count = itemsProp.GetValue(created) is System.Collections.ICollection col ? col.Count : 0;
            try
            {
                enabledProp.SetValue(created, true);
                // SetActiveArgs already IS the parameter array. 0.1.0.0-0.1.3.0 wrapped it in a second array
                // (`[SetActiveArgs(setActive)]`), so SetActiveItems(bool) received one object[] and MethodBase.Invoke threw
                // "Object of type 'System.Object[]' cannot be converted to type 'System.Boolean'" - the first in-game GBR
                // hand-off (2026-09-04) died here. GuardProbe now checks this argument shape against the installed DLL.
                setActive.Invoke(manager, SetActiveArgs(setActive));
                save.Invoke(manager, null);
            }
            catch
            {
                // Do not leave a half-configured "LazyCrafter" list behind for GBR's own save to persist.
                try { deleteList.Invoke(manager, [created]); save.Invoke(manager, null); }
                catch (Exception cleanup) { _log.Warning(cleanup, "GBR: could not remove the half-created '{Name}' list", ListName); }
                throw;
            }

            var skipped = materials.Count - count;
            _log.Information("GBR: gather list '{Name}' with {Count} item(s){Skipped}", ListName, count, skipped > 0 ? $" ({skipped} not gatherable, skipped)" : "");

            _setEnabled.InvokeAction(true);
            _reflectionRun = true;
            _chat.Print($"[LazyCrafter] GBR: gather list '{ListName}' ({count} item{(count == 1 ? "" : "s")}{(skipped > 0 ? $", {skipped} skipped" : "")}) enabled and auto-gather started.");
            return count;
        }
        catch (Exception ex)
        {
            _log.Error(ex, "GBR dispatch failed");
            return Refuse($"{ex.GetType().Name}: {ex.InnerException?.Message ?? ex.Message}");
        }
    }

    internal static object?[] SetActiveArgs(System.Reflection.MethodInfo setActive)
    {
        // SetActiveItems(bool removeCompletedItems = false) - pass the default explicitly; Invoke does not fill optionals.
        var ps = setActive.GetParameters();
        return ps.Length == 0 ? [] : ps.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
    }

    private static IEnumerable<object> FindLists(object manager, System.Reflection.PropertyInfo listsProp, System.Reflection.PropertyInfo nameProp)
    {
        if (listsProp.GetValue(manager) is not System.Collections.IEnumerable lists) yield break;
        foreach (var l in lists)
            if (l is not null && nameProp.GetValue(l) is string n && n == ListName)
                yield return l;
    }

    private int Refuse(string why)
    {
        Refusal = why.TrimEnd('.', ' ');
        var line = $"[LazyCrafter] GBR gather hand-off refused: {why}";
        _log.Error("{Line}", line);
        _chat.PrintError(line);
        return -1;
    }
}
