using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using GalArc.Infrastructure.Progress;
using GalArc.Models.Database.Commons;
using GalArc.Models.Formats.Commons;
using GalArc.Models.Utils;

namespace GalArc.Models.Formats.Vinos;

internal class PKG : ArcFormat, IUnpackConfigurable
{
    public override string Name => "PKG";
    public override string Description => "Vinos Windows Player PKWARE Archive";

    private VinosPKGUnpackOptions CurrentUnpackOptions => field ??= new();
    public ArcOptions UnpackOptions => CurrentUnpackOptions;

    public override void Unpack(string filePath, string folderPath)
    {
        string password = null;
        CurrentUnpackOptions.SelectedKey?.TryGetValue(Path.GetFileName(filePath), out password);
        ProgressManager.SetMax(1);
        ZipFile.ExtractToDirectory(
            filePath,
            folderPath,
            new ZipExtractionOptions
            {
                EntryNameEncoding = CurrentUnpackOptions.Encoding,
                Password = password.AsMemory(),
                OverwriteFiles = true,
            }
        );
        ProgressManager.Progress();
    }
}

internal partial class VinosPKGUnpackOptions : ArcOptions
{
    public readonly VinosScheme Scheme;

    public VinosPKGUnpackOptions()
    {
        if (Design.IsDesignMode)
            return;
        Scheme = DatabaseManager.LoadScheme(DatabaseSerializationContext.Default.VinosScheme);
        if (Scheme?.KnownSchemes != null)
        {
            KnownSchemes = Scheme.KnownSchemes;
            SelectedKey = KnownSchemes.Values.FirstOrDefault();
        }
    }

    [ObservableProperty]
    public partial IReadOnlyList<Encoding> Encodings { get; set; } = ArcEncoding.SupportedEncodings;

    [ObservableProperty]
    public partial Encoding Encoding { get; set; } = Encoding.UTF8;

    [ObservableProperty]
    public partial IReadOnlyDictionary<
        string,
        Dictionary<string, string>
    > KnownSchemes { get; set; } = new Dictionary<string, Dictionary<string, string>>();

    [ObservableProperty]
    public partial Dictionary<string, string> SelectedKey { get; set; }
}
