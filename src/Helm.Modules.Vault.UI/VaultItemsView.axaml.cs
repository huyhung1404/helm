using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Helm.Core.Ui;
using Helm.Modules.Vault.ViewModels;

namespace Helm.Modules.Vault.Ui;

/// <summary>
/// The unlocked vault: sections, search and add, the items, and the open item. Wide: the items on the left and the open
/// item beside them. Narrow (a phone): one at a time, the open item in place of the list.
/// </summary>
public partial class VaultItemsView : UserControl
{
    private bool _narrow;
    private ItemsViewModel? _items;

    public VaultItemsView() => AvaloniaXamlLoader.Load(this);

    /// <summary>A phone: one pane at a time. Set by the page from its width.</summary>
    public bool Narrow
    {
        get => _narrow;
        set
        {
            if (_narrow == value) return;
            _narrow = value;
            Apply();
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_items is not null) _items.PropertyChanged -= OnItemsChanged;
        _items = DataContext as ItemsViewModel;
        if (_items is not null) _items.PropertyChanged += OnItemsChanged;
        Apply();
    }

    private void OnItemsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ItemsViewModel.Detail)) Apply();
        else if (e.PropertyName == nameof(ItemsViewModel.Section)) Dispatcher.UIThread.Post(ShowSelectedSection, DispatcherPriority.Background);
    }

    private Control Pane(string name) => this.FindControl<Control>(name)!;

    /// <summary>Wide: both panes side by side. Narrow: the list, or the open item with Back.</summary>
    private void Apply()
    {
        var panes = this.FindControl<Grid>("Panes");
        if (panes is null) return;
        var list = Pane("ListPane");
        var detail = Pane("DetailPane");
        var back = Pane("BackButton");
        var open = _items?.Detail is not null;
        // A phone with an item open: the item has the page (Back returns to the sections and the list).
        Pane("SectionStrip").IsVisible = !(_narrow && open);
        // A phone shows the open item in place of the list; the PC picks the first item itself.
        if (_items is not null) _items.AutoSelectFirst = !_narrow;
        if (_narrow)
        {
            panes.ColumnDefinitions = ColumnDefinitions.Parse("*");
            Grid.SetColumn(detail, 0);
            var wasList = list.IsVisible;
            list.IsVisible = !open;
            detail.IsVisible = open;
            back.IsVisible = true;
            if (wasList == open) Motion.Enter(open ? detail : list);
        }
        else
        {
            panes.ColumnDefinitions = ColumnDefinitions.Parse("380,*");
            Grid.SetColumn(detail, 1);
            list.IsVisible = true;
            detail.IsVisible = true;
            back.IsVisible = false;
        }
    }

    /// <summary>The chosen section's chip in view (the trash, or a tag far along the strip, is off screen on a phone).</summary>
    private void ShowSelectedSection()
    {
        if (_items is null) return;
        var chip = Pane("SectionStrip").GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.DataContext is VaultSection s ? ReferenceEquals(s, _items.Section) : ReferenceEquals(_items.Section, _items.TrashSection) && Avalonia.Automation.AutomationProperties.GetName(b) == "Trash");
        chip?.BringIntoView();
    }

    /// <summary>Puts the caret in search, where the user types first.</summary>
    public void FocusSearch() => this.FindControl<TextBox>("SearchBox")?.Focus();
}
