using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using LazyHunt.Core;

namespace LazyHunt.Harness;

/// <summary>
///     Checks every Sonar type and member LazyHunt's reader uses (SonarContract.Required) against a shipped
///     Sonar build's metadata, without loading it. Point it at the SonarPlugin version folder with the
///     LAZYHUNT_SONAR_DIR environment variable or the first command-line argument; otherwise the usual
///     XIVLauncher install folders are searched and the newest SonarPlugin version is used.
/// </summary>
internal static class SonarContractCheck
{
    public static string? FindSonarDir(string[] args)
    {
        var candidates = new List<string>();
        if (args.Length > 0)
            candidates.Add(args[0]);
        var env = Environment.GetEnvironmentVariable("LAZYHUNT_SONAR_DIR");
        if (!string.IsNullOrEmpty(env))
            candidates.Add(env);
        foreach (var root in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "installedPlugins", "SonarPlugin"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".xlcore", "installedPlugins", "SonarPlugin"),
                 })
        {
            if (!Directory.Exists(root))
                continue;
            var newest = Directory.GetDirectories(root)
                .Select(d => (d, v: Version.TryParse(Path.GetFileName(d), out var v) ? v : null))
                .Where(x => x.v != null)
                .OrderByDescending(x => x.v)
                .Select(x => x.d)
                .FirstOrDefault();
            if (newest != null)
                candidates.Add(newest);
        }
        return candidates.FirstOrDefault(d => File.Exists(Path.Combine(d, "Sonar.dll")) && File.Exists(Path.Combine(d, "SonarPlugin.dll")));
    }

    /// <summary>Returns the list of missing "Type.Member" names (empty when the contract holds).</summary>
    public static List<string> Check(string sonarDir)
    {
        var members = new Dictionary<string, Dictionary<string, HashSet<string>>>
        {
            ["Sonar"] = ReadMembers(Path.Combine(sonarDir, "Sonar.dll")),
            ["SonarPlugin"] = ReadMembers(Path.Combine(sonarDir, "SonarPlugin.dll")),
        };
        var missing = new List<string>();
        foreach (var (asm, type, member) in SonarContract.Required)
        {
            if (!members[asm].TryGetValue(type, out var names))
                missing.Add($"{asm}: type {type}");
            else if (!names.Contains(member))
                missing.Add($"{asm}: {type}.{member}");
        }
        return missing;
    }

    /// <summary>Type full name -> names of its declared fields, properties and methods.</summary>
    private static Dictionary<string, HashSet<string>> ReadMembers(string path)
    {
        using var fs = File.OpenRead(path);
        using var pe = new PEReader(fs);
        var md = pe.GetMetadataReader();
        var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var h in md.TypeDefinitions)
        {
            var t = md.GetTypeDefinition(h);
            if (t.GetDeclaringType().IsNil == false)
                continue;
            var ns = md.GetString(t.Namespace);
            var name = md.GetString(t.Name);
            var full = ns.Length == 0 ? name : $"{ns}.{name}";
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in t.GetFields())
                set.Add(md.GetString(md.GetFieldDefinition(f).Name));
            foreach (var p in t.GetProperties())
                set.Add(md.GetString(md.GetPropertyDefinition(p).Name));
            foreach (var m in t.GetMethods())
                set.Add(md.GetString(md.GetMethodDefinition(m).Name));
            result[full] = set;
        }
        return result;
    }
}
