using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Torray.App;

public partial class FlyoutWindow : Window, IFlyoutDialogs
{
    private const double DefaultHeight = 600;
    private const double EdgeMargin = 12;
    private const long ReopenGuardMilliseconds = 300;

    private readonly FlyoutViewModel _viewModel;
    private bool _allowClose;
    private bool _dialogOpen;
    private long _hiddenAt;

    public FlyoutWindow(FlyoutViewModel viewModel, bool hideOnDeactivate)
    {
        InitializeComponent();
        _viewModel = viewModel;
        viewModel.Dialogs = this;
        DataContext = viewModel;
        HideOnDeactivate = hideOnDeactivate;
        SourceInitialized += (_, _) => RoundCorners();
    }

    public bool HideOnDeactivate { get; set; }

    // Connection changes wait while a flyout dialog is open, so a pending remove cannot hit a different server.
    public bool IsDialogOpen => _dialogOpen;

    public bool ConfirmDeleteData(string torrentName, string size)
    {
        var dialog = new RemoveTorrentWindow(torrentName, size) { Owner = this };
        return ShowOwnedDialog(() => dialog.ShowDialog()) == true;
    }

    public bool ConfirmDeleteDataMany(IReadOnlyList<RemoveTorrentWindow.TargetItem> targets)
    {
        var dialog = new RemoveTorrentWindow(targets) { Owner = this };
        return ShowOwnedDialog(() => dialog.ShowDialog()) == true;
    }

