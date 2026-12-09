using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using Lumina;

// Proves the PACKAGED zip is self-sufficient: extracts plugins/LazyCrafter/testing/testing.zip to a temp dir,
// loads LazyCrafter.dll from THAT dir in its own AssemblyLoadContext (the way Dalamud loads a plugin - resolving
// only from the plugin folder plus Dalamud's own already-loaded assemblies), and runs LuminaGameData.Load +
// VendorLocator against the real sqpack. Reports drop / desynth counts and the gil-shop index sizes.
//
// It also enforces the DISPATCH CONTRACT on the shipped binary, and this part needs no game install: the
// crafting-IPC probe must be ABSENT (removed in 0.1.7.18 - the reshaped upstream IPC adds its gather list
// Enabled=false and IPC-owned, so an IPC-created list can never be driven or gathered) and the reflection
// hand-off must be PRESENT (positive controls). This is the check that fails on the 0.1.7.17 zip.
//
// Also runs a NEGATIVE CONTROL first: the same zip contents with Sylvan.Data.Csv.dll removed, which must
// reproduce the shipped 0.1.0.0 failure (0 desynth sources) - otherwise the positive result proves nothing.
//
// Usage: LazyCrafter.ZipProbe <zipPath> [sqpack]

// Walk up to the repo root by marker (tools/check-preset-ids.py) the same way the telemetry harnesses do;
// a fixed ".." count silently resolved to the drive root once this probe moved under tests/.
var repoDir = new DirectoryInfo(AppContext.BaseDirectory);
while (repoDir is not null && !File.Exists(Path.Combine(repoDir.FullName, "tools", "check-preset-ids.py")))
    repoDir = repoDir.Parent;
var repoRoot = repoDir?.FullName ?? AppContext.BaseDirectory;
var zip = args.Length > 0 ? args[0] : Path.Combine(repoRoot, @"plugins\LazyCrafter\testing\testing.zip");
var sqpack = args.Length > 1 ? args[1] : @"C:\Program Files (x86)\SquareEnix\FINAL FANTASY XIV - A Realm Reborn\game\sqpack";
var dalamud = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "addon", "Hooks", "dev");

Console.WriteLine($"zip:     {zip}");
Console.WriteLine($"dalamud: {dalamud}");

// The test is only meaningful if Dalamud's own folder does NOT carry the CSV reader - otherwise the plugin
// context could resolve it from there and the zip's contents would not be what is being measured.
var dalamudSylvan = Path.Combine(dalamud, "Sylvan.Data.Csv.dll");
Console.WriteLine($"Hooks\\dev has Sylvan.Data.Csv.dll: {File.Exists(dalamudSylvan)}");
if (File.Exists(dalamudSylvan))
{
    Console.WriteLine("FAIL: Dalamud ships Sylvan.Data.Csv itself; this probe cannot attribute the result to the zip.");
    return 2;
}

// Environment skips: the packaged zip and the game install are host artifacts, not repo state every build host has.
if (!File.Exists(zip))
{
    Console.WriteLine($"SKIP: no packaged zip at {zip} - this host has no staged LazyCrafter release to prove self-sufficient (stage one or pass the zip path).");
    return 0;
}

var full = Path.Combine(Path.GetTempPath(), "lazycrafter-zipprobe", "full");
var stripped = Path.Combine(Path.GetTempPath(), "lazycrafter-zipprobe", "stripped");
foreach (var d in new[] { full, stripped })
{
    if (Directory.Exists(d)) Directory.Delete(d, true);
    Directory.CreateDirectory(d);
}
ZipFile.ExtractToDirectory(zip, full);
foreach (var f in Directory.GetFiles(full)) File.Copy(f, Path.Combine(stripped, Path.GetFileName(f)));
var strippedSylvan = Path.Combine(stripped, "Sylvan.Data.Csv.dll");
var hadSylvan = File.Exists(strippedSylvan);
if (hadSylvan) File.Delete(strippedSylvan);

Console.WriteLine("zip entries:");
foreach (var f in Directory.GetFiles(full).OrderBy(x => x))
    Console.WriteLine($"  {Path.GetFileName(f),-34} {new FileInfo(f).Length,10:N0}");

// Runs whenever a zip exists - before the sqpack skip - so the dispatch contract holds on every host.
var contractOk = CheckDispatchContract(full);

