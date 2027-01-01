namespace GcFr.Core;

/// <summary>Picks the package to install among the folders unzipped next to the installer.</summary>
public static class PackageLocator
{
    public sealed class Found(string dir, Package package)
    {
        public string Dir { get; } = dir;
        public Package Package { get; } = package;
    }

    /// <summary>Highest valid package version; unreadable or unsupported packages are reported, not fatal.</summary>
    public static (Found? best, IReadOnlyList<string> rejected) Pick(string packagesDir)
    {
        var rejected = new List<string>();
        Found? best = null;
        if (!Directory.Exists(packagesDir))
            return (null, rejected);
        var dirs = Directory.GetFiles(packagesDir, "package.json", SearchOption.AllDirectories)
            .Select(Path.GetDirectoryName).OfType<string>().OrderBy(d => d, StringComparer.Ordinal);
        foreach (var dir in dirs)
        {
            try
            {
                var p = Package.Load(dir);
                if (best is null || CompareVersions(p.Version, best.Package.Version) > 0)
                    best = new Found(dir, p);
            }
            catch (Exception e) when (e is PatchException or IOException)
            {
                rejected.Add($"{dir.Substring(packagesDir.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)}: {e.Message}");
            }
        }
        return (best, rejected);
    }

    /// <summary>Numeric X.Y.Z order; a -suffix sorts before the same version without one.</summary>
    public static int CompareVersions(string a, string b)
    {
        static (int[] numbers, string? suffix) Parse(string v)
        {
            var parts = v.TrimStart('v').Split(['-'], 2);
            var numbers = parts[0].Split('.').Select(x => int.TryParse(x, out var n) ? n : 0).ToArray();
            return (numbers, parts.Length > 1 ? parts[1] : null);
        }
        var (pa, sa) = Parse(a);
        var (pb, sb) = Parse(b);
        for (var i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            var c = (i < pa.Length ? pa[i] : 0).CompareTo(i < pb.Length ? pb[i] : 0);
            if (c != 0) return c;
        }
        if (sa is null || sb is null)
            return (sa is null).CompareTo(sb is null);
        return string.CompareOrdinal(sa, sb);
    }
}
