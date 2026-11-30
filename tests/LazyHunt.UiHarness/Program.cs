using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using Dalamud.Bindings.ImGui;
using Lala.UiRender;
using LalaUiKit;
using LazyHunt;
using LazyHunt.Core;

namespace LazyHuntHarness;

/// <summary>
/// Renders the real LazyHunt HuntWindow (the only window the plugin draws) to PNG. The mark list is ranked by the
/// real MarkPicker from scripted Sonar marks; see Stubs.cs for what is faked.
/// To add a scenario: append one line to <see cref="Scenarios"/>.
/// </summary>
internal static class Program
{
    private static readonly string ProjectRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));
    private static string OutputDirectory = Path.Combine(ProjectRoot, "output");
    private static RenderOptions Options = RenderOptions.BuiltIn;
    private static bool _lookReported;
    private static bool _missingGlyphs;

    private enum SizeKind { FirstUse, Narrowest, Custom }

    private sealed record Scenario(string Name, SizeKind Kind, Action<Plugin> Script)
    {
        public int Width { get; init; }
        public int Height { get; init; }
        public float? Scale { get; init; }
        public string Shows { get; init; } = "";
    }

    private static readonly PlayerPlace OnHyperion = new(GameData.Hyperion, 1191, 0, Vector3.Zero);

    private static HuntMark M(string name, uint world, uint zone, uint inst, int exp, float hp = 100, bool alive = true,
        bool sonar = true, double seenAgo = 600) => new()
    {
        Key = $"{name}-{world}-{zone}-{inst}", NameId = (uint)name.GetHashCode() & 0xFFFF, Name = name, Expansion = exp,
        WorldId = world, TerritoryId = zone, Instance = inst, Position = Vector3.Zero, HpPercent = hp, Alive = alive,
        SonarAllows = sonar, LastSeenAgoSeconds = seenAgo,
    };

    /// <summary>A Sonar list like the one seen in game: live marks on other worlds, old ones on the home world.</summary>
    private static IEnumerable<HuntMark> SonarList() =>
    [
        M("Melt", GameData.Famfrit, 152, 2, 1),
        M("Zanig'oh", GameData.Lamia, 1188, 0, 6),
        M("Dalvag's Final Flame", GameData.Lamia, 1187, 1, 6),
        M("Maahes", GameData.Lamia, 1190, 0, 6, hp: 22),
        M("Hellsclaw", GameData.Leviathan, 401, 0, 2),
        M("Lyuba", GameData.Ultros, 397, 0, 2),
        M("Bune", GameData.Behemoth, 155, 1, 2),
        M("Starcrier", GameData.Hyperion, 1189, 0, 6, alive: false),
        M("Sally the Sweeper", GameData.Hyperion, 1192, 0, 6, sonar: false),
        M("Minerva", GameData.Siren, 961, 0, 5),
    ];

    private static void Hunting(Plugin p)
    {
        p.Service.SetMarks(SonarList(), OnHyperion);
        p.Service.Running = true;
        var m = p.Service.Rows[0].Mark;
        p.Service.Current = m;
        p.Service.Status = $"Changing world to {p.Service.Data.WorldName(m.WorldId)}. Target: {m.Name} ({p.Service.Data.WorldName(m.WorldId)}, {p.Service.Data.ZoneName(m.TerritoryId)} {m.Instance}, 100%).";
    }

    private static readonly Scenario[] Scenarios =
    [
        new("off-ready", SizeKind.FirstUse, p => { p.Service.SetMarks(SonarList(), OnHyperion); p.Service.Status = "Off."; })
        {
            Shows = "stopped, seven A ranks on Sonar's list, six to hunt (the real picker's verdicts)",
        },
        new("hunting", SizeKind.FirstUse, Hunting) { Shows = "running: target card, Hunting row, Stop button" },
        new("choose-here", SizeKind.FirstUse, p =>
        {
            p.Config.Mode = FilterMode.ChooseHere;
            p.Config.Expansions[5] = false;
            p.Service.SetMarks(SonarList(), OnHyperion);
        }) { Shows = "settings card with the expansion toggles and the data-center toggle" },
        new("missing-plugin", SizeKind.FirstUse, p =>
        {
            p.Service.Blocker = "Mapping The Realm is not installed or not loaded.";
            p.Service.Sonar.Problem = null;
            p.Service.Requirements = "Sonar ready · Mapping The Realm missing · Lifestream ready · Gluttony ready";
            p.Service.SetMarks(SonarList(), OnHyperion);
        }) { Shows = "a required plugin missing: Missing pill, amber plugin card and check line" },
        new("no-sonar", SizeKind.FirstUse, p =>
        {
            p.Service.Blocker = "Sonar is not installed or not loaded.";
            p.Service.Sonar.Problem = p.Service.Blocker;
            p.Service.Requirements = "Sonar missing · Mapping The Realm ready · Lifestream ready · Gluttony ready";
        }) { Shows = "empty list with Sonar's problem" },
        new("long-list", SizeKind.FirstUse, p => { p.Service.SetMarks(Enumerable.Range(1, 6).SelectMany(k => SonarList().Select(m => m with { Name = $"{m.Name} #{k}", Key = $"{m.Key}#{k}" })), OnHyperion); p.Service.Status = "Off."; }) { Shows = "stopped, 60 rows: header stays, the table scrolls inside its card" },
        new("hunting", SizeKind.Narrowest, Hunting) { Shows = "narrowest window: stacked columns, stacked footer" },
        new("hunting-compact", SizeKind.Custom, Hunting) { Width = 960, Height = 600, Shows = "short window: header scrolls with the body" },
        new("scale-1.5", SizeKind.FirstUse, Hunting) { Scale = 1.5f, Shows = "evidence only: running at global scale 1.5" },
    ];

    public static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        try
        {
            Options = RenderOptions.Resolve(args);
            var strictGlyphs = args.Contains("--strict-glyphs");
            if (Options.OutputSubdirectory.Length > 0)
                OutputDirectory = Path.Combine(OutputDirectory, Options.OutputSubdirectory);
            Directory.CreateDirectory(OutputDirectory);

            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            var count = 0;
            foreach (var scenario in Scenarios)
            {
                if (!Options.IsGame && scenario.Scale is not null)
                    continue; // scale only exists in game mode
                var result = RenderScenario(scenario);
                var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(result.Path))).ToLowerInvariant();
                if (!hashes.TryAdd(hash, result.Name))
                {
                    if (!Options.IsGame)
                        throw new InvalidOperationException($"{result.Name} is byte-identical to {hashes[hash]}.");
                    Console.WriteLine($"WARNING: {result.Name} is byte-identical to {hashes[hash]}.");
                }
                count++;
                Console.WriteLine($"{result.Name}: {result.Width}x{result.Height} | {result.Triangles} triangles | sha256 {hash[..16]} | {scenario.Shows}");
            }
            Console.WriteLine($"Rendered {count} real-source UI states ({hashes.Count} distinct). No window or game process was created.");
            if (_missingGlyphs && strictGlyphs)
                throw new InvalidOperationException("--strict-glyphs: text the window draws contains characters the game font lacks.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Harness failed: {ex}");
            return 1;
        }
    }

    private sealed record RenderResult(string Name, string Path, int Width, int Height, int Triangles);

    private static RenderResult RenderScenario(Scenario scenario)
    {
        var plugin = new Plugin();
        scenario.Script(plugin);
        var window = new HuntWindow(plugin);

        // Sizes come from the real window: first-use Size and the SizeConstraints minimum.
        var first = window.Size ?? throw new InvalidOperationException("HuntWindow no longer declares a Size.");
        var minimum = window.SizeConstraints?.MinimumSize ?? first * 0.6f;
        var size = scenario.Kind switch
        {
            SizeKind.FirstUse => first,
            SizeKind.Narrowest => minimum,
            _ => new Vector2(scenario.Width, scenario.Height),
        };
        var width = (int)size.X;
        var height = (int)size.Y;
        var name = $"{scenario.Name}-{width}x{height}";
        if (scenario.Kind == SizeKind.Narrowest && !scenario.Name.StartsWith("scale", StringComparison.Ordinal))
            name = $"{scenario.Name}-min-{width}x{height}";

        var options = scenario.Scale is { } scale ? Options with { Scale = scale } : Options;
        var context = ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.DisplaySize = size;
            io.DisplayFramebufferScale = Vector2.One;
            io.DeltaTime = 1f / 60f;
            io.MousePos = new Vector2(-10000, -10000);
            var look = UiLook.Apply(options);
            if (!_lookReported)
            {
                _lookReported = true;
                Console.WriteLine($"Look: {look.Description}");
                if (Options.IsGame)
                    CheckGlyphs(look);
            }

            for (var frame = 0; frame < 2; frame++)
            {
                ImGui.NewFrame();
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(size);
                var open = true;
                window.PreDraw();
                ImGui.Begin(window.WindowName, ref open, window.Flags |
                    ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoMove |
                    ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings);
                window.Draw();
                ImGui.End();
                window.PostDraw();
                ImGui.Render();
            }

            var pixels = new byte[width * height * 4];
            for (var i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = 20; pixels[i + 1] = 20; pixels[i + 2] = 24; pixels[i + 3] = 255;
            }
            var drawData = ImGui.GetDrawData();
            if (!drawData.Valid || drawData.TotalVtxCount == 0)
                throw new InvalidOperationException($"{name}: the real Draw method produced no draw data.");
            var stats = CpuRasterizer.Render(drawData, pixels, width, height, look.Textures);
            var path = Path.Combine(OutputDirectory, name + ".png");
            PngWriter.Write(path, pixels, width, height);
            return new RenderResult(name, path, width, height, stats.Triangles);
        }
        finally
        {
            ImGui.DestroyContext(context);
        }
    }

    /// <summary>
    /// Heuristic glyph audit: every non-ASCII character in the string literals of the window, chrome, policy text and
    /// shared kit sources must exist in the active font, otherwise ImGui draws the fallback glyph. <c>--strict-glyphs</c>
    /// turns a miss into a failure.
    /// </summary>
    private static void CheckGlyphs(RenderLook look)
    {
        var found = new SortedDictionary<string, SortedSet<string>>();
        var nonAscii = new SortedSet<string>();
        var root = typeof(Plugin).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "LalaSourceRoot")?.Value;
        var literal = new System.Text.RegularExpressions.Regex("@?\"(?:[^\"\\\\\r\n]|\\\\.)*\"");
        var files = new List<string>();
        if (root is not null)
        {
            foreach (var folder in new[] { Path.Combine("src", "LazyHunt"), Path.Combine("src", "Shared", "LalaUiKit") })
            {
                var directory = Path.Combine(root, folder);
                if (!Directory.Exists(directory))
                    continue;
                files.AddRange(Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
                    .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                                !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")));
            }
        }

        foreach (var file in files)
        {
            var text = new System.Text.StringBuilder();
            foreach (var line in File.ReadLines(file))
            {
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                    continue;
                foreach (System.Text.RegularExpressions.Match match in literal.Matches(line))
                {
                    var value = match.Value;
                    try { value = System.Text.RegularExpressions.Regex.Unescape(value); } catch (ArgumentException) { }
                    text.Append(value).Append('\n');
                }
            }
            var relative = Path.GetRelativePath(root!, file).Replace('\\', '/');
            foreach (var rune in text.ToString().EnumerateRunes().Where(r => r.Value > 127))
                nonAscii.Add($"U+{rune.Value:X4} {rune}");
            foreach (var entry in look.MissingGlyphs(text.ToString()))
            {
                if (!found.TryGetValue(entry, out var sources))
                    found[entry] = sources = [];
                sources.Add(relative);
            }
        }

        // Text the plugin builds at run time from non-literal parts is ASCII (enum names, numbers, HH:mm:ss).
        Console.WriteLine($"Glyph check: scanned {files.Count} source file(s); non-ASCII characters in drawn literals: {(nonAscii.Count == 0 ? "none" : string.Join(", ", nonAscii))}.");
        _missingGlyphs = found.Count > 0;
        if (found.Count == 0)
        {
            Console.WriteLine("Glyph check: every drawn non-ASCII character exists in the game font.");
            return;
        }
        Console.WriteLine($"Glyph check: {found.Count} character(s) in drawn text have no glyph in the game font:");
        foreach (var (entry, sources) in found)
            Console.WriteLine($"  {entry} in {string.Join(", ", sources)}");
    }

}