if (!Directory.Exists(sqpack))
{
    Console.WriteLine($"SKIP: no game install at {sqpack} - the self-sufficiency probe loads the real sqpack to count drops, desynth sources and vendor NPCs, and this host has none. The dispatch contract above still ran.");
    return contractOk ? 0 : 1;
}

// Dalamud's assemblies (Lumina, Dalamud, FFXIVClientStructs...) are already loaded in the game process; here
// the default context stands in for that, so the plugin context shares them exactly as it does in-game.
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    var p = Path.Combine(dalamud, name.Name + ".dll");
    return File.Exists(p) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(p) : null;
};

Console.WriteLine($"opening sqpack {sqpack}");
var data = new GameData(sqpack, new LuminaOptions { PanicOnSheetChecksumMismatch = false, LoadMultithreaded = true });

var control = Run(stripped, "CONTROL (Sylvan.Data.Csv.dll deleted - what 0.1.0.0 shipped)");
var real = Run(full, "PACKAGED ZIP AS SHIPPED");

Console.WriteLine();
Console.WriteLine($"control: drops={control.Drops} desynth={control.Desynth} shopItems={control.ShopItems} placedNpcs={control.PlacedNpcs} failures={control.Failures}");
Console.WriteLine($"zip:     drops={real.Drops} desynth={real.Desynth} shopItems={real.ShopItems} placedNpcs={real.PlacedNpcs} failures={real.Failures}");

var ok = true;
if (!hadSylvan) { Console.WriteLine("FAIL: the zip does not contain Sylvan.Data.Csv.dll at all."); ok = false; }
if (control.Desynth != 0 || control.Failures == 0)
    { Console.WriteLine("FAIL: the negative control did not reproduce the shipped failure (expected 0 desynth sources and >0 load failures)."); ok = false; }
if (real.Failures != 0) { Console.WriteLine("FAIL: the packaged zip still reports LuminaSupplemental load failures."); ok = false; }
if (real.Drops < 7000) { Console.WriteLine($"FAIL: drops {real.Drops} < 7000 (offline reference 7,843)."); ok = false; }
if (real.Desynth < 20000) { Console.WriteLine($"FAIL: desynth sources {real.Desynth} < 20000 (offline reference 21,997)."); ok = false; }
if (real.PlacedNpcs <= control.PlacedNpcs) { Console.WriteLine($"FAIL: VendorLocator placed NPCs did not improve ({control.PlacedNpcs} -> {real.PlacedNpcs})."); ok = false; }
if (!contractOk) ok = false;

Console.WriteLine(ok ? "OK" : "FAILED");
return ok ? 0 : 1;

Result Run(string dir, string label)
{
    Console.WriteLine();
    Console.WriteLine($"---- {label}: {dir}");
    var alc = new PluginContext(dir, dalamud);
    var asm = alc.LoadFromAssemblyPath(Path.Combine(dir, "LazyCrafter.dll"));
    Console.WriteLine($"loaded {asm.GetName().Name} {asm.GetName().Version} from {Path.GetFileName(dir)}");

    var t = asm.GetType("LazyCrafter.Adapters.LuminaGameData") ?? throw new InvalidOperationException("LuminaGameData not found");
    var load = t.GetMethod("Load", BindingFlags.Public | BindingFlags.Static) ?? throw new InvalidOperationException("Load not found");
    var ps = load.GetParameters();
    var argv = new object?[ps.Length];
    argv[0] = data;
    argv[1] = (Action<string>)(s => Console.WriteLine($"  [lc] {s}"));
    for (var i = 2; i < ps.Length; i++)
        argv[i] = ps[i].ParameterType == typeof(Action<string>) ? (Action<string>)(s => Console.WriteLine($"  [lc WARN] {s}")) : null;

    var gd = load.Invoke(null, argv)!;
    var drops = (int)t.GetProperty("DropCount")!.GetValue(gd)!;
    var desynth = (int)t.GetProperty("DesynthSourceCount")!.GetValue(gd)!;
    var failProp = t.GetProperty("SupplementalFailures");
    var failures = failProp?.GetValue(gd) is System.Collections.IEnumerable e ? e.Cast<object>().Count() : -1;
    if (failures > 0)
        foreach (var f in ((System.Collections.IEnumerable)failProp!.GetValue(gd)!).Cast<object>()) Console.WriteLine($"  [failure] {f}");

    var vt = asm.GetType("LazyCrafter.Adapters.VendorLocator") ?? throw new InvalidOperationException("VendorLocator not found");
    var ctor = vt.GetConstructors().Single();
    var cps = ctor.GetParameters();
    var cargv = new object?[cps.Length];
    cargv[0] = data;
    for (var i = 1; i < cps.Length; i++)
        cargv[i] = cps[i].ParameterType == typeof(Action<string>) ? (Action<string>)(s => Console.WriteLine($"  [vl] {s}")) : null;
    var vl = ctor.Invoke(cargv);
    var shopItems = (int)vt.GetProperty("ShopItemCount")!.GetValue(vl)!;
    var placed = (int)vt.GetProperty("PlacedNpcCount")!.GetValue(vl)!;

    return new Result(drops, desynth, shopItems, placed, failures < 0 ? 0 : failures);
}

