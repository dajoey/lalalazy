using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;

namespace LazyHunt.Ipc;

/// <summary>Lifestream (NightmareXIV) IPC: world visits, instance changes, aetheryte teleports. Names checked against 2.6.0.13.</summary>
internal sealed class LifestreamIpc
{
    private readonly ICallGateSubscriber<bool> _isBusy;
    private readonly ICallGateSubscriber<object> _abort;
    private readonly ICallGateSubscriber<uint, bool> _changeWorldById;
    private readonly ICallGateSubscriber<bool> _canChangeInstance;
    private readonly ICallGateSubscriber<int> _instanceCount;
    private readonly ICallGateSubscriber<int> _currentInstance;
    private readonly ICallGateSubscriber<int, object> _changeInstance;
    private readonly ICallGateSubscriber<uint, byte, bool> _teleport;
    private readonly ICallGateSubscriber<bool> _teleportToHome;

    public LifestreamIpc(IDalamudPluginInterface pi)
    {
        _isBusy = pi.GetIpcSubscriber<bool>("Lifestream.IsBusy");
        _abort = pi.GetIpcSubscriber<object>("Lifestream.Abort");
        _changeWorldById = pi.GetIpcSubscriber<uint, bool>("Lifestream.ChangeWorldById");
        _canChangeInstance = pi.GetIpcSubscriber<bool>("Lifestream.CanChangeInstance");
        _instanceCount = pi.GetIpcSubscriber<int>("Lifestream.GetNumberOfInstances");
        _currentInstance = pi.GetIpcSubscriber<int>("Lifestream.GetCurrentInstance");
        _changeInstance = pi.GetIpcSubscriber<int, object>("Lifestream.ChangeInstance");
        _teleport = pi.GetIpcSubscriber<uint, byte, bool>("Lifestream.Teleport");
        _teleportToHome = pi.GetIpcSubscriber<bool>("Lifestream.TeleportToHome");
    }

    public bool Available
    {
        get
        {
            try { return _isBusy.HasFunction; }
            catch { return false; }
        }
    }

    public bool IsBusy() => _isBusy.InvokeFunc();
    public void Abort() => _abort.InvokeAction();
    public bool ChangeWorld(uint worldId) => _changeWorldById.InvokeFunc(worldId);
    public bool CanChangeInstance() => _canChangeInstance.InvokeFunc();
    public int InstanceCount() => _instanceCount.InvokeFunc();
    public int CurrentInstance() => _currentInstance.InvokeFunc();
    public void ChangeInstance(int number) => _changeInstance.InvokeAction(number);
    public bool Teleport(uint aetheryteId) => _teleport.InvokeFunc(aetheryteId, 0);

    /// <summary>Lifestream's house teleport (/li home). Returns false when Lifestream refuses it.</summary>
    public bool TeleportToHome() => _teleportToHome.InvokeFunc();
}
