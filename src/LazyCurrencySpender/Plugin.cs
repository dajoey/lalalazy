using Dalamud.IoC;
using Dalamud.Plugin.Services;
using CurrencySpender.Windows;
using CurrencySpender.Classes;
using ECommons.Configuration;
using ECommons.Schedulers;
using ECommons.Automation.NeoTaskManager;
using CurrencySpender.Data;
using System.IO;
using System.Net.Mime;
using CurrencySpender.Hooks;
using Lalalazy.Changelog;
using Lalalazy.Hub;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Command;
using ECommons.Automation.UIInput;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace CurrencySpender;

public sealed unsafe class Plugin : IDalamudPlugin
{
    public string Name => "Lazy Currency Spender";
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ITextureProvider TextureProvider { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;

    internal static Plugin P;
    internal static Config C => P.config;

    public Config config;

    public readonly WindowSystem WindowSystem = new("LazyCurrencySpender");

    internal WindowSystem ws;
    internal MainTabWindow mainTabWindow;
    internal ConfigTabWindow configTabWindow;
    internal SpendingWindow spendingWindow;
    internal DebugTabWindow debugTabWindow;
    internal ConfigWizardWindow configWizard;
    internal CurrencyOverlay currencyOverlay;

    // Shared lalalazy "What's new" popup - fork wiring, seen-version in a sidecar json (NOT Config).
    internal ChangelogGate? _changelog;
    private readonly LalaHubProvider? _hub;

    internal string? changelogPath;
    public string Version;
    public bool Problem = false;
    internal TaskManager TaskManager;

    // Shared Mapping the Realm soft dependency (src/Shared/MtrNav): cross-zone TP travel, Location.Teleport falls back to the aetheryte teleport.
    internal Lalalazy.MtrNav.MtrNav? Mtr;
    public List<TrackedCurrency> Currencies;

    public TrackedCurrency? GetCurrency(uint itemId) =>
        Currencies?.FirstOrDefault(c => c.ItemId == itemId);

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        // Read BEFORE anything saves the config: tells the changelog gate "update" from "fresh install".
        // This plugin persists through ECommons EzConfig, which writes DefaultConfig.json inside the
        // plugin's config DIRECTORY - pi.ConfigFile (<InternalName>.json) is never created here, so
        // checking only that would call every existing install "fresh" and the popup would never open.
        var existingInstall = pluginInterface.ConfigFile.Exists
            || File.Exists(Path.Combine(pluginInterface.GetPluginConfigDirectory(), "DefaultConfig.json"));
        pluginInterface.Create<Service>();
        //config = PluginInterface.GetPluginConfig() as Config ?? new Config();
        ECommonsMain.Init(pluginInterface, this, Module.DalamudReflector);
        P = this;
        Mtr = new Lalalazy.MtrNav.MtrNav(pluginInterface, Service.Log, Service.ClientState, Service.ObjectTable, () => config?.UseMappingTheRealm ?? false);
        Service.Framework.Update += OnMtrTick;
        changelogPath = Path.Combine(PluginInterface.AssemblyLocation.Directory?.FullName!, "CHANGELOG.md");

        CommandManager.AddHandler("/cur", new CommandInfo(OnCommand)
        {
            HelpMessage = "Lazy Currency Spender shortcut command. Arguments: config, c, settings, s"
        });

        CommandManager.AddHandler("/currencyspender", new CommandInfo(OnCommand)
        {
            HelpMessage = "Lazy Currency Spender main command. Arguments: changelog, config, c, settings, s"
        });

        CommandManager.AddHandler("/lazycur", new CommandInfo(OnCommand)
        {
            HelpMessage = "Lazy Currency Spender shortcut command. Arguments: config, c, settings, s"
        });

        CommandManager.AddHandler("/lazycurrencyspender", new CommandInfo(OnCommand)
        {
            HelpMessage = "Lazy Currency Spender main command. Arguments: config, c, settings, s"
        });

        _ = new TickScheduler(delegate
        {
            EzConfig.Migrate<Config>();
            config = EzConfig.Init<Config>();
            ws = new();
            spendingWindow = new();
            debugTabWindow = new();
            mainTabWindow = new();
            configTabWindow = new();
            configWizard = new();
            currencyOverlay = new CurrencyOverlay();
            
            PluginInterface.UiBuilder.Draw += ws.Draw;

            // Shared "What's new" popup (repo standing rule): shows this plugin's CHANGELOG once after
            // an update. Constructed HERE because `ws` only exists inside this TickScheduler delegate.
            // Fork: SidecarSeenStore keeps the seen-version out of the upstream Config class.
            _changelog = new ChangelogGate(new ChangelogGate.Options
            {
                PluginAssembly = typeof(Plugin).Assembly,
                DisplayName = "Lazy Currency Spender",
                ChangelogPath = "src/LazyCurrencySpender/CHANGELOG.md",
                Framework = Service.Framework,
                ClientState = Service.ClientState,
                Condition = Service.Condition,
                Log = Service.Log,
                Windows = ws,
                ExistingInstall = existingInstall,
                SeenStore = new SidecarSeenStore(PluginInterface, (ex, msg) => Service.Log.Warning(ex, msg)),
            });
            PluginInterface.UiBuilder.OpenConfigUi += delegate { configTabWindow.IsOpen = true; };
            PluginInterface.UiBuilder.OpenMainUi += delegate { mainTabWindow.IsOpen = true; };
            TaskManager = new() { };
            Currencies = TrackedCurrency.GenerateCurrencyList();
            Service.HighlightNpc = new();
            Service.HighlightMenu = new();
            
            PlayerHelper.init();
            Generator.init();
            //VersionHelper.CheckGameVersion();
            var previousVersion = VersionHelper.CheckVersion();
            if (previousVersion != null)
            {
                configWizard.SetVersion(previousVersion);
                configWizard.IsOpen = true;
            }
            //PluginLog.Debug($"unlocked: {ItemHelper.IsUnlocked(36636)}");
            //mainTabWindow.IsOpen = true;
        });
        // nodeHooker = new CurrencyNodeHooker();
        // nodeHooker.Enable();

        FontHelper.SetupFonts();
        Version = VersionHelper.GetVersion();
        Service.ClientState.Login += OnLogin;
        Service.ClientState.Logout += OnLogout;
        //PluginLog.Information($"Unlocked 38443: {ItemHelper.IsUnlocked(38443)}");
        //PluginLog.Information($"Unlocked 15613: {ItemHelper.IsUnlocked(15613)}");

#if HAS_LOCAL_CS
        FFXIVClientStructs.Interop.Generated.Addresses.Register();
        //Addresses.Register();
        Resolver.GetInstance.Setup(
            Service.sigScanner.SearchBase,
            Service.DataManager.GameData.Repositories["ffxiv"].Version,
            new FileInfo(Path.Join(pluginInterface.ConfigDirectory.FullName, "SigCache.json")));
        Resolver.GetInstance.Resolve();
#endif

        // Quick controls for the lalalazy hub window (src/Shared/LalaHub). Last on purpose: Dalamud never calls Dispose on a
        // constructor that threw, so a half-built plugin must not leave its endpoints registered. Never throws; null when
        // nothing was registered.
        _hub = LalaHubProvider.TryCreate(pluginInterface, Service.Log, "LazyCurrencySpender", typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "", ep => HubAdapter.Declare(ep));
    }

