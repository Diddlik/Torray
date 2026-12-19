using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Torray.Application;
using Torray.Domain;

namespace Torray.App;

public sealed partial class FilterOption(TorrentFilter filter, string label) : ObservableObject
{
    public TorrentFilter Filter { get; } = filter;

    public string Label { get; } = label;

    [ObservableProperty]
    public partial int Count { get; set; }
}

// Implemented by the view so the view model stays free of window handling.
public interface IFlyoutDialogs
{
    bool ConfirmDeleteData(string torrentName, string size);

    bool ConfirmDeleteData(IReadOnlyList<TorrentItemViewModel> torrents);

    IReadOnlyList<string> PickTorrentFiles();

    void ShowDetails(TorrentDetailsViewModel details);
}

public sealed partial class FlyoutViewModel : ObservableObject
{
    private static readonly TimeSpan NoticeDuration = TimeSpan.FromSeconds(5);

    private readonly TorrentService _service;
    private readonly ObservableCollection<TorrentItemViewModel> _torrents = [];
    private readonly Dictionary<int, TorrentItemViewModel> _torrentsById = [];
    private readonly ObservableCollection<TorrentItemViewModel> _selectedTorrents = [];
    private readonly DispatcherTimer _noticeTimer;
    private ConnectionState _state = ConnectionState.NotConfigured;

    public FlyoutViewModel(TorrentService service)
    {
        _service = service;
        Filters = [.. Enum.GetValues<TorrentFilter>().Select(f => new FilterOption(f, Strings.Get("Filter" + f)))];

        // Live shaping re-filters and re-sorts only the rows whose status, error, or queue position changed.
        Torrents = new ListCollectionView(_torrents)
        {
            IsLiveFiltering = true,
            IsLiveSorting = true,
        };
        Torrents.LiveFilteringProperties.Add(nameof(TorrentItemViewModel.Status));
        Torrents.LiveFilteringProperties.Add(nameof(TorrentItemViewModel.HasError));
        Torrents.SortDescriptions.Add(new SortDescription(nameof(TorrentItemViewModel.QueuePosition), ListSortDirection.Ascending));
        Torrents.LiveSortingProperties.Add(nameof(TorrentItemViewModel.QueuePosition));

        _noticeTimer = new DispatcherTimer { Interval = NoticeDuration };
        _noticeTimer.Tick += (_, _) => DismissNotice();

        SelectedFilter = Filters[0];
        Torrents.Filter = item => item is TorrentItemViewModel torrent
            && SelectedFilter.Filter.Matches(torrent.Status, torrent.HasError);
        Apply(TorrentSnapshot.NotConfigured);
    }

    public IFlyoutDialogs? Dialogs { get; set; }

    public Action? RestartToUpdate { get; set; }

    [ObservableProperty]
    public partial bool IsUpdateReady { get; set; }

    [ObservableProperty]
    public partial string UpdateReadyText { get; set; } = string.Empty;

    public void SetUpdateReady(string version)
    {
        UpdateReadyText = Strings.Format("FlyoutUpdateReady", version);
        IsUpdateReady = true;
    }

    [RelayCommand]
    private void RestartNow() => RestartToUpdate?.Invoke();

    public IReadOnlyList<FilterOption> Filters { get; }

    public ListCollectionView Torrents { get; }

    // Mirrors the list's selection so the batch commands below have a single source of truth.
    public ObservableCollection<TorrentItemViewModel> SelectedTorrents => _selectedTorrents;

    public int SelectedCount => _selectedTorrents.Count;

    public void UpdateSelection(IReadOnlyList<TorrentItemViewModel> selected)
    {
        _selectedTorrents.Clear();
        foreach (var item in selected)
        {
            _selectedTorrents.Add(item);
        }

        OnPropertyChanged(nameof(SelectedCount));
    }

    [ObservableProperty]
    public partial FilterOption SelectedFilter { get; set; }

    [ObservableProperty]
    public partial string ServerName { get; set; } = string.Empty;

