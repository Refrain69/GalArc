using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace GalArc.Models.Database.Commons;

internal interface ISchemeFile<TSelf>
    where TSelf : class, ISchemeFile<TSelf>
{
    static abstract string FileName { get; }
    static abstract JsonTypeInfo<TSelf> TypeInfo { get; }
    static abstract TSelf CreateEmpty();
    void Normalize() { }
}

internal sealed class AgsScheme : ISchemeFile<AgsScheme>
{
    public sealed record AgsKey(byte Initial, byte Increment);

    public static string FileName => "Ags.json";
    public static JsonTypeInfo<AgsScheme> TypeInfo =>
        DatabaseSerializationContext.Default.AgsScheme;
    public static AgsScheme CreateEmpty() => new();

    public Dictionary<string, Dictionary<string, AgsKey>> KnownSchemes { get; set; } = [];

    public List<string> EncryptedArchives { get; set; } = [];

    [JsonIgnore]
    public HashSet<string> EncryptedArchiveSet { get; private set; } =
        new(StringComparer.OrdinalIgnoreCase);

    public bool IsEncryptedArchive(string archiveFileName) =>
        archiveFileName != null && EncryptedArchiveSet.Contains(archiveFileName);

    public void Normalize()
    {
        KnownSchemes ??= [];
        EncryptedArchives ??= [];
        EncryptedArchiveSet = new HashSet<string>(
            EncryptedArchives,
            StringComparer.OrdinalIgnoreCase
        );
        foreach (string game in KnownSchemes.Keys.ToList())
        {
            Dictionary<string, AgsKey> files = KnownSchemes[game];
            KnownSchemes[game] =
                files is null
                    ? new Dictionary<string, AgsKey>(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, AgsKey>(files, StringComparer.OrdinalIgnoreCase);
        }
    }
}

internal sealed class LightvnScheme : ISchemeFile<LightvnScheme>
{
    public static string FileName => "Lightvn.json";
    public static JsonTypeInfo<LightvnScheme> TypeInfo =>
        DatabaseSerializationContext.Default.LightvnScheme;
    public static LightvnScheme CreateEmpty() => new();

    public Dictionary<string, byte[]> KnownSchemes { get; set; } = [];

    public void Normalize() => KnownSchemes ??= [];
}

internal sealed class NpkScheme : ISchemeFile<NpkScheme>
{
    public static string FileName => "Npk.json";
    public static JsonTypeInfo<NpkScheme> TypeInfo =>
        DatabaseSerializationContext.Default.NpkScheme;
    public static NpkScheme CreateEmpty() => new();

    public Dictionary<string, byte[]> KnownSchemes { get; set; } = [];

    public void Normalize() => KnownSchemes ??= [];
}

internal sealed class Ns2Scheme : ISchemeFile<Ns2Scheme>
{
    public static string FileName => "Ns2.json";
    public static JsonTypeInfo<Ns2Scheme> TypeInfo =>
        DatabaseSerializationContext.Default.Ns2Scheme;
    public static Ns2Scheme CreateEmpty() => new();

    public Dictionary<string, string> KnownSchemes { get; set; } = [];

    public void Normalize() => KnownSchemes ??= [];
}

internal sealed class QlieScheme : ISchemeFile<QlieScheme>
{
    public static string FileName => "Qlie.json";
    public static JsonTypeInfo<QlieScheme> TypeInfo =>
        DatabaseSerializationContext.Default.QlieScheme;
    public static QlieScheme CreateEmpty() => new();

    public Dictionary<string, byte[]> KnownSchemes { get; set; } = [];

    public void Normalize() => KnownSchemes ??= [];
}

internal sealed class SeraphScheme : ISchemeFile<SeraphScheme>
{
    public static string FileName => "Seraph.json";
    public static JsonTypeInfo<SeraphScheme> TypeInfo =>
        DatabaseSerializationContext.Default.SeraphScheme;
    public static SeraphScheme CreateEmpty() => new();

    public List<long> KnownOffsets { get; set; } = [];

    public void Normalize() => KnownOffsets ??= [];
}

internal sealed class SiglusScheme : ISchemeFile<SiglusScheme>
{
    public static string FileName => "Siglus.json";
    public static JsonTypeInfo<SiglusScheme> TypeInfo =>
        DatabaseSerializationContext.Default.SiglusScheme;
    public static SiglusScheme CreateEmpty() => new();

    public Dictionary<string, byte[]> KnownSchemes { get; set; } = [];

    public void Normalize() => KnownSchemes ??= [];
}

internal sealed class VinosScheme : ISchemeFile<VinosScheme>
{
    public static string FileName => "Vinos.json";
    public static JsonTypeInfo<VinosScheme> TypeInfo =>
        DatabaseSerializationContext.Default.VinosScheme;
    public static VinosScheme CreateEmpty() => new();

    public Dictionary<string, Dictionary<string, string>> KnownSchemes { get; set; } = [];

    public void Normalize()
    {
        KnownSchemes ??= [];
        foreach (string game in KnownSchemes.Keys.ToList())
        {
            Dictionary<string, string> files = KnownSchemes[game];
            KnownSchemes[game] =
                files is null
                    ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(files, StringComparer.OrdinalIgnoreCase);
        }
    }
}
