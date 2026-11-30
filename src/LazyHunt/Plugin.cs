using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Lalalazy.Changelog;
using Lalalazy.Hub;

namespace LazyHunt;

public sealed class Plugin : IDalamudPlugin
{
    public string Name => "LazyHunt";

    [PluginService] internal static IDalamudPluginInterface Pi { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IPlayerState PlayerState { get; private set; } = null!;
    [PluginService] internal static IObjectTable Objects { get; private set; } = null!;
    [PluginService] internal static ITargetManager Targets { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IDataManager Data { get; private set; } = null!;
    [PluginService] internal static IDtrBar DtrBar { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/lazyhunt";

    public Configuration Config { get; }

    internal HuntService Service { get; }

    private readonly WindowSystem _windows = new("LazyHunt");
    private readonly HuntWindow _window;
    private readonly ChangelogGate _changelog;
    private readonly HuntDtr _dtr;
    private readonly LalaHubProvider? _hub;

    public Plugin(IDalamudPluginInterface pi)
    {
        pi.Inject(this);

        // Read BEFORE anything saves the config: tells the changelog gate "update" from "fresh install".
        var existingInstall = pi.ConfigFile.Exists;
        Config = pi.GetPluginConfig() as Configuration ?? new Configuration();

        Service = new HuntService(this);
        _window = new HuntWindow(this);
        _windows.AddWindow(_window);

        // Shared "What's new" popup (repo standing rule): shows this plugin's CHANGELOG once after an update.
        _changelog = new ChangelogGate(new ChangelogGate.Options
        {
            PluginAssembly = typeof(Plugin).Assembly,
            DisplayName = "LazyHunt",
            ChangelogPath = "src/LazyHunt/CHANGELOG.md",
            Framework = Framework,
            ClientState = ClientState,
            Condition = Condition,
            Log = Log,
            Windows = _windows,
            ExistingInstall = existingInstall,
            SeenStore = new DelegateSeenStore(
                () => Config.LastSeenChangelogVersion,
                v => { Config.LastSeenChangelogVersion = v; SaveConfig(); }),
        });

        Pi.UiBuilder.Draw += _windows.Draw;
        Pi.UiBuilder.OpenConfigUi += OpenWindow;
        Pi.UiBuilder.OpenMainUi += OpenWindow;

        _dtr = new HuntDtr(Service);
        Framework.Update += OnFrameworkUpdate;
        ClientState.Logout += OnLogout;

        Commands.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open the LazyHunt window. /lazyhunt on|off starts or stops the hunt. /lazyhunt changelog shows what's new.",
        });

        // Quick controls for the lalalazy hub window. Last on purpose: Dalamud never calls Dispose on a constructor
        // that threw, so a half-built plugin must not leave its endpoints registered. Never throws.
        _hub = LalaHubProvider.TryCreate(pi, Log, "LazyHunt", typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "", ep => HubAdapter.Declare(ep, this));
    }

    public void SaveConfig() => Pi.SavePluginConfig(Config);

    private void OpenWindow() => _window.IsOpen = true;

    private void OnLogout(int type, int code) => Service.Stop("Stopped: logged out.");

    private void OnFrameworkUpdate(IFramework framework)
    {
        try { Service.Tick(); }
        catch (Exception ex)
        {
            Log.Error(ex, "[LazyHunt] tick failed; hunt stopped.");
            try { Service.Stop($"Stopped after an error: {ex.Message}"); }
            catch
            {
                // already logged
            }
        }
        _dtr.Update();
    }

    private void OnCommand(string command, string args)
    {
        var a = args.Trim().ToLowerInvariant();
        switch (a)
        {
            case "on":
            case "start":
            {
                var why = Service.Start();
                if (why == null)
                    Chat.Print("[LazyHunt] Hunting A ranks.");
                else
                    Chat.PrintError($"[LazyHunt] Not started: {why}");
                return;
            }
            case "off":
            case "stop":
                Service.Stop("Stopped by command.");
                Chat.Print("[LazyHunt] Stopped.");
                return;
            case "debug":
                Chat.Print($"[LazyHunt] {Service.Sonar.Describe()}");
                Chat.Print($"[LazyHunt] {Service.RequirementsLine()}");
                Chat.Print($"[LazyHunt] {Service.Status}");
                return;
            case "changelog":
            case "whatsnew":
                _changelog.ShowNow();
                return;
            default:
                _window.IsOpen = !_window.IsOpen;
                return;
        }
    }

    public void Dispose()
    {
        _hub?.Dispose();   // first: a provider must never outlive its plugin
        Framework.Update -= OnFrameworkUpdate;
        ClientState.Logout -= OnLogout;
        Service.Dispose();
        _dtr.Dispose();
        _changelog.Dispose();
        Pi.UiBuilder.Draw -= _windows.Draw;
        Pi.UiBuilder.OpenConfigUi -= OpenWindow;
        Pi.UiBuilder.OpenMainUi -= OpenWindow;
        _windows.RemoveAllWindows();
        Commands.RemoveHandler(CommandName);
    }
}
