using System;
using System.Collections.Generic;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using GalArc.Models.Database.Commons;
using GalArc.Models.Utils;

namespace GalArc.Models.Formats.Commons;

[OptionView(typeof(ScriptDecryptWidget))]
internal sealed partial class ScriptDecryptOptions : ArcOptions
{
    [ObservableProperty]
    public partial bool DecryptScripts { get; set; } = true;
}

[OptionView(typeof(ScriptEncryptWidget))]
internal sealed partial class ScriptEncryptOptions : ArcOptions
{
    [ObservableProperty]
    public partial bool EncryptScripts { get; set; } = true;
}

[OptionView(typeof(EncodingWidget))]
internal sealed partial class EncodingOptions : ArcOptions
{
    public IReadOnlyList<Encoding> Encodings { get; } = ArcEncoding.SupportedEncodings;

    [ObservableProperty]
    public partial Encoding Encoding { get; set; } = Encoding.UTF8;
}

[OptionView(typeof(VersionWidget))]
internal abstract class VersionOptions : ArcOptions
{
    public abstract IReadOnlyList<object> VersionItems { get; }
    public abstract object SelectedVersionItem { get; set; }
}

internal sealed partial class IntVersionOptions : VersionOptions
{
    public IntVersionOptions(IReadOnlyList<int> versions, int defaultVersion)
    {
        Versions = versions;
        object[] items = new object[versions.Count];
        for (int i = 0; i < versions.Count; i++)
        {
            items[i] = versions[i];
        }
        VersionItems = items;
        Version = defaultVersion;
    }

    public IReadOnlyList<int> Versions { get; }
    public override IReadOnlyList<object> VersionItems { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedVersionItem))]
    public partial int Version { get; set; }

    public override object SelectedVersionItem
    {
        get => Version;
        set
        {
            if (value is int version)
            {
                Version = version;
            }
        }
    }
}

internal sealed partial class StringVersionOptions : VersionOptions
{
    public StringVersionOptions(IReadOnlyList<string> versions, string defaultVersion)
    {
        Versions = versions;
        object[] items = new object[versions.Count];
        for (int i = 0; i < versions.Count; i++)
        {
            items[i] = versions[i];
        }
        VersionItems = items;
        Version = defaultVersion;
    }

    public IReadOnlyList<string> Versions { get; }
    public override IReadOnlyList<object> VersionItems { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedVersionItem))]
    public partial string Version { get; set; }

    public override object SelectedVersionItem
    {
        get => Version;
        set
        {
            if (value is string version)
            {
                Version = version;
            }
        }
    }
}

[OptionView(typeof(ScriptEncryptVersionWidget))]
internal sealed partial class ScriptEncryptVersionOptions(
    IReadOnlyList<int> versions,
    int defaultVersion,
    bool encryptScripts = true
) : ArcOptions
{
    public IReadOnlyList<int> Versions { get; } = versions;

    [ObservableProperty]
    public partial int Version { get; set; } = defaultVersion;

    [ObservableProperty]
    public partial bool EncryptScripts { get; set; } = encryptScripts;
}

[OptionView(typeof(SchemeOnlyWidget))]
internal abstract class SchemeOnlyOptions : ArcOptions
{
    public abstract ISchemeSelector SchemeSource { get; }
}

internal sealed class SchemeOnlyOptions<TKey>(
    Func<IReadOnlyList<SchemeChoice<TKey>>> builder
) : SchemeOnlyOptions
{
    public SchemeSelector<TKey> Scheme { get; } = new(builder);
    public override ISchemeSelector SchemeSource => Scheme;
}

[OptionView(typeof(EncodingSchemeWidget))]
internal abstract partial class EncodingSchemeOptions : ArcOptions
{
    public IReadOnlyList<Encoding> Encodings { get; } = ArcEncoding.SupportedEncodings;

    [ObservableProperty]
    public partial Encoding Encoding { get; set; } = Encoding.UTF8;

    public abstract ISchemeSelector SchemeSource { get; }
}

internal sealed class EncodingSchemeOptions<TKey>(
    Func<IReadOnlyList<SchemeChoice<TKey>>> builder
) : EncodingSchemeOptions
{
    public SchemeSelector<TKey> Scheme { get; } = new(builder);
    public override ISchemeSelector SchemeSource => Scheme;
}