    public IReadOnlyList<string> PickTorrentFiles()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = Strings.Get("TorrentFileFilter"), Multiselect = true };
        return ShowOwnedDialog(() => dialog.ShowDialog(this)) == true ? dialog.FileNames : [];
    }

    public void ShowDetails(TorrentDetailsViewModel details)
    {
        var dialog = new TorrentDetailsWindow(details) { Owner = this };
        ShowOwnedDialog(() => dialog.ShowDialog());
    }

    public void Toggle()
    {
        if (IsVisible)
        {
            HideFlyout();
            return;
        }

        // Clicking the tray icon deactivates the flyout before the click arrives; without this guard
        // that same click would immediately reopen it.
        if (Environment.TickCount64 - _hiddenAt < ReopenGuardMilliseconds)
        {
            return;
        }

        ShowNearTray();
    }

    public void ShowNearTray()
    {
        PositionNearTray();
        Show();
        Activate();
    }

    public void AllowClose()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (HideOnDeactivate && !_dialogOpen && !_viewModel.IsPinned)
        {
            HideFlyout();
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HideFlyout();
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Alt+F4 must only hide the flyout; a closed WPF window cannot be shown again.
        if (!_allowClose)
        {
            e.Cancel = true;
            HideFlyout();
        }

        base.OnClosing(e);
    }

    private void HideFlyout()
    {
        _viewModel.IsPinned = false;
        Hide();
        _hiddenAt = Environment.TickCount64;
    }

    // A dialog owned by the flyout deactivates it; without this the flyout would vanish behind its own dialog.
    private bool? ShowOwnedDialog(Func<bool?> show)
    {
        _dialogOpen = true;
        try
        {
            return show();
        }
        finally
        {
            _dialogOpen = false;
            Activate();
        }
    }

    private static string[] GetTorrentFiles(IDataObject data) =>
        data.GetData(DataFormats.FileDrop) is string[] files
            ? [.. files.Where(f => f.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase))]
            : [];

    private static string? GetDroppedText(IDataObject data) =>
        data.GetDataPresent(DataFormats.UnicodeText) ? data.GetData(DataFormats.UnicodeText) as string : null;

    private void OnDragOver(object sender, DragEventArgs e)
    {
        var supported = GetTorrentFiles(e.Data).Length > 0
            || GetDroppedText(e.Data)?.TrimStart().StartsWith("magnet:", StringComparison.OrdinalIgnoreCase) == true;
        e.Effects = supported && _viewModel.IsConfigured ? DragDropEffects.Copy : DragDropEffects.None;
        DropOverlay.Visibility = e.Effects == DragDropEffects.Copy ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    private void OnDragLeave(object sender, DragEventArgs e) => DropOverlay.Visibility = Visibility.Collapsed;

    private async void OnDrop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (!_viewModel.IsConfigured)
        {
            return;
        }

        var files = GetTorrentFiles(e.Data);
        if (files.Length > 0)
        {
            await _viewModel.AddFilesAsync(files);
        }
        else if (GetDroppedText(e.Data) is { } text)
        {
            await _viewModel.AddMagnetFromTextAsync(text);
        }
    }

    // Placement works in physical pixels of the monitor under the cursor (where the tray icon was clicked), so the
    // flyout lands correctly on any monitor regardless of each monitor's scaling. The taskbar edge is wherever the
    // working area is inset from the screen bounds; the tray sits at the far end of a horizontal taskbar and at the
    // bottom of a vertical one.
    private void PositionNearTray() => PositionNear(Forms.Cursor.Position);

    private void PositionNear(System.Drawing.Point cursor)
    {
        var screen = Forms.Screen.FromPoint(cursor);
        var work = screen.WorkingArea;
        var bounds = screen.Bounds;
        Native.GetDpiForMonitor(Native.MonitorFromPoint(new Native.Point(cursor.X, cursor.Y), 2), 0, out var dpi, out _);
        var scale = dpi / 96.0;

        var margin = (int)Math.Round(EdgeMargin * scale);
        var width = (int)Math.Round(Width * scale);
        var height = (int)Math.Min(Math.Round(DefaultHeight * scale), work.Height - 2 * margin);
        var x = work.Left > bounds.Left ? work.Left + margin : work.Right - width - margin;
        var y = work.Top > bounds.Top ? work.Top + margin : work.Bottom - height - margin;

        var handle = new WindowInteropHelper(this).EnsureHandle();
        Native.SetWindowPos(handle, 0, x, y, width, height, Native.NoZOrder | Native.NoActivate);
    }

    // A borderless window gets square corners by default; Windows 11 rounds them on request like other flyouts.
    private void RoundCorners()
    {
        var preference = Native.CornerRound;
        _ = Native.DwmSetWindowAttribute(
            new WindowInteropHelper(this).Handle, Native.WindowCornerPreference, ref preference, sizeof(int));
    }

    private static class Native
    {
        public const uint NoZOrder = 0x0004;
        public const uint NoActivate = 0x0010;
        public const int WindowCornerPreference = 33;
        public const int CornerRound = 2;

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

        public record struct Point(int X, int Y);

        [DllImport("user32.dll")]
        public static extern nint MonitorFromPoint(Point point, uint flags);

        [DllImport("shcore.dll")]
        public static extern int GetDpiForMonitor(nint monitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
    }

    private void OnAboutClick(object sender, RoutedEventArgs e) => App.ShowAbout();

    private void OnConnectionClick(object sender, RoutedEventArgs e) => ((App)System.Windows.Application.Current).ShowConnection();

    private void OnWatchFoldersClick(object sender, RoutedEventArgs e) => ((App)System.Windows.Application.Current).ShowWatchFolders();

    private void OnSettingsClick(object sender, RoutedEventArgs e) => ((App)System.Windows.Application.Current).ShowSettings();

    private void OnMenuClick(object sender, RoutedEventArgs e) => OpenMenu(
        MenuButton,
        MenuItem("FlyoutMenuConnection", (_, _) => OnConnectionClick(this, e)),
        MenuItem("FlyoutMenuWatchFolders", OnWatchFoldersClick),
        MenuItem("FlyoutMenuSettings", OnSettingsClick),
        new Separator(),
        MenuItem("FlyoutMenuAbout", OnAboutClick));

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TorrentItemViewModel item } button)
        {
            OpenRowMenu(button, item);
        }
    }

    private void OnRowRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not ListBoxItem { DataContext: TorrentItemViewModel item } row)
        {
            return;
        }

        // Inside a multi-selection the right click acts on the whole selection, like other list apps.
        if (ItemsControl.ItemsControlFromItemContainer(row) is ListBox { SelectedItems.Count: > 1 } list)
        {
            OpenSelectionMenu(row, list.SelectedItems.OfType<TorrentItemViewModel>().ToList(), PlacementMode.MousePoint);
        }
        else
        {
            OpenRowMenu(row, item, PlacementMode.MousePoint);
        }

        e.Handled = true;
    }

    // Batch entries for a multi-selection; counts are part of the header so the target stays clear.
    private void OpenSelectionMenu(FrameworkElement target, IReadOnlyList<TorrentItemViewModel> selection, PlacementMode placement)
    {
        var count = selection.Count;
        var delete = FormatMenuItem(Strings.Format("SelectionDeleteData", count), (_, _) => _viewModel.DeleteSelectedWithDataCommand.Execute(selection));
        delete.Foreground = (System.Windows.Media.Brush)FindResource("SystemFillColorCriticalBrush");
        OpenMenu(
            target,
            placement,
            FormatMenuItem(Strings.Format("SelectionPause", count), (_, _) => _viewModel.PauseSelectedCommand.Execute(selection)),
            FormatMenuItem(Strings.Format("SelectionStart", count), (_, _) => _viewModel.StartSelectedCommand.Execute(selection)),
            new Separator(),
            FormatMenuItem(Strings.Format("SelectionRemove", count), (_, _) => _viewModel.RemoveSelectedCommand.Execute(selection)),
            delete);
    }

    private static MenuItem FormatMenuItem(string header, RoutedEventHandler click)
    {
        var item = new MenuItem { Header = header };
        item.Click += click;
        return item;
    }

    // The target set comes from the rows the ListBox actually reports as selected, so items hidden by
    // a live filter never join a batch action.
    private List<TorrentItemViewModel> GetSelectedItems() => TorrentList.SelectedItems.OfType<TorrentItemViewModel>().ToList();

    // Removing keeps the files and sits apart from the destructive delete, which always asks first.
    private void OpenRowMenu(FrameworkElement target, TorrentItemViewModel item, PlacementMode placement = PlacementMode.Bottom)
    {
        var selected = GetSelectedItems();
        if (selected.Count > 1 && selected.Contains(item))
        {
            // A right-click does not change the selection, so batch actions only apply when the row itself
            // is part of the multi-selection; otherwise the single-item menu stays authoritative.
            var deleteMany = MenuItem("TorrentDeleteData", (_, _) => _viewModel.DeleteSelectedWithDataCommand.Execute(selected));
            deleteMany.Foreground = (System.Windows.Media.Brush)FindResource("SystemFillColorCriticalBrush");
            OpenMenu(
                target,
                placement,
                MenuItem("TorrentStart", (_, _) => _viewModel.StartSelectedCommand.Execute(selected)),
                MenuItem("TorrentPause", (_, _) => _viewModel.PauseSelectedCommand.Execute(selected)),
                new Separator(),
                MenuItem("TorrentRemove", (_, _) => _viewModel.RemoveSelectedCommand.Execute(selected)),
                deleteMany);
            return;
        }

        var delete = MenuItem("TorrentDeleteData", (_, _) => _viewModel.DeleteWithDataCommand.Execute(item));
        delete.Foreground = (System.Windows.Media.Brush)FindResource("SystemFillColorCriticalBrush");
        OpenMenu(
            target,
            placement,
            MenuItem("TorrentDetails", (_, _) => _viewModel.ShowDetailsCommand.Execute(item)),
            MenuItem("TorrentCopyName", (_, _) => CopyName(item)),
            new Separator(),
            MenuItem("TorrentRemove", (_, _) => _viewModel.RemoveCommand.Execute(item)),
            delete);
    }

    private void CopyName(TorrentItemViewModel item)
    {
        try
        {
            Clipboard.SetText(item.Name);
            _viewModel.SetNotice(Strings.Get("NoticeNameCopied"), isError: false);
        }
        catch (COMException)
        {
            _viewModel.SetNotice(Strings.Get("NoticeCopyFailed"), isError: true);
        }
    }

    private static MenuItem MenuItem(string headerKey, RoutedEventHandler click)
    {
        var item = new MenuItem { Header = Strings.Get(headerKey) };
        item.Click += click;
        return item;
    }

    private void OpenMenu(FrameworkElement target, params Control[] items) =>
        OpenMenu(target, PlacementMode.Bottom, items);

    private void OpenMenu(FrameworkElement target, PlacementMode placement, params Control[] items)
    {
        var menu = NewMenu(target, placement);
        foreach (var item in items)
        {
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    // A context menu inherits the font of its target; icon buttons would turn the menu text into glyphs.
    private ContextMenu NewMenu(FrameworkElement target, PlacementMode placement) =>
        new() { PlacementTarget = target, Placement = placement, FontFamily = FontFamily };

    private void OnServerMenuClick(object sender, RoutedEventArgs e)
    {
        var app = (App)System.Windows.Application.Current;
        var menu = NewMenu(ServerMenuButton, PlacementMode.Bottom);
        foreach (var (connection, isActive) in app.Servers)
        {
            var item = new MenuItem { Header = connection.GetDisplayName(), IsCheckable = true, IsChecked = isActive };
            item.Click += (_, _) => app.SwitchServer(connection.Id);
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        var add = new MenuItem { Header = Strings.Get("TrayAddServer") };
        add.Click += (_, _) => app.ShowConnection(addNew: true);
        menu.Items.Add(add);
        menu.IsOpen = true;
    }

    // The selection lives in the list; the view model mirrors it so the batch commands have one source.
    private void OnTorrentSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox list)
        {
            _viewModel.UpdateSelection(list.SelectedItems.OfType<TorrentItemViewModel>().ToList());
        }
    }

    // Guards against the selection change feeding back into the checkbox through the one-way binding.
    private bool _applyingCheckBox;

    private void OnSelectionCheckBoxChecked(object sender, RoutedEventArgs e) => ApplyCheckBoxSelection(sender);

    private void OnSelectionCheckBoxUnchecked(object sender, RoutedEventArgs e) => ApplyCheckBoxSelection(sender);

    // The checkbox mirrors the row selection; here the click drives the list selection instead, so Ctrl/Shift-click
    // and the checkbox never disagree. Checking replaces the selection unless Ctrl is held, like a plain click.
    private void ApplyCheckBoxSelection(object sender)
    {
        if (_applyingCheckBox
            || sender is not CheckBox { DataContext: TorrentItemViewModel item } checkBox
            || FindAncestor<ListBoxItem>(checkBox) is not ListBoxItem row
            || ItemsControl.ItemsControlFromItemContainer(row) is not ListBox list)
        {
            return;
        }

        // ItemsControlFromItemContainer only resolves generated containers, never elements inside the item
        // template; passing the checkbox itself always yielded null and silently dropped every checkbox click,
        // so the ListBox must come from the row container found above.
        // List-side changes (row click, Shift range, filter change, container recycling) reach the checkbox
        // through the one-way binding, so IsChecked and IsSelected already match. Only a real click leaves them
        // out of sync, and only that case may feed back into the selection; without this check a binding-driven
        // Checked event would run the plain-click branch and clear the selection mid Ctrl/Shift operation.
        if (checkBox.IsChecked == row.IsSelected)
        {
            return;
        }

        _applyingCheckBox = true;
        try
        {
            if (checkBox.IsChecked == true)
            {
                if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                {
                    list.SelectedItems.Clear();
                }

                if (!list.SelectedItems.Contains(item))
                {
                    list.SelectedItems.Add(item);
                }
            }
            else
            {
                list.SelectedItems.Remove(item);
            }
        }
        finally
        {
            _applyingCheckBox = false;
        }
    }

    // A filter change invalidates the previous selection; the batch commands must not act on hidden rows.
    private void OnFilterSelectionChanged(object sender, SelectionChangedEventArgs e) => TorrentList.SelectedItems.Clear();

    // Walks up the visual tree from an element inside the row template to its nearest ancestor of type T.
    private static T? FindAncestor<T>(DependencyObject source) where T : DependencyObject
    {
        var parent = VisualTreeHelper.GetParent(source);
        while (parent is not null)
        {
            if (parent is T found)
            {
                return found;
            }

            parent = VisualTreeHelper.GetParent(parent);
        }

        return null;
    }

    // Row actions without a mouse: Space or Enter pauses/resumes, Delete removes and keeps the files,
    // Shift+Delete deletes the files after confirmation, the menu key opens the row menu.
    // With several rows selected, Space/Enter/Delete/Shift+Delete apply to the whole selection instead.
    private void OnTorrentListKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is ListBox { SelectedItems.Count: > 1 } list)
        {
            var selection = list.SelectedItems.OfType<TorrentItemViewModel>().ToList();
            ICommand? batch = e.Key switch
            {
                Key.Space or Key.Enter => selection.Any(t => !t.IsStopped)
                    ? _viewModel.PauseSelectedCommand
                    : _viewModel.StartSelectedCommand,
                Key.Delete when Keyboard.Modifiers == ModifierKeys.Shift => _viewModel.DeleteSelectedWithDataCommand,
                Key.Delete => _viewModel.RemoveSelectedCommand,
                _ => null,
            };
            if (batch is not null)
            {
                batch.Execute(selection);
                e.Handled = true;
            }

            return;
        }

        if (e.OriginalSource is not ListBoxItem { DataContext: TorrentItemViewModel item } row)
        {
            return;
        }

        if (e.Key == Key.Apps)
        {
            OpenRowMenu(row, item);
            e.Handled = true;
            return;
        }

        // Delete removes the whole multi-selection without touching the downloaded files; Shift+Delete
        // runs the confirmed bulk data deletion on the same selection.
        if (e.Key == Key.Delete && GetSelectedItems() is { Count: > 1 } selected)
        {
            if (Keyboard.Modifiers == ModifierKeys.Shift)
            {
                _viewModel.DeleteSelectedWithDataCommand.Execute(selected);
            }
            else
            {
                _viewModel.RemoveSelectedCommand.Execute(selected);
            }

            e.Handled = true;
            return;
        }

        ICommand? command = e.Key switch
        {
            Key.Space or Key.Enter => _viewModel.ToggleStartCommand,
            Key.Delete when Keyboard.Modifiers == ModifierKeys.Shift => _viewModel.DeleteWithDataCommand,
            Key.Delete => _viewModel.RemoveCommand,
            _ => null,
        };
        if (command is not null)
        {
            command.Execute(item);
            e.Handled = true;
        }
    }
}
