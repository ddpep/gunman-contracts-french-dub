using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace GcFr.Core;

/// <summary>Copies bytes of the player's file ("game") or writes bytes shipped in the package ("blob").</summary>
[DataContract]
public sealed class Op
{
    [DataMember(Name = "from", IsRequired = true)] public string From { get; set; } = "";
    [DataMember(Name = "offset", IsRequired = true)] public long Offset { get; set; }
    [DataMember(Name = "length", IsRequired = true)] public long Length { get; set; }
}

[DataContract]
public sealed class FilePatch
{
    [DataMember(Name = "path", IsRequired = true)] public string Path { get; set; } = "";
    [DataMember(Name = "size_in", IsRequired = true)] public long SizeIn { get; set; }
    [DataMember(Name = "sha256_in", IsRequired = true)] public string Sha256In { get; set; } = "";
    [DataMember(Name = "size_out", IsRequired = true)] public long SizeOut { get; set; }
    [DataMember(Name = "sha256_out", IsRequired = true)] public string Sha256Out { get; set; } = "";
    [DataMember(Name = "blob", IsRequired = true)] public string Blob { get; set; } = "";
    [DataMember(Name = "blob_size", IsRequired = true)] public long BlobSize { get; set; }
    [DataMember(Name = "blob_sha256", IsRequired = true)] public string BlobSha256 { get; set; } = "";
    [DataMember(Name = "ops", IsRequired = true)] public List<Op> Ops { get; set; } = [];
}

[DataContract]
public sealed class Package
{
    public const int SupportedFormat = 2;

    [DataMember(Name = "format", IsRequired = true)] public int Format { get; set; }
    [DataMember(Name = "name", IsRequired = true)] public string Name { get; set; } = "";
    [DataMember(Name = "version", IsRequired = true)] public string Version { get; set; } = "";
    [DataMember(Name = "files", IsRequired = true)] public List<FilePatch> Files { get; set; } = [];

    public static Package Load(string packageDir)
    {
        Package pkg;
        try
        {
            using var s = File.OpenRead(System.IO.Path.Combine(packageDir, "package.json"));
            pkg = (Package)new DataContractJsonSerializer(typeof(Package)).ReadObject(s)!;
        }
        catch (SerializationException e)
        {
            throw new PatchException("package.json is not valid: " + e.Message);
        }
        if (pkg.Format != SupportedFormat)
            throw new PatchException(
                $"package format {pkg.Format} is not supported (installer knows {SupportedFormat}): update the installer");
        pkg.Validate();
        return pkg;
    }

    void Validate()
    {
        foreach (var f in Files)
        {
            CheckRelative(f.Path);
            if (f.Blob.Length > 0) CheckRelative(f.Blob);
            foreach (var op in f.Ops)
            {
                var limit = op.From switch
                {
                    "game" => f.SizeIn,
                    "blob" => f.BlobSize,
                    _ => throw new PatchException($"{f.Path}: unknown op source '{op.From}'"),
                };
                if (op.Offset < 0 || op.Length <= 0 || op.Offset + op.Length > limit)
                    throw new PatchException($"{f.Path}: {op.From} op out of range at offset {op.Offset}");
            }
            var total = f.Ops.Sum(o => o.Length);
            if (total != f.SizeOut)
                throw new PatchException($"{f.Path}: ops give {total} bytes, package declares {f.SizeOut}");
        }
    }

    static void CheckRelative(string p)
    {
        if (System.IO.Path.IsPathRooted(p) || p.Replace('\\', '/').Split('/').Contains(".."))
            throw new PatchException($"path escapes its root: {p}");
    }
}

public sealed class PatchException(string message) : Exception(message);
