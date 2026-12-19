using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using GalArc.Infrastructure.Progress;
using GalArc.Models.Database.Commons;
using GalArc.Models.Formats.Commons;

namespace GalArc.Models.Formats.Vinos;

internal class PKG : ArcFormat, IUnpackConfigurable
{
    public override string Name => "PKG";
    public override string Description => "Vinos Windows Player PKWARE Archive";

    private EncodingSchemeOptions<IReadOnlyDictionary<string, string>> CurrentUnpackOptions =>
        field ??= new(() =>
        {
            VinosScheme scheme = DatabaseManager.Get<VinosScheme>();
            List<SchemeChoice<IReadOnlyDictionary<string, string>>> choices = [];
            foreach ((string name, Dictionary<string, string> passwords) in scheme.KnownSchemes)
            {
                choices.Add(
                    SchemeSelector<IReadOnlyDictionary<string, string>>.Known(name, passwords)
                );
            }
            return choices;
        });
    public ArcOptions UnpackOptions => CurrentUnpackOptions;

    public override void Unpack(string filePath, string folderPath)
    {
        string password = null;
        CurrentUnpackOptions.Scheme.SelectedKey?.TryGetValue(
            Path.GetFileName(filePath),
            out password
        );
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