    // Shown next to the name only when the profile has a name, so the host is never repeated.
    [ObservableProperty]
    public partial string ServerHost { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsConnected { get; set; }

    [ObservableProperty]
    public partial bool IsNotConfigured { get; set; }

    [ObservableProperty]
    public partial bool IsConfigured { get; set; }

    [ObservableProperty]
    public partial bool IsOffline { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string FooterText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EmptyTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EmptyHint { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DownloadRate { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UploadRate { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MagnetText { get; set; } = string.Empty;

    // While pinned, the flyout stays open on focus loss; hiding it always unpins.
    [ObservableProperty]
    public partial bool IsPinned { get; set; }

    // Options for adds from the flyout; kept for the session. Watch folders always use the server defaults.
    [ObservableProperty]
    public partial bool ShowAddOptions { get; set; }

    [ObservableProperty]
    public partial bool StartPaused { get; set; }

    [ObservableProperty]
    public partial string DownloadDir { get; set; } = string.Empty;

    // Outcome of the last add/start/stop/remove, so failures are never silent.
    [ObservableProperty]
    public partial string NoticeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool NoticeIsError { get; set; }

    [ObservableProperty]
    public partial bool HasWatchIssues { get; set; }

    [ObservableProperty]
    public partial string WatchStatusText { get; set; } = string.Empty;

    public void Apply(TorrentSnapshot snapshot)
    {
        _state = snapshot.State;
        MergeTorrents(snapshot.Torrents);

        IsConnected = snapshot.State == ConnectionState.Connected;
        IsNotConfigured = snapshot.State == ConnectionState.NotConfigured;
        IsConfigured = !IsNotConfigured;
        IsOffline = snapshot.State == ConnectionState.Disconnected;
        StatusText = Strings.Get(snapshot.State switch
        {
            ConnectionState.NotConfigured => "FlyoutNotConfigured",
            ConnectionState.Connecting => "FlyoutConnecting",
            ConnectionState.Connected => "FlyoutConnected",
            _ => "FlyoutCannotConnect",
        });
        ErrorText = snapshot.Error is { } error ? Strings.Format("RpcError" + error, string.Empty) : string.Empty;
        FooterText = !IsOffline
            ? Strings.Get("FlyoutDropHint")
            : snapshot.LastSuccess is { } time
                ? Strings.Format("FlyoutLastRefresh", time)
                : Strings.Get("FlyoutNeverRefreshed");

        DownloadRate = Strings.Format("FlyoutDownloadRate", DisplayFormat.Rate(snapshot.Torrents.Sum(t => t.DownloadRate)));
        UploadRate = Strings.Format("FlyoutUploadRate", DisplayFormat.Rate(snapshot.Torrents.Sum(t => t.UploadRate)));
        foreach (var option in Filters)
        {
            option.Count = snapshot.Torrents.Count(t => option.Filter.Matches(t.Status, t.ErrorMessage is not null));
        }

        UpdateEmptyState();
    }

    public void ApplyWatch(WatchSnapshot snapshot)
    {
        var failed = snapshot.Issues.Count(j => j.State == WatchJobState.Failed) + snapshot.MissingFolders.Count;
        var waiting = snapshot.Issues.Count(j => j.State == WatchJobState.Pending);
        HasWatchIssues = failed + waiting > 0;
        WatchStatusText = Strings.Format("FlyoutWatchStatus", waiting, failed);
    }

    public async Task AddFilesAsync(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            await RunAsync(null, async () =>
            {
                var options = GetAddOptions();
                var metainfo = await TorrentInput.ReadTorrentFileAsync(path);
                ReportAdded(await _service.AddFileAsync(metainfo, options));
            });
        }
    }

    public Task AddMagnetFromTextAsync(string text) => RunAsync(null, async () =>
    {
        var magnet = TorrentInput.ParseMagnet(text);
        ReportAdded(await _service.AddMagnetAsync(magnet, GetAddOptions()));
        MagnetText = string.Empty;
    });

    [RelayCommand]
    private void Retry() => _service.RefreshNow();

    [RelayCommand]
    private Task AddMagnetAsync() => AddMagnetFromTextAsync(MagnetText);

    [RelayCommand]
    private Task OpenTorrentFilesAsync() => AddFilesAsync(Dialogs?.PickTorrentFiles() ?? []);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ToggleStartAsync(TorrentItemViewModel item) => RunAsync(item, () => item.IsStopped
        ? _service.StartAsync(item.Id)
        : _service.StopAsync(item.Id));

    [RelayCommand]
    private void ShowDetails(TorrentItemViewModel item) =>
        Dialogs?.ShowDetails(new TorrentDetailsViewModel(item.Name, ct => _service.GetDetailsAsync(item.Id, ct)));

    // Removing keeps the downloaded files, so it needs no confirmation; deleting them always does.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RemoveAsync(TorrentItemViewModel item) => RemoveAsync(item, deleteData: false);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task DeleteWithDataAsync(TorrentItemViewModel item) =>
        Dialogs?.ConfirmDeleteData(item.Name, item.SizeText) == true
            ? RemoveAsync(item, deleteData: true)
            : Task.CompletedTask;

    // Batch actions apply to the multi-selection; each command only touches rows whose state matches,
    // and rows with a command already in flight are skipped so nothing is sent twice.
    [RelayCommand]
    private Task PauseSelectedAsync() => RunBatchAsync(
        SelectedTorrents.Where(t => !t.IsBusy && !t.IsStopped).ToList(),
        t => _service.StopAsync(t.Id), "NoticeBatchPaused");

    [RelayCommand]
    private Task StartSelectedAsync() => RunBatchAsync(
        SelectedTorrents.Where(t => !t.IsBusy && t.IsStopped).ToList(),
        t => _service.StartAsync(t.Id), "NoticeBatchStarted");

    [RelayCommand]
    private Task RemoveSelectedAsync() => RunBatchAsync(
        SelectedTorrents.Where(t => !t.IsBusy).ToList(),
        t => _service.RemoveAsync(t.Id, deleteLocalData: false), "NoticeBatchRemoved");

    [RelayCommand]
    private Task DeleteSelectedWithDataAsync()
    {
        var targets = SelectedTorrents.Where(t => !t.IsBusy).ToList();
        if (targets.Count == 0 || Dialogs?.ConfirmDeleteData(targets) != true)
        {
            return Task.CompletedTask;
        }

        return RunBatchAsync(targets, t => _service.RemoveAsync(t.Id, deleteLocalData: true), "NoticeBatchRemovedWithData");
    }

    [RelayCommand]
    private void DismissNotice()
    {
        _noticeTimer.Stop();
        NoticeText = string.Empty;
    }

    private Task RemoveAsync(TorrentItemViewModel item, bool deleteData) => RunAsync(item, async () =>
    {
        await _service.RemoveAsync(item.Id, deleteData);
        SetNotice(Strings.Format(deleteData ? "NoticeRemovedWithData" : "NoticeRemoved", item.Name), isError: false);
    });

    partial void OnSelectedFilterChanged(FilterOption value)
    {
        EmptyTitle = Strings.Get("FlyoutEmpty" + value.Filter);
        EmptyHint = Strings.Get("FlyoutEmptyHint" + value.Filter);
        ClearSelection();
        Torrents.Refresh();
        UpdateEmptyState();
    }

    private void ClearSelection()
    {
        if (_selectedTorrents.Count > 0)
        {
            _selectedTorrents.Clear();
            OnPropertyChanged(nameof(SelectedCount));
        }
    }

    // Runs one command per row, marks each row busy like the single-row RunAsync, and reports the batch
    // result once: an error from any row stays visible, otherwise the notice counts the affected rows.
    private async Task RunBatchAsync(IReadOnlyList<TorrentItemViewModel> targets, Func<TorrentItemViewModel, Task> action, string successNoticeKey)
    {
        if (targets.Count == 0)
        {
            return;
        }

        string? error = null;
        var succeeded = 0;
        foreach (var item in targets)
        {
            item.IsBusy = true;
            try
            {
                await action(item);
                succeeded++;
            }
            catch (TransmissionRpcException ex)
            {
                error ??= Strings.Format("RpcError" + ex.Kind, ex.Message);
            }
            finally
            {
                item.IsBusy = false;
            }
        }

        if (error is not null)
        {
            SetNotice(error, isError: true);
        }
        else
        {
            SetNotice(Strings.Format(successNoticeKey, succeeded), isError: false);
        }
    }

    // Marks the row busy so a second click cannot send the same command while the first is in flight.
    private async Task RunAsync(TorrentItemViewModel? item, Func<Task> command)
    {
        if (item is { IsBusy: true })
        {
            return;
        }

        if (item is not null)
        {
            item.IsBusy = true;
        }

        try
        {
            await command();
        }
        catch (TransmissionRpcException ex)
        {
            SetNotice(Strings.Format("RpcError" + ex.Kind, ex.Message), isError: true);
        }
        catch (TorrentInputException ex)
        {
            SetNotice(Strings.Get("TorrentInput" + ex.Error), isError: true);
        }
        finally
        {
            if (item is not null)
            {
                item.IsBusy = false;
            }
        }
    }

    private AddTorrentOptions GetAddOptions() => new(TorrentInput.ParseDownloadDir(DownloadDir), StartPaused);

    private void ReportAdded(AddedTorrent added) =>
        SetNotice(Strings.Format(added.IsDuplicate ? "NoticeDuplicate" : "NoticeAdded", added.Name), isError: false);

    // Errors stay until dismissed so they can be read at any pace; confirmations fade on their own.
    public void SetNotice(string text, bool isError)
    {
        NoticeText = text;
        NoticeIsError = isError;
        _noticeTimer.Stop();
        if (!isError)
        {
            _noticeTimer.Start();
        }
    }

    private void MergeTorrents(IReadOnlyList<Torrent> torrents)
    {
        var seen = new HashSet<int>();
        foreach (var torrent in torrents)
        {
            seen.Add(torrent.Id);
            if (_torrentsById.TryGetValue(torrent.Id, out var item))
            {
                item.Update(torrent);
            }
            else
            {
                item = new TorrentItemViewModel(torrent);
                _torrentsById.Add(torrent.Id, item);
                _torrents.Add(item);
            }
        }

        foreach (var removed in _torrentsById.Values.Where(item => !seen.Contains(item.Id)).ToList())
        {
            _torrentsById.Remove(removed.Id);
            _torrents.Remove(removed);
            if (_selectedTorrents.Remove(removed))
            {
                OnPropertyChanged(nameof(SelectedCount));
            }
        }
    }

    private void UpdateEmptyState() => IsEmpty = _state == ConnectionState.Connected && Torrents.IsEmpty;
}
