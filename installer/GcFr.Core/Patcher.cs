using System.Security.Cryptography;

namespace GcFr.Core;

public enum FileState { Original, Installed, Unknown, Missing }

/// <summary>Applies a package to a game folder; package paths are relative to that folder.</summary>
public sealed class Patcher(string gameDir, string packageDir, Package package, Func<bool>? gameRunning = null)
{
    readonly Func<bool> gameRunning = gameRunning
        ?? (() => System.Diagnostics.Process.GetProcessesByName(
               Path.GetFileNameWithoutExtension(GameLocator.ExeName)).Length > 0);

    public const string BackupDir = "GC-FR-backups";
    const string TmpSuffix = ".gcfr-tmp";

    public IReadOnlyDictionary<string, FileState> Status()
    {
        var result = new Dictionary<string, FileState>();
        foreach (var f in package.Files)
        {
            var path = Target(f);
            if (!File.Exists(path)) { result[f.Path] = FileState.Missing; continue; }
            var sha = Sha256File(path);
            result[f.Path] = sha == f.Sha256Out ? FileState.Installed
                           : sha == f.Sha256In ? FileState.Original
                           : FileState.Unknown;
        }
        return result;
    }

    /// <summary>Builds every output next to its target, verifies it, then swaps all of them.</summary>
    public IReadOnlyList<string> Apply(Action<string>? log = null)
    {
        log ??= _ => { };
        RefuseIfRunning();
        var status = Status();
        var bad = status.Where(s => s.Value is FileState.Unknown or FileState.Missing).ToList();
        if (bad.Count > 0)
            throw new PatchException("unrecognised game files, nothing written: "
                                     + string.Join(", ", bad.Select(b => $"{b.Key} ({b.Value})")));

        var todo = package.Files.Where(f => status[f.Path] == FileState.Original).ToList();
        var built = new List<(FilePatch f, string tmp)>();
        try
        {
            foreach (var f in todo)
            {
                log($"build {f.Path}");
                built.Add((f, Build(f)));
            }
            foreach (var (f, tmp) in built)
            {
                var target = Target(f);
                var backup = Path.Combine(gameDir, BackupDir, f.Path);
                if (!File.Exists(backup))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Copy(target, backup);
                }
                if (Sha256File(backup) != f.Sha256In)
                    throw new PatchException($"backup of {f.Path} does not match the original version");
                File.Replace(tmp, target, null);
                log($"installed {f.Path}");
            }
        }
        finally
        {
            foreach (var (_, tmp) in built)
                if (File.Exists(tmp)) File.Delete(tmp);
        }
        return todo.Select(f => f.Path).ToList();
    }

    public IReadOnlyList<string> Restore()
    {
        RefuseIfRunning();
        var restored = new List<string>();
        foreach (var f in package.Files)
        {
            var backup = Path.Combine(gameDir, BackupDir, f.Path);
            if (!File.Exists(backup)) continue;
            if (Sha256File(backup) != f.Sha256In)
                throw new PatchException($"backup of {f.Path} does not match the original version, left untouched");
            File.Copy(backup, Target(f), overwrite: true);
            restored.Add(f.Path);
        }
        return restored;
    }

    void RefuseIfRunning()
    {
        if (gameRunning())
            throw new PatchException("the game is running, close it first");
    }

    string Target(FilePatch f) => Path.Combine(gameDir, f.Path);

    string Build(FilePatch f)
    {
        var tmp = Target(f) + TmpSuffix;
        try
        {
            Write(f, tmp);
        }
        catch
        {
            File.Delete(tmp);
            throw;
        }
        return tmp;
    }

    void Write(FilePatch f, string tmp)
    {
        var blob = f.Blob.Length == 0 ? [] : File.ReadAllBytes(Path.Combine(packageDir, f.Blob));
        if (blob.LongLength != f.BlobSize || Sha256(blob) != f.BlobSha256)
            throw new PatchException($"package data {f.Blob} is corrupted");
        using var src = File.OpenRead(Target(f));
        using var dst = File.Create(tmp);
        using var hash = SHA256.Create();
        foreach (var op in f.Ops)
        {
            if (op.From == "blob")
            {
                dst.Write(blob, (int)op.Offset, (int)op.Length);
                hash.TransformBlock(blob, (int)op.Offset, (int)op.Length, null, 0);
                continue;
            }
            src.Seek(op.Offset, SeekOrigin.Begin);
            Copy(src, dst, hash, op.Length);
        }
        hash.TransformFinalBlock([], 0, 0);
        if (dst.Length != f.SizeOut || Hex(hash.Hash!) != f.Sha256Out)
            throw new PatchException($"{f.Path}: result does not match the package checksum");
    }

    static void Copy(Stream src, Stream dst, HashAlgorithm hash, long count)
    {
        var buf = new byte[1 << 20];
        while (count > 0)
        {
            var n = src.Read(buf, 0, (int)Math.Min(buf.Length, count));
            if (n == 0) throw new EndOfStreamException();
            dst.Write(buf, 0, n);
            hash.TransformBlock(buf, 0, n, null, 0);
            count -= n;
        }
    }

    public static string Sha256File(string path)
    {
        using var s = File.OpenRead(path);
        using var h = SHA256.Create();
        return Hex(h.ComputeHash(s));
    }

    static string Sha256(byte[] b)
    {
        using var h = SHA256.Create();
        return Hex(h.ComputeHash(b));
    }

    static string Hex(byte[] b) => BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
}
