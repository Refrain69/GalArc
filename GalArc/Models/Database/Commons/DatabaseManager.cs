using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using GalArc.Infrastructure.Logging;
using GalArc.Infrastructure.Settings;

namespace GalArc.Models.Database.Commons;

internal enum SchemeLoadStatus
{
    Loaded,
    FallbackDefault,
    Missing,
    Error,
}

internal sealed record SchemeLoadResult<T>(
    T Data,
    SchemeLoadStatus Status,
    string ResolvedPath,
    string ErrorMessage = null
);

internal static class DatabaseManager
{
    public static readonly string DefaultPath = Path.Combine(AppContext.BaseDirectory, "Database");

    public static bool IsDesignMode { get; set; }

    public static event EventHandler Reloaded;

    private static readonly ConcurrentDictionary<Type, object> _schemeCache = new();
    private static readonly ConcurrentDictionary<string, Lazy<IReadOnlyList<string>>> _listCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static SchemeLoadResult<T> GetEntry<T>()
        where T : class, ISchemeFile<T>
    {
        if (IsDesignMode)
        {
            return new SchemeLoadResult<T>(T.CreateEmpty(), SchemeLoadStatus.Missing, null);
        }
        Lazy<SchemeLoadResult<T>> lazy = (Lazy<SchemeLoadResult<T>>)
            _schemeCache.GetOrAdd(
                typeof(T),
                static _ => new Lazy<SchemeLoadResult<T>>(
                    LoadSchemeEntry<T>,
                    LazyThreadSafetyMode.ExecutionAndPublication
                )
            );
        return lazy.Value;
    }

    public static T Get<T>()
        where T : class, ISchemeFile<T> => GetEntry<T>().Data;

    public static IReadOnlyList<string> GetList(string name)
    {
        if (IsDesignMode || string.IsNullOrWhiteSpace(name))
        {
            return [];
        }
        Lazy<IReadOnlyList<string>> lazy = _listCache.GetOrAdd(
            name,
            static listName => new Lazy<IReadOnlyList<string>>(
                () => LoadListCore(listName),
                LazyThreadSafetyMode.ExecutionAndPublication
            )
        );
        return lazy.Value;
    }

    /// <summary>
    /// Clears cached schemes and lists, then notifies subscribers. Invoke on the UI thread when UI options are bound.
    /// </summary>
    public static void Reload()
    {
        _schemeCache.Clear();
        _listCache.Clear();
        Reloaded?.Invoke(null, EventArgs.Empty);
    }

    // Temporary bridge removed once all format options migrate to SchemeSelector.
    public static T LoadScheme<T>(JsonTypeInfo<T> _)
        where T : class, ISchemeFile<T> => Get<T>();

    // Temporary bridge removed once NekoPack migrates to GetList.
    public static void LoadList(string name, Action<string> action)
    {
        foreach (string line in GetList(name))
        {
            action(line);
        }
    }

    private static (string Path, SchemeLoadStatus Status) ResolveFilePath(string fileName)
    {
        string configuredDir = string.IsNullOrWhiteSpace(SettingsManager.Settings.DatabasePath)
            ? DefaultPath
            : SettingsManager.Settings.DatabasePath;
        string configuredPath = Path.Combine(configuredDir, fileName);
        if (File.Exists(configuredPath))
        {
            return (configuredPath, SchemeLoadStatus.Loaded);
        }
        string fullConfiguredDir = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(configuredDir)
        );
        string fullDefaultDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(DefaultPath));
        StringComparison cmp = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!string.Equals(fullConfiguredDir, fullDefaultDir, cmp))
        {
            string defaultFilePath = Path.Combine(DefaultPath, fileName);
            if (File.Exists(defaultFilePath))
            {
                Logger.Warning(
                    $"File not found: {configuredPath}. Falling back to default path: {defaultFilePath}"
                );
                return (defaultFilePath, SchemeLoadStatus.FallbackDefault);
            }
        }
        Logger.Warning($"File not found: {configuredPath}.");
        return (null, SchemeLoadStatus.Missing);
    }

    private static SchemeLoadResult<T> LoadSchemeEntry<T>()
        where T : class, ISchemeFile<T>
    {
        (string filePath, SchemeLoadStatus status) = ResolveFilePath(T.FileName);
        if (filePath is null)
        {
            return new SchemeLoadResult<T>(T.CreateEmpty(), status, null);
        }
        try
        {
            using FileStream fs = File.OpenRead(filePath);
            T scheme = JsonSerializer.Deserialize(fs, T.TypeInfo);
            if (scheme is null)
            {
                Logger.Error(
                    $"Failed to deserialize {filePath} into {typeof(T).Name}. Using empty scheme."
                );
                return new SchemeLoadResult<T>(
                    T.CreateEmpty(),
                    SchemeLoadStatus.Error,
                    filePath,
                    "Deserialized value was null."
                );
            }
            scheme.Normalize();
            return new SchemeLoadResult<T>(scheme, status, filePath);
        }
        catch (Exception ex)
        {
            Logger.Error($"Error loading scheme {typeof(T).Name} from {filePath}: {ex.Message}");
            return new SchemeLoadResult<T>(
                T.CreateEmpty(),
                SchemeLoadStatus.Error,
                filePath,
                ex.Message
            );
        }
    }

    private static IReadOnlyList<string> LoadListCore(string name)
    {
        (string filePath, _) = ResolveFilePath($"{name}.lst");
        if (filePath is null)
        {
            return [];
        }
        try
        {
            List<string> items = [];
            using StreamReader sr = new(filePath);
            string line;
            while ((line = sr.ReadLine()) != null)
            {
                string trimmed = line.Trim();
                if (trimmed.Length > 0)
                {
                    items.Add(trimmed);
                }
            }
            return items;
        }
        catch (Exception ex)
        {
            Logger.Error($"Error loading list {name} from {filePath}: {ex.Message}");
            return [];
        }
    }
}
