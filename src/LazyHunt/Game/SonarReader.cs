using System.Collections;
using System.Reflection;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using LazyHunt.Core;

namespace LazyHunt.Game;

/// <summary>
///     Reads Sonar's live hunt list. Sonar exposes no API to other plugins, so this finds Sonar's own
///     objects by name (every name is in <see cref="SonarContract" />): the plugin instance from Dalamud's
///     plugin manager, Sonar's service container, its RelayTrackerViews, and the relay states inside, read
///     by <see cref="SonarStateReader" />. Read-only: nothing in Sonar is called that changes state.
/// </summary>
internal sealed class SonarReader
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly IDalamudPluginInterface _pi;
    private readonly IPluginLog _log;

    private Version? _boundVersion;
    private object? _views;
    private PropertyInfo? _sonarHunts;
    private PropertyInfo? _allHunts;
    private SonarStateReader? _reader;
    private List<HuntMark> _last = new();
    private string? _lastLoggedProblem;

    public SonarReader(IDalamudPluginInterface pi, IPluginLog log)
    {
        _pi = pi;
        _log = log;
    }

    /// <summary>Plain-language reason Sonar cannot be read, or null when it can.</summary>
    public string? Problem { get; private set; } = "Sonar has not been read yet.";

    public string SonarVersion => _boundVersion?.ToString() ?? "";

    /// <summary>A ranks Sonar knows about, refreshed by <see cref="Refresh" />. Last good list on a transient error.</summary>
    public IReadOnlyList<HuntMark> Marks => _last;

    public void Refresh()
    {
        try
        {
            var exposed = _pi.InstalledPlugins.FirstOrDefault(p => p.InternalName == SonarContract.PluginInternalName);
            if (exposed == null || !exposed.IsLoaded)
            {
                Unbind("Sonar is not installed or not loaded.");
                return;
            }
            if (_views == null || _boundVersion != exposed.Version)
            {
                if (!Bind(exposed.Version))
                    return;
            }

            var r = _reader!;
            _last = r.Read(r.DataOf(_sonarHunts!.GetValue(_views)), r.DataOf(_allHunts!.GetValue(_views)));
            Problem = null;
            _lastLoggedProblem = null;
        }
        catch (InvalidOperationException)
        {
            // Sonar changed a collection while it was being read. Keep the last good list; next tick reads again.
        }
        catch (Exception ex)
        {
            Unbind($"Sonar {SonarVersion} could not be read ({ex.GetType().Name}: {ex.Message}).");
        }
    }

    private void Unbind(string problem)
    {
        _views = null;
        _reader = null;
        _sonarHunts = null;
        _allHunts = null;
        _boundVersion = null;
        _last = new List<HuntMark>();
        Problem = problem;
        if (_lastLoggedProblem != problem)
        {
            _lastLoggedProblem = problem;
            _log.Warning($"[LazyHunt] {problem}");
        }
    }

    private bool Bind(Version version)
    {
        _views = null;
        _reader = null;
        if (!PluginReflector.TryGetInstance(_pi, SonarContract.PluginInternalName, out var plugin) || plugin == null)
        {
            Unbind("Sonar is loaded but its plugin object was not found.");
            return false;
        }
        _boundVersion = version;

        var pluginType = plugin.GetType();
        if (pluginType.FullName != SonarContract.PluginType)
        {
            Unbind($"Sonar {version} changed how it stores hunts (plugin type is {pluginType.FullName}). LazyHunt needs an update.");
            return false;
        }

        if (pluginType.GetField(SonarContract.ContainerField, Any)?.GetValue(plugin) is not IServiceProvider container)
        {
            Unbind($"Sonar {version} changed how it stores hunts (no service container). LazyHunt needs an update.");
            return false;
        }

        var viewsType = pluginType.Assembly.GetType(SonarContract.ViewsType);
        var views = viewsType == null ? null : container.GetService(viewsType);
        _sonarHunts = viewsType?.GetProperty(SonarContract.ViewsSonarHunts, Any);
        _allHunts = viewsType?.GetProperty(SonarContract.ViewsAllHunts, Any);
        if (views == null || _sonarHunts == null || _allHunts == null)
        {
            Unbind($"Sonar {version} changed how it stores hunts (no tracker views). LazyHunt needs an update.");
            return false;
        }

        var reader = SonarStateReader.Bind(_allHunts.PropertyType.Assembly, out var missing);
        if (reader == null)
        {
            Unbind($"Sonar {version} changed how it stores hunts (missing {missing}). LazyHunt needs an update.");
            return false;
        }

        _views = views;
        _reader = reader;
        _log.Information($"[LazyHunt] Reading Sonar {version} hunt list.");
        return true;
    }

    /// <summary>One-line summary for /lazyhunt debug.</summary>
    public string Describe() =>
        Problem ?? $"Sonar {SonarVersion}: {_last.Count} A ranks known, {_last.Count(m => m.SonarAllows)} inside Sonar's own settings, {_last.Count(m => m.Alive)} alive.";
}

/// <summary>Finds another loaded plugin's instance through Dalamud's plugin manager (LocalPlugin.instance).</summary>
internal static class PluginReflector
{
    public static bool TryGetInstance(IDalamudPluginInterface pi, string internalName, out object? instance)
    {
        instance = null;
        var dalamud = pi.GetType().Assembly;
        var managerType = dalamud.GetType("Dalamud.Plugin.Internal.PluginManager");
        if (managerType == null)
            return false;
        var serviceType = dalamud.GetType("Dalamud.Service`1")?.MakeGenericType(managerType);
        var manager = serviceType?.GetMethod("Get", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes)?.Invoke(null, null);
        if (manager?.GetType().GetProperty("InstalledPlugins")?.GetValue(manager) is not IEnumerable installed)
            return false;

        foreach (var local in installed)
        {
            if (local == null || local.GetType().GetProperty("InternalName")?.GetValue(local) as string != internalName)
                continue;
            for (var t = local.GetType(); t != null; t = t.BaseType)
            {
                var f = t.GetField("instance", BindingFlags.NonPublic | BindingFlags.Instance);
                if (f == null)
                    continue;
                instance = f.GetValue(local);
                return instance != null;
            }
        }
        return false;
    }
}
