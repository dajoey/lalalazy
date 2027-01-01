using Dalamud.Plugin.Ipc;
using ECommons.EzIpcManager;

namespace LazyFateAutomation.Helpers.IPC;

#nullable disable
#pragma warning disable CS8632
[Ipc(Ipc.BossMod)]
public class BossModIPC : BaseIPC {
    public override string Name => "BossMod";
    public override string Repo => Veyn;
    public override bool IsLoaded => Svc.PluginInterface.InstalledPlugins.Any(p => (p.InternalName == "BossMod" || p.InternalName == "BossModReborn") && p.IsLoaded);
    public BossModIPC() => EzIPC.Init(this, Name);

    /// <remarks> string name </remarks>
    [EzIPC("Presets.%m", true)] public readonly Func<string, string?> Get;

    /// <remarks> string presetSerialized, bool overwrite </remarks>
    [EzIPC("Presets.%m", true)] public readonly Func<string, bool, bool> Create;

    /// <remarks> string name </remarks>
    [EzIPC("Presets.%m", true)] public readonly Func<string, bool> Delete;

    [EzIPC("Presets.%m", true)] public readonly Func<string> GetActive;

    /// <remarks> string name </remarks>
    [EzIPC("Presets.%m", true)] public readonly Func<string, bool> SetActive;
    [EzIPC("Presets.%m", true)] public readonly Func<bool> ClearActive;
    [EzIPC("Presets.%m", true)] public readonly Func<bool> GetForceDisabled;
    [EzIPC("Presets.%m", true)] public readonly Func<bool> SetForceDisabled;
    [EzIPC("Presets.%m", true)] public readonly Func<List<string>> GetActiveList;
    [EzIPC("Presets.%m", true)] public readonly Func<List<string>, bool> SetActiveList;

    /// <remarks> string presetName, string moduleTypeName, string trackName, string value </remarks>
    [EzIPC("Presets.%m", true)] public readonly Func<string, string, string, string, bool> AddTransientStrategy;

    /// <remarks> string presetName, string moduleTypeName, string trackName, string value, int oid </remarks>
    [EzIPC("Presets.%m", true)] public readonly Func<string, string, string, string, int, bool> AddTransientStrategyTargetEnemyOID;

    /// <remarks> string presetName, string moduleTypeName, string trackName </remarks>
    [EzIPC("Presets.%m", true)] public readonly Func<string, string, string, bool> ClearTransientStrategy;

    /// <remarks> string presetName, string moduleTypeName </remarks>
    [EzIPC("Presets.%m", true)] public readonly Func<string, string, bool> ClearTransientModuleStrategies;

    /// <remarks> string presetName </remarks>
    [EzIPC("Presets.%m", true)] public readonly Func<string, bool> ClearTransientPresetStrategies;

    // BMR IPCV2 (7.5.8.40+) subscribers (lazy, checked via HasFunction so missing endpoints never throw).
    private ICallGateSubscriber<(int, int)>? _v2ApiVersion;
    private ICallGateSubscriber<string>? _legacyGetActiveSub;
    private ICallGateSubscriber<string?, string?, string?, bool>? _v2SetTemporary;
    private ICallGateSubscriber<string?, int>? _v2ClearTemporary;
    private ICallGateSubscriber<bool>? _v2AiIsEnabled;
    private ICallGateSubscriber<bool, bool>? _v2AiSetEnabled;

    public bool HasRebornV2 {
        get {
            _v2ApiVersion ??= Svc.PluginInterface.GetIpcSubscriber<(int, int)>("BossModReborn.ApiVersion");
            return _v2ApiVersion.HasFunction;
        }
    }

    public bool HasLegacyPresets {
        get {
            _legacyGetActiveSub ??= Svc.PluginInterface.GetIpcSubscriber<string>("BossMod.Presets.GetActive");
            return _legacyGetActiveSub.HasFunction;
        }
    }

    internal BossModControlMode Mode => FateBossModV2.SelectMode(HasRebornV2, HasLegacyPresets);

    public bool SetTemporaryConfig(string owner, string path, string value) {
        _v2SetTemporary ??= Svc.PluginInterface.GetIpcSubscriber<string?, string?, string?, bool>("BossModReborn.Config.SetTemporary");
        return _v2SetTemporary.HasFunction && _v2SetTemporary.InvokeFunc(owner, path, value);
    }

    public int ClearTemporaryConfig(string owner) {
        _v2ClearTemporary ??= Svc.PluginInterface.GetIpcSubscriber<string?, int>("BossModReborn.Config.ClearTemporary");
        return _v2ClearTemporary.HasFunction ? _v2ClearTemporary.InvokeFunc(owner) : 0;
    }

    public bool AiIsEnabled() {
        _v2AiIsEnabled ??= Svc.PluginInterface.GetIpcSubscriber<bool>("BossModReborn.AI.IsEnabled");
        return _v2AiIsEnabled.HasFunction && _v2AiIsEnabled.InvokeFunc();
    }

    public bool AiSetEnabled(bool enabled) {
        _v2AiSetEnabled ??= Svc.PluginInterface.GetIpcSubscriber<bool, bool>("BossModReborn.AI.SetEnabled");
        return _v2AiSetEnabled.HasFunction && _v2AiSetEnabled.InvokeFunc(enabled);
    }

    public class Modules {
        public const string AutoFarm = "BossMod.Autorotation.MiscAI.AutoFarm";
    }
}