/// <summary>The dispatch contract on the shipped binary: the crafting-IPC probe absent, the reflection hand-off
/// present. String literals live in the #US heap (UTF-16LE); C# type/field names live in the #Strings heap (UTF-8) -
/// the same two-encoding rule the gate watcher's DLL scan uses.</summary>
static bool CheckDispatchContract(string dir)
{
    Console.WriteLine();
    Console.WriteLine("---- dispatch contract (crafting IPC removed 0.1.7.18)");
    var dll = Path.Combine(dir, "LazyCrafter.dll");
    if (!File.Exists(dll)) { Console.WriteLine("FAIL: the zip has no LazyCrafter.dll."); return false; }
    var bytes = File.ReadAllBytes(dll);

    var ok = true;
    foreach (var (needle, utf16) in new (string, bool)[]
    {
        ("Crafting.AddMaterialsToList", true),
        ("Crafting.GetListCount", true),
        ("HasCraftingIpc", false),
        ("_addMaterials", false),
        ("_listCount", false),
    })
        if (Contains(bytes, needle, utf16))
        {
            Console.WriteLine($"FAIL: LazyCrafter.dll still carries the crafting-IPC probe: \"{needle}\" ({(utf16 ? "string literal" : "type/field name")}).");
            ok = false;
        }

    foreach (var (needle, utf16) in new (string, bool)[]
    {
        ("enabled and auto-gather started", true),
        ("GatherBuddy.Crafting.CraftingGatherBridge", true),
        ("GbrDispatch", false),
        ("ArcDispatch", false),
    })
        if (!Contains(bytes, needle, utf16))
        {
            Console.WriteLine($"FAIL: LazyCrafter.dll lost the reflection hand-off control: \"{needle}\".");
            ok = false;
        }

    if (ok) Console.WriteLine("dispatch contract: OK - crafting-IPC probe absent, reflection hand-off present.");
    return ok;
}

/// <summary>Naive byte search - the needles are short and the DLL is a few MB.</summary>
static bool Contains(byte[] hay, string needle, bool utf16)
{
    var p = (utf16 ? Encoding.Unicode : Encoding.UTF8).GetBytes(needle);
    for (var i = 0; i <= hay.Length - p.Length; i++)
    {
        var j = 0;
        while (j < p.Length && hay[i + j] == p[j]) j++;
        if (j == p.Length) return true;
    }
    return false;
}

record struct Result(int Drops, int Desynth, int ShopItems, int PlacedNpcs, int Failures);


/// <summary>Mirrors Dalamud's per-plugin load context: share what the host already loaded, otherwise resolve
/// from the plugin's own folder (the extracted zip), then Dalamud's dev folder.</summary>
sealed class PluginContext : AssemblyLoadContext
{
    private readonly string _dir;
    private readonly string _dalamud;

    public PluginContext(string dir, string dalamud) : base($"zipprobe:{Path.GetFileName(dir)}", true)
    {
        _dir = dir;
        _dalamud = dalamud;
    }

    protected override Assembly? Load(AssemblyName name)
    {
        var shared = Default.Assemblies.FirstOrDefault(a => a.GetName().Name == name.Name);
        if (shared is not null) return shared;
        foreach (var root in new[] { _dir, _dalamud })
        {
            var p = Path.Combine(root, name.Name + ".dll");
            if (File.Exists(p)) return LoadFromAssemblyPath(p);
        }
        return null;
    }
}