    private void OnMtrTick(IFramework _)
    {
        try { Mtr?.Tick(); }
        catch (Exception ex) { Service.Log.Debug("MTR tick failed: {Msg}", ex.Message); }
    }

    public void Dispose()
    {
        Service.Framework.Update -= OnMtrTick;
        Mtr?.Dispose();
        _hub?.Dispose();   // first: a provider must never outlive its plugin
        _changelog?.Dispose();
        PluginInterface.UiBuilder.Draw -= ws.Draw;
        ECommonsMain.Dispose();
        FontHelper.DisposeFonts();
        // nodeHooker?.Disable();
    }

    private void OnCommand(string command, string args)
    {
        if (args.EqualsIgnoreCase("debug") || args.EqualsIgnoreCase("d"))
        {
            debugTabWindow.IsOpen = true;
        }
        else if (args.EqualsIgnoreCase("changelog") || args.EqualsIgnoreCase("whatsnew"))
        {
            _changelog?.ShowNow();
        }
        else if (args.EqualsIgnoreCase("config") || args.EqualsIgnoreCase("c")
            || args.EqualsIgnoreCase("settings") || args.EqualsIgnoreCase("s"))
        {
            configTabWindow.IsOpen = true;
        }
        else
        {
            mainTabWindow.IsOpen = !mainTabWindow.IsOpen;
        }
    }
    

    public void ToggleSpendingUI(TrackedCurrency Currency)
    {
        if(C.ShowSellables) P.TaskManager.Enqueue(() => WebHelper.CheckAll(Currency.ItemId));
        spendingWindow.GetData(Currency);
        spendingWindow.IsOpen = true;
    }

    private void OnLogin()
    {
        PluginLog.Debug("OnLogin");
        P.TaskManager.Enqueue(() => PlayerHelper.reset());
        P.TaskManager.Enqueue(() => PlayerHelper.init());
    }

    private void OnLogout(int type, int code)
    {
        PluginLog.Debug("OnLogout");
        P.TaskManager.Enqueue(() => PlayerHelper.reset());
    }
    
    internal static readonly Dictionary<CollectableType, string> CollectableTypeLabels = new()
    {
        { CollectableType.Mount, "Mounts" },
        { CollectableType.Minion, "Minions" },
        { CollectableType.Scroll, "Orchestration Scrolls" },
        { CollectableType.Emote, "Emotes" },
        { CollectableType.Hairstyle, "Hairstyles" },
        { CollectableType.Barding, "Bardings" },
        { CollectableType.RidingMap, "Riding Maps" },
        { CollectableType.Facewear, "Facewear" },
        { CollectableType.FramersKit, "Framer's Kits" },
        { CollectableType.TTCard, "Triple Triad Cards" },
        { CollectableType.Mahjong, "Mahjong Voices" },
        { CollectableType.MasterRecipes, "Master Recipes" },
    };
}
