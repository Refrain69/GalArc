using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GalArc.Models.Database.Commons;

internal enum SchemeSelectionMode
{
    None,
    Default,
    TryAll,
    Known,
}

internal record SchemeChoice(SchemeSelectionMode Mode, string Id, string DisplayName)
{
    public override string ToString() => DisplayName;
}

internal sealed record SchemeChoice<TKey>(
    SchemeSelectionMode Mode,
    string Id,
    string DisplayName,
    TKey Key
) : SchemeChoice(Mode, Id, DisplayName);

internal interface ISchemeSelector : INotifyPropertyChanged
{
    IReadOnlyList<SchemeChoice> Choices { get; }
    SchemeChoice SelectedChoice { get; set; }
}

internal sealed partial class SchemeSelector<TKey> : ObservableObject, ISchemeSelector
{
    private readonly Func<IReadOnlyList<SchemeChoice<TKey>>> _builder;

    public SchemeSelector(Func<IReadOnlyList<SchemeChoice<TKey>>> builder)
    {
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
        DatabaseManager.Reloaded += OnDatabaseReloaded;
        Refresh();
    }

    [ObservableProperty]
    public partial IReadOnlyList<SchemeChoice> Choices { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedMode))]
    [NotifyPropertyChangedFor(nameof(SelectedKey))]
    [NotifyPropertyChangedFor(nameof(IsNone))]
    [NotifyPropertyChangedFor(nameof(IsDefault))]
    [NotifyPropertyChangedFor(nameof(IsTryAll))]
    public partial SchemeChoice SelectedChoice { get; set; }

    public SchemeSelectionMode SelectedMode => SelectedChoice?.Mode ?? SchemeSelectionMode.None;

    public TKey SelectedKey => SelectedChoice is SchemeChoice<TKey> choice ? choice.Key : default;

    public bool IsNone => SelectedMode == SchemeSelectionMode.None;
    public bool IsDefault => SelectedMode == SchemeSelectionMode.Default;
    public bool IsTryAll => SelectedMode == SchemeSelectionMode.TryAll;

    public static SchemeChoice<TKey> None(string displayName, TKey key = default) =>
        new(SchemeSelectionMode.None, "__none__", displayName, key);

    public static SchemeChoice<TKey> Default(string displayName, TKey key = default) =>
        new(SchemeSelectionMode.Default, "__default__", displayName, key);

    public static SchemeChoice<TKey> TryAll(string displayName, TKey key = default) =>
        new(SchemeSelectionMode.TryAll, "__try_all__", displayName, key);

    public static SchemeChoice<TKey> Known(string id, TKey key) =>
        new(SchemeSelectionMode.Known, id, id, key);

    public void Refresh()
    {
        SchemeChoice previous = SelectedChoice;
        IReadOnlyList<SchemeChoice<TKey>> built = _builder() ?? [];
        Choices = built;
        if (built.Count == 0)
        {
            SelectedChoice = null;
            return;
        }
        if (previous != null)
        {
            SchemeChoice<TKey> matched = built.FirstOrDefault(c =>
                c.Mode == previous.Mode
                && string.Equals(c.Id, previous.Id, StringComparison.Ordinal)
            );
            if (matched != null)
            {
                SelectedChoice = matched;
                return;
            }
        }
        SelectedChoice = built[0];
    }

    private void OnDatabaseReloaded(object sender, EventArgs e) => Refresh();
}
