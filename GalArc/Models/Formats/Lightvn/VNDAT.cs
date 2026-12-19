using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using GalArc.I18n;
using GalArc.Infrastructure.Progress;
using GalArc.Models.Database.Commons;
using GalArc.Models.Formats.Commons;
using GalArc.Models.Utils;

namespace GalArc.Models.Formats.Lightvn;

internal class VNDAT : MCDAT, IUnpackConfigurable
{
    public override string Name => "VNDAT";
    public override string Description => "LightVN VNDAT Archive";

    private LightvnVNDATUnpackOptions CurrentUnpackOptions => field ??= new();
    public ArcOptions UnpackOptions => CurrentUnpackOptions;

    public override void Unpack(string input, string output)
    {
        ZipFile.ExtractToDirectory(
            input,
            output,
            new ZipExtractionOptions
            {
                EntryNameEncoding = CurrentUnpackOptions.Encoding,
                OverwriteFiles = true,
            }
        );
        string[] files = Directory.GetFiles(output, "*", SearchOption.AllDirectories);
        ProgressManager.SetMax(files.Length);
        foreach (string file in files)
        {
            using FileStream fs = File.Open(file, FileMode.Open, FileAccess.ReadWrite);
            Decrypt(fs, CurrentUnpackOptions.Scheme.SelectedKey);
            ProgressManager.Progress();
        }
    }
}

internal partial class LightvnVNDATUnpackOptions : ArcOptions
{
    internal static readonly byte[] DefaultKey =
    [
        0x64,
        0x36,
        0x63,
        0x35,
        0x66,
        0x4B,
        0x49,
        0x33,
        0x47,
        0x67,
        0x42,
        0x57,
        0x70,
        0x5A,
        0x46,
        0x33,
        0x54,
        0x7A,
        0x36,
        0x69,
        0x61,
        0x33,
        0x6B,
        0x46,
        0x30,
    ];

    public SchemeSelector<byte[]> Scheme { get; } =
        new(() =>
        {
            LightvnScheme scheme = DatabaseManager.Get<LightvnScheme>();
            List<SchemeChoice<byte[]>> choices =
            [
                SchemeSelector<byte[]>.Default(GuiStrings.DefaultEncryption, DefaultKey),
            ];
            foreach ((string name, byte[] key) in scheme.KnownSchemes)
            {
                choices.Add(SchemeSelector<byte[]>.Known(name, key));
            }
            return choices;
        });

    [ObservableProperty]
    public partial IReadOnlyList<Encoding> Encodings { get; set; } = ArcEncoding.SupportedEncodings;

    [ObservableProperty]
    public partial Encoding Encoding { get; set; } = Encoding.UTF8;
}
