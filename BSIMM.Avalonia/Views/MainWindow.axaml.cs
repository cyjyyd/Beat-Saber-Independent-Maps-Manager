using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using BeatSaberIndependentMapsManager;
using BeatSaberIndependentMapsManager.BeatSpiderSharp;
using BeatSaberIndependentMapsManager.ViewModels;
using BeatSaberIndependentMapsManager.Services;
using BeatSpiderSharp.Models;
using BSIMM.Avalonia.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace BSIMM.Avalonia.Views;

public partial class MainWindow : Window
{
    private MainViewModel ViewModel => (MainViewModel)DataContext!;

    private DispatcherTimer _audioTimer;

    private readonly Queue<string> _logLines = new();
    private readonly System.Text.StringBuilder _logText = new();
    private const int MaxVisibleLogLines = 2000;

    public MainWindow()
    {
        InitializeComponent();

        _audioTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _audioTimer.Tick += OnAudioTimerTick;
        Opened += OnOpened;

        InitializeLogPanel();
    }

    private void InitializeLogPanel()
    {
        foreach (var line in LogService.Default.Snapshot())
            AppendLogLineCore(line);
        LogService.Default.EntryAdded += OnLogEntry;
        Closed += (_, _) => LogService.Default.EntryAdded -= OnLogEntry;
    }

    private void OnLogEntry(string line)
    {
        Dispatcher.UIThread.Post(() => AppendLogLineCore(line));
    }

    private void AppendLogLineCore(string line)
    {
        _logLines.Enqueue(line);
        if (_logLines.Count > MaxVisibleLogLines)
        {
            _logLines.Dequeue();
            _logText.Clear();
            foreach (var entry in _logLines)
            {
                if (_logText.Length > 0) _logText.AppendLine();
                _logText.Append(entry);
            }
        }
        else
        {
            if (_logText.Length > 0) _logText.AppendLine();
            _logText.Append(line);
        }
        LogBox.Text = _logText.ToString();
        LogBox.CaretIndex = LogBox.Text?.Length ?? 0;
    }

    private void OnClearLogClick(object? sender, RoutedEventArgs e)
    {
        _logLines.Clear();
        _logText.Clear();
        LogBox.Text = "";
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        Title = $"BSIMM {AppVersion.VersionString}";
        await CheckForUpdatesAsync();
    }

    private async Task CheckForUpdatesAsync()
    {
        var vm = ViewModel;
        if (vm == null) return;
        try
        {
            using var updater = new UpdateManager(vm.Config);
            var info = await updater.CheckForUpdateAsync();
            vm.Config.LastUpdateCheck = DateTime.Now;
            vm.Config.configUpdate();
            if (info == null) return;

            bool go = await ShowConfirmDialogAsync("发现新版本",
                $"发现新版本 {info.NewVersion}\n当前版本: {info.CurrentVersion}\n更新大小: {info.GetFormattedSize()}\n\n是否立即更新？");
            if (!go) return;

            vm.ActionText = "更新：";
            vm.StatusText = $"正在下载 {info.NewVersion}...";
            vm.ProgressValue = 0;
            var progress = new Progress<int>(pct => Dispatcher.UIThread.Post(() =>
            {
                vm.ProgressValue = pct;
                vm.StatusText = $"正在下载 {info.NewVersion}... {pct}%";
            }));
            bool ok = await updater.DownloadAndApplyUpdateAsync(info, progress);
            if (!ok)
            {
                vm.StatusText = "更新失败";
                return;
            }

            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            Close();
        }
        catch (Exception ex)
        {
            vm.StatusText = $"检查更新失败: {ex.Message}";
        }
    }

    private void OnAudioTimerTick(object? sender, EventArgs e)
    {
        var vm = ViewModel;
        var progressBar = this.FindControl<ProgressBar>("AudioProgressBar");
        if (progressBar == null || vm == null || vm.SelectedSong == null) return;

        if (vm.AudioPreview.IsPlaying)
        {
            var totalPreview = vm.SelectedSong._previewDuration > 0 ? vm.SelectedSong._previewDuration : vm.AudioPreview.TotalTime.TotalSeconds;
            // The reader's CurrentTime includes the previewStartTime because we seeked it directly.
            var elapsed = vm.AudioPreview.CurrentTime.TotalSeconds - (vm.SelectedSong._previewDuration > 0 ? vm.SelectedSong._previewStartTime : 0);
            
            // Calculate percentage
            if (totalPreview > 0)
            {
                progressBar.Value = Math.Max(0, Math.Min(100, (elapsed / totalPreview) * 100));
            }
        }
        else if (vm.AudioPreview.IsStopped)
        {
            progressBar.Value = 0;
            _audioTimer.Stop();
        }
    }

    private void OnThemeSystemClick(object? sender, RoutedEventArgs e)
    {
        if (Application.Current != null)
            Application.Current.RequestedThemeVariant = global::Avalonia.Styling.ThemeVariant.Default;
    }

    private void OnThemeLightClick(object? sender, RoutedEventArgs e)
    {
        if (Application.Current != null)
            Application.Current.RequestedThemeVariant = global::Avalonia.Styling.ThemeVariant.Light;
    }

    private void OnThemeDarkClick(object? sender, RoutedEventArgs e)
    {
        if (Application.Current != null)
            Application.Current.RequestedThemeVariant = global::Avalonia.Styling.ThemeVariant.Dark;
    }

    private async void OnAddFolderClick(object? sender, RoutedEventArgs e)
    {
        // 1. Direct and clean access to StorageProvider on the UI thread (MainWindow inherits from TopLevel)
        var folders = await this.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择歌曲文件夹/曲包文件夹",
            AllowMultiple = false
        });

        if (folders == null || folders.Count == 0) return;

        // 2. Extract path on the UI thread (in case the platform storage item has thread-affinity)
        string? folderPath = null;
        if (Dispatcher.UIThread.CheckAccess())
        {
            folderPath = folders[0].Path.LocalPath;
        }
        else
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                folderPath = folders[0].Path.LocalPath;
            });
        }

        if (string.IsNullOrEmpty(folderPath)) return;

        // CRITICAL FIX: Capture ViewModel on the UI thread before jumping to Task.Run
        // Accessing this.DataContext (which ViewModel property does) on a background thread throws!
        var vm = ViewModel;

        // 3. Update status UI (guaranteed on UI thread)
        if (Dispatcher.UIThread.CheckAccess())
        {
            vm.ActionText = "解析：";
            vm.StatusText = $"正在解析：{folderPath}";
            vm.ProgressValue = 0;
        }
        else
        {
            await Dispatcher.UIThread.InvokeAsync(() => 
            {
                vm.ActionText = "解析：";
                vm.StatusText = $"正在解析：{folderPath}";
                vm.ProgressValue = 0;
            });
        }

            try
            {
                // 4. Heavy parsing work on background thread (using the captured 'vm' variable)
                int lastProgress = -1;
                var result = await Task.Run(() => vm.SongScanner.ScanFolder(folderPath, progress => 
                {
                    if (progress != lastProgress)
                    {
                        lastProgress = progress;
                        Dispatcher.UIThread.Post(() => vm.ProgressValue = progress);
                    }
                }));

                // 5. Update ViewModel with results (guaranteed on UI thread)
                if (Dispatcher.UIThread.CheckAccess())
                {
                    vm.ApplyScanResult(result);
                }
                else
                {
                    await Dispatcher.UIThread.InvokeAsync(() => vm.ApplyScanResult(result));
                }

                // 6. Automatically generate hash cache if enabled (this is where real-time progress happens)
                if (vm.Config.HashCache && result.ResultType == ScanResultType.MusicPack && !string.IsNullOrEmpty(result.MusicPackName))
                {
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        vm.ActionText = "缓存：";
                        vm.StatusText = $"正在缓存曲包哈希: {result.MusicPackName}";
                        vm.ProgressValue = 0;
                    });
                    
                    if (vm.MusicPackInfo.TryGetValue(result.MusicPackName, out var packSongs))
                    {
                        await vm.HashCache.EnsurePackHashesAsync(packSongs, pct => 
                        {
                            Dispatcher.UIThread.Post(() => vm.ProgressValue = pct);
                        });
                        vm.HashCache.SaveCache();
                    }
                }
                else if (vm.Config.HashCache && result.ResultType == ScanResultType.Multiple)
                {
                    // Cache all packs
                    foreach (var packName in vm.GetMusicPackNames())
                    {
                        await Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            vm.ActionText = "缓存：";
                            vm.StatusText = $"正在缓存曲包哈希: {packName}";
                            vm.ProgressValue = 0;
                        });
                        if (vm.MusicPackInfo.TryGetValue(packName, out var packSongs))
                        {
                            await vm.HashCache.EnsurePackHashesAsync(packSongs, pct => 
                            {
                                Dispatcher.UIThread.Post(() => vm.ProgressValue = pct);
                            });
                        }
                    }
                    vm.HashCache.SaveCache();
                }

                if (Dispatcher.UIThread.CheckAccess())
                {
                    vm.ActionText = "解析：";
                    vm.StatusText = $"已成功加载 {result.MapsCount} 首歌曲";
                    vm.ProgressValue = 100;
                }
                else
                {
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        vm.ActionText = "解析：";
                        vm.StatusText = $"已成功加载 {result.MapsCount} 首歌曲";
                        vm.ProgressValue = 100;
                    });
                }
            }
        catch (Exception ex)
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                vm.ActionText = "解析：";
                vm.StatusText = $"解析失败: {ex.Message}";
                vm.ProgressValue = 100;
            }
            else
            {
                await Dispatcher.UIThread.InvokeAsync(() => 
                {
                    vm.ActionText = "解析：";
                    vm.StatusText = $"解析失败: {ex.Message}";
                    vm.ProgressValue = 100;
                });
            }
        }
    }

    private async void OnChangePackCoverClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        var pack = vm.SelectedMusicPack;
        if (string.IsNullOrEmpty(pack)) return;

        var topLevel = GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择曲包封面",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("图片文件") { Patterns = new[] { "*.jpg", "*.jpeg", "*.png", "*.bmp" } } }
        });

        if (files != null && files.Count > 0)
        {
            string sourcePath = files[0].Path.LocalPath;
            string? packPath;
            lock (vm.SyncRoot)
            {
                if (!vm.MusicPackPath.TryGetValue(pack, out packPath) || packPath == null) return;
            }

            string targetPath = Path.Combine(packPath, "cover.jpg");
            try
            {
                // Convert or copy the image to cover.jpg
                // To support multiple formats and ensure it's saved as jpeg (since the system relies on cover.jpg)
                using (var bitmap = new System.Drawing.Bitmap(sourcePath))
                {
                    // If target exists, deleting it might fail if locked, but PathToBitmapConverter uses MemoryStream so it shouldn't be locked
                    bitmap.Save(targetPath, System.Drawing.Imaging.ImageFormat.Jpeg);
                }

                // Force UI update by triggering property changed
                // (Since the path is the same, just toggling it to null and back will refresh)
                vm.MusicPackCoverPath = string.Empty;
                vm.MusicPackCoverPath = targetPath;
                
                vm.ActionText = "封面：";
                vm.StatusText = "更换封面成功";
                vm.ProgressValue = 100;
            }
            catch (Exception ex)
            {
                vm.ActionText = "封面：";
                vm.StatusText = $"更换封面失败: {ex.Message}";
                vm.ProgressValue = 100;
            }
        }
    }
    private void OnExitClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private async void OnSaveToSongCoreClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        var instances = vm.GetGameInstances();
        vm.ActionText = "同步：";

        if (instances.Count == 0)
        {
            vm.StatusText = "未检测到 Beat Saber 实例，无法同步目录信息！";
            vm.ProgressValue = 100;
            return;
        }

        List<string>? targets = null;
        if (instances.Count > 1)
        {
            var dialog = new GameInstanceSelectWindow(instances, ResolveSyncTargets(vm, instances));
            bool? confirmed = await dialog.ShowDialog<bool?>(this);
            if (confirmed != true) return;
            if (dialog.SelectedKeys.Count == 0)
            {
                vm.StatusText = "未选择任何游戏版本，已取消同步。";
                vm.ProgressValue = 100;
                return;
            }

            vm.Config.RememberSyncTargets = dialog.RememberChoice;
            vm.Config.SyncTargetVersions = dialog.RememberChoice ? string.Join(",", dialog.SelectedKeys) : "";
            vm.Config.configUpdate();

            targets = dialog.SelectedKeys;
        }

        vm.StatusText = "正在同步目录信息...";
        vm.ProgressValue = 0;

        try
        {
            var results = await Task.Run(() => vm.SaveSongCoreFolders(targets));
            vm.ProgressValue = 100;
            if (results.Count == 0)
            {
                vm.StatusText = "没有曲包可同步，请先添加曲包文件夹。";
                return;
            }

            int success = results.Count(r => r.Success);
            if (success == results.Count)
            {
                vm.StatusText = $"已成功将目录信息同步至 {success} 个游戏实例！";
            }
            else
            {
                string failed = string.Join("；", results.Where(r => !r.Success)
                    .Select(r => $"v{r.InstanceKey} {r.StatusDescription}"));
                vm.StatusText = $"同步完成：成功 {success}/{results.Count}。未同步：{failed}";
            }
        }
        catch (Exception ex)
        {
            vm.StatusText = $"同步失败：{ex.Message}";
            vm.ProgressValue = 100;
        }
    }

    /// <summary>
    /// Preselection for the sync-target dialog: remembered choice when valid, otherwise every ready instance.
    /// </summary>
    private static List<string> ResolveSyncTargets(MainViewModel vm, List<GameInstanceInfo> instances)
    {
        var keys = instances.Select(i => i.Key).ToHashSet();
        var remembered = vm.Config.RememberSyncTargets
            ? (vm.Config.SyncTargetVersions ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(keys.Contains)
            : Enumerable.Empty<string>();
        return remembered.Any()
            ? remembered.ToList()
            : instances.Where(i => i.SongCoreReady).Select(i => i.Key).ToList();
    }

    private async void OnExportSelectedBplistClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        var currentPack = vm.SelectedMusicPack;
        if (string.IsNullOrEmpty(currentPack))
        {
            vm.ActionText = "提示：";
            vm.StatusText = "请先在列表中选中要导出的曲包！";
            vm.ProgressValue = 100;
            return;
        }

        var topLevel = GetTopLevel(this);
        if (topLevel == null) return;
        var folder = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "选择要保存歌单的文件夹", AllowMultiple = false });
        if (folder == null || folder.Count == 0) return;
        string path = folder[0].Path.LocalPath;

        vm.ActionText = "导出：";
        vm.StatusText = $"正在导出 {currentPack}...";
        vm.ProgressValue = 0;

        try
        {
            var progress = new Progress<int>(pct => Dispatcher.UIThread.Post(() => vm.ProgressValue = pct));
            await vm.ExportMusicPackAsync(currentPack, path, progress);
            vm.StatusText = $"歌单 {currentPack} 导出成功！";
            vm.ProgressValue = 100;
        }
        catch (Exception ex)
        {
            vm.StatusText = $"导出失败：{ex.Message}";
            vm.ProgressValue = 100;
        }
    }

    private async void OnExportAllBplistClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        if (vm.MusicPacks.Count == 0) return;

        var topLevel = GetTopLevel(this);
        if (topLevel == null) return;
        var folder = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "选择要保存歌单的文件夹", AllowMultiple = false });
        if (folder == null || folder.Count == 0) return;
        string path = folder[0].Path.LocalPath;

        vm.ActionText = "导出：";
        vm.StatusText = "正在批量导出所有歌单...";
        vm.ProgressValue = 0;

        try
        {
            await vm.ExportAllMusicPacksAsync(path, (name, pct) => 
            {
                Dispatcher.UIThread.Post(() => 
                {
                    vm.StatusText = $"正在导出：{name}...";
                    vm.ProgressValue = pct;
                });
            });
            vm.StatusText = "所有歌单导出完成！";
            vm.ProgressValue = 100;
        }
        catch (Exception ex)
        {
            vm.StatusText = $"导出失败：{ex.Message}";
            vm.ProgressValue = 100;
        }
    }

    private async void OnDeduplicationClick(object? sender, RoutedEventArgs e)
    {
        // Capture ViewModel on UI thread
        var vm = ViewModel;
        
        var currentPack = vm.SelectedMusicPack;
        if (string.IsNullOrEmpty(currentPack))
        {
            vm.ActionText = "提示";
            vm.StatusText = "请先选择要去重的曲包！";
            vm.ProgressValue = 100;
            return;
        }

        vm.ActionText = "去重：";
        vm.StatusText = "正在进行一键去重...";
        vm.ProgressValue = 0;

        await Task.Run(() =>
        {
            int deletedCount = 0;

            // Using captured 'vm' safely on background thread (because it's not a UI element, just a plain C# object)
            lock (vm.SyncRoot)
            {
                if (!vm.MusicPackInfo.TryGetValue(currentPack, out var songDict)) return;

                var bsrList = songDict.Keys.ToList();

                foreach (var bsr in bsrList)
                {
                    if (IsDuplicate(bsr))
                    {
                        var song = songDict[bsr];
                        if (song != null && !string.IsNullOrEmpty(song.songFolder))
                        {
                            try
                            {
                                if (Directory.Exists(song.songFolder))
                                {
                                    Directory.Delete(song.songFolder, true);
                                    deletedCount++;
                                }
                                songDict.Remove(bsr);
                            }
                            catch (Exception) { }
                        }
                    }
                }
            }

            Dispatcher.UIThread.Post(() =>
            {
                // UI update MUST use the captured 'vm' to avoid triggering DataContext getter on background thread?
                // Actually Post runs on UI thread so it's safe to use ViewModel, but using 'vm' is consistent and perfectly safe.
                var selected = vm.SelectedMusicPack;
                vm.SelectedMusicPack = null!;
                vm.SelectedMusicPack = selected;

                vm.ActionText = "去重：";
                vm.StatusText = $"一键去重完成，删除了 {deletedCount} 个重复歌曲文件夹";
                vm.ProgressValue = 100;
            });
        });
    }

    private void OnPlayPreviewClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        var song = vm.SelectedSong;
        if (song != null && !string.IsNullOrEmpty(song.songFolder) && !string.IsNullOrEmpty(song._songFilename))
        {
            if (vm.AudioPreview.TryPlay(song.songFolder, song._songFilename, song._previewStartTime, song._previewDuration))
            {
                _audioTimer.Start();
            }
        }
    }

    private void OnPausePreviewClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        if (vm.AudioPreview.IsPlaying)
            vm.AudioPreview.Pause();
        else if (vm.AudioPreview.IsPaused)
            vm.AudioPreview.Resume();
    }

    private async void OnFullScanClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        
        vm.ActionText = "全盘扫描：";
        vm.StatusText = "正在搜索本地硬盘...";
        vm.ProgressValue = 0;
        vm.DelicatedSongs.Clear();

        try
        {
            var results = await vm.ScanFullDiskAsync(Enumerable.Empty<string>(), progress =>
            {
                // progress callback might be called from background thread, so dispatch safely
                Dispatcher.UIThread.Post(() => vm.ProgressValue = progress);
            });

            if (Dispatcher.UIThread.CheckAccess())
            {
                vm.ActionText = "全盘扫描：";
                vm.StatusText = $"全盘扫描完成，发现 {results.Count} 首歌曲";
                vm.ProgressValue = 100;
            }
            else
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    vm.ActionText = "全盘扫描：";
                    vm.StatusText = $"全盘扫描完成，发现 {results.Count} 首歌曲";
                    vm.ProgressValue = 100;
                });
            }
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Everything"))
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                vm.ActionText = "全盘扫描：";
                vm.StatusText = "扫描已取消";
                vm.ProgressValue = 100;
            }
            else
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    vm.ActionText = "全盘扫描：";
                    vm.StatusText = "扫描已取消";
                    vm.ProgressValue = 100;
                });
            }
            await ShowAlertDialogAsync("全盘搜索需要 Everything 支持", ex.Message);
        }
        catch (Exception ex)
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                vm.ActionText = "全盘扫描：";
                vm.StatusText = $"扫描失败: {ex.Message}";
                vm.ProgressValue = 100;
            }
            else
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    vm.ActionText = "全盘扫描：";
                    vm.StatusText = $"扫描失败: {ex.Message}";
                    vm.ProgressValue = 100;
                });
            }
        }
    }

    private FilterPreset? _currentFilterPreset;
    private List<BeatSaverMap> _currentSearchResults = new();
    private System.Threading.CancellationTokenSource? _searchCts;
    private int _currentPage = 0;
    private int _totalPages = 0;
    private int _totalResults = 0;
    private BeatSaverMap? _selectedBsMap;
    private static readonly CoverImageCacheService _coverCache = new();
    private CancellationTokenSource? _coverLoadCts;
    private DispatcherTimer? _bsAudioTimer;

    private async void OnOpenPresetEditorClick(object? sender, RoutedEventArgs e)
    {
        var window = new PresetEditorWindow(_currentFilterPreset);
        window.SearchRequested += async (_, _) =>
        {
            if (window.CurrentPreset != null)
            {
                _currentFilterPreset = window.CurrentPreset;
                _currentPage = 0;
                await ExecuteSearch(ViewModel, window.CurrentPreset, 0);
            }
        };
        await window.ShowDialog(this);
    }

    private async Task PrefetchCoversAsync(List<BeatSaverMap> results, CancellationToken ct = default)
    {
        foreach (var map in results)
        {
            if (ct.IsCancellationRequested) break;
            var coverUrl = map.GetCoverUrl();
            if (string.IsNullOrEmpty(coverUrl)) continue;
            await _coverCache.GetCoverAsync(coverUrl, ct);
        }
    }

    private async Task ExecuteSearch(MainViewModel vm, FilterPreset preset, int page)
    {
        _searchCts?.Cancel();
        _searchCts = new System.Threading.CancellationTokenSource();
        var searchToken = _searchCts.Token;

        _coverLoadCts?.Cancel();
        _coverLoadCts = new CancellationTokenSource();

        vm.ActionText = "搜索：";
        vm.StatusText = page == 0 ? "正在搜索..." : $"正在加载第 {page + 1} 页...";
        vm.ProgressValue = 0;

        try
        {
            var searchResultsList = this.FindControl<ListBox>("SearchResultsList");
            if (searchResultsList == null) return;

            bool requiresCache = vm.BeatSaverSearch.RequiresLocalCache(preset);
            if (requiresCache)
            {
                CanUseBeatSpiderSharp(vm, preset, requiresCache, out var engineLabel);
                vm.StatusText = $"正在使用本地缓存筛选 ({engineLabel})...";

                if (!vm.LocalCache.IsCacheAvailable)
                {
                    vm.StatusText = "本地缓存不可用，请先在设置中下载缓存";
                    vm.ProgressValue = 100;
                    bool download = await ShowConfirmDialogAsync("下载缓存", "本地缓存未下载。缓存文件约230MB，是否立即下载？\n\n下载后可使用更丰富的筛选条件（排行榜收录、统计数据等）");
                    if (download)
                    {
                        await DownloadCacheWithProgressAsync(vm);
                        if (vm.LocalCache.IsCacheAvailable)
                        {
                            CanUseBeatSpiderSharp(vm, preset, true, out engineLabel);
                            vm.StatusText = $"缓存下载完成，正在筛选 ({engineLabel})...";
                            var retryResults = await FilterLocalCacheAsync(vm, preset);
                            DisplaySearchPage(retryResults, page);
                            vm.StatusText = $"筛选完成（{engineLabel}）：共 {_totalResults} 条，当前第 {_currentPage + 1}/{_totalPages} 页";
                        }
                    }
                    return;
                }

                var allResults = await FilterLocalCacheAsync(vm, preset);

                if (searchToken.IsCancellationRequested) return;
                DisplaySearchPage(allResults, page);
                vm.StatusText = $"筛选完成（{engineLabel}）：共 {_totalResults} 条，当前第 {_currentPage + 1}/{_totalPages} 页";
                vm.ProgressValue = 100;
                _ = PrefetchCoversAsync(_currentSearchResults, _coverLoadCts.Token);
                return;
            }

            // Online API search: BeatSpiderSharp has no online search; always use built-in.
            if (!vm.Config.UseBuiltInFilterEngine)
                vm.StatusText = "在线搜索不支持 BeatSpiderSharp，已回退应用内置引擎...";
            var filter = vm.BeatSaverSearch.BuildSearchFilterFromPreset(preset);
            var response = await vm.BeatSaverClient.SearchMapsAsync(filter, page);
            
            if (searchToken.IsCancellationRequested) return;
            
            _currentSearchResults = response?.Maps ?? new List<BeatSaverMap>();
            _currentPage = page;
            
            if (response?.Info != null && response.Info.Pages > 0)
            {
                _totalPages = response.Info.Pages;
                _totalResults = response.Info.Total;
            }
            else if (response?.Metadata != null && response.Metadata.PageSize > 0)
            {
                _totalResults = response.Metadata.Total;
                _totalPages = (_totalResults + response.Metadata.PageSize - 1) / response.Metadata.PageSize;
            }
            else
            {
                _totalPages = 1;
                _totalResults = _currentSearchResults.Count;
            }

            searchResultsList.ItemsSource = _currentSearchResults;
            UpdatePaginationControls();

            vm.StatusText = $"找到 {_totalResults} 个结果，当前第 {_currentPage + 1}/{_totalPages} 页";
            vm.ProgressValue = 100;
            _ = PrefetchCoversAsync(_currentSearchResults, _coverLoadCts.Token);
        }
        catch (OperationCanceledException)
        {
            vm.StatusText = "搜索已取消";
            vm.ProgressValue = 100;
        }
        catch (Exception ex)
        {
            vm.StatusText = $"搜索失败: {ex.Message}";
            vm.ProgressValue = 100;
        }
    }

    private void DisplaySearchPage(List<BeatSaverMap> allResults, int page)
    {
        int pageSize = 20;
        _totalResults = allResults.Count;
        _totalPages = (_totalResults + pageSize - 1) / pageSize;
        _currentPage = page;

        int startIndex = page * pageSize;
        int endIndex = Math.Min(startIndex + pageSize, _totalResults);
        _currentSearchResults = allResults.Skip(startIndex).Take(pageSize).ToList();

        var searchResultsList = this.FindControl<ListBox>("SearchResultsList");
        if (searchResultsList != null)
            searchResultsList.ItemsSource = _currentSearchResults;
        UpdatePaginationControls();
    }

    private void UpdatePaginationControls()
    {
        var btnPrev = this.FindControl<Button>("BtnPrevPage");
        var btnNext = this.FindControl<Button>("BtnNextPage");
        var lblPage = this.FindControl<TextBlock>("LblPageInfo");
        if (btnPrev == null || btnNext == null || lblPage == null) return;

        btnPrev.IsEnabled = _currentPage > 0;
        btnNext.IsEnabled = _currentPage < _totalPages - 1;
        lblPage.Text = $"第 {_currentPage + 1}/{_totalPages} 页 (共 {_totalResults} 条)";
    }

    private async void OnPrevPageClick(object? sender, RoutedEventArgs e)
    {
        if (_currentPage > 0)
        {
            _currentPage--;
            await ExecuteSearch(ViewModel, _currentFilterPreset!, _currentPage);
        }
    }

    private async void OnNextPageClick(object? sender, RoutedEventArgs e)
    {
        if (_currentPage < _totalPages - 1)
        {
            _currentPage++;
            await ExecuteSearch(ViewModel, _currentFilterPreset!, _currentPage);
        }
    }

    private void OnSearchResultSelected(object? sender, SelectionChangedEventArgs e)
    {
        var listBox = sender as ListBox;
        if (listBox?.SelectedItem is BeatSaverMap map)
        {
            _selectedBsMap = map;
            UpdateBeatSaverDetailPanel(map);
        }
        else
        {
            var panel = this.FindControl<Grid>("BeatSaverDetailPanel");
            if (panel != null) panel.IsVisible = false;
        }
    }

    private async void UpdateBeatSaverDetailPanel(BeatSaverMap map)
    {
        var panel = this.FindControl<Grid>("BeatSaverDetailPanel");
        if (panel == null) return;
        panel.IsVisible = true;

        // Set text fields
        this.FindControl<TextBlock>("BsSongName")!.Text = map.Name ?? "未知";
        this.FindControl<TextBlock>("BsSongAuthor")!.Text = map.Metadata?.SongAuthorName ?? "";
        this.FindControl<TextBlock>("BsBsr")!.Text = map.Id ?? "";
        this.FindControl<TextBlock>("BsMapper")!.Text = map.Metadata?.LevelAuthorName ?? map.Uploader?.Name ?? "";
        this.FindControl<TextBlock>("BsBpm")!.Text = (map.Metadata?.Bpm ?? 0).ToString("0.##");
        this.FindControl<TextBlock>("BsDuration")!.Text = (map.Metadata?.Duration ?? 0).ToString("0") + "s";
        this.FindControl<TextBlock>("BsPlays")!.Text = (map.Stats?.Plays ?? 0).ToString();
        this.FindControl<TextBlock>("BsUpvotes")!.Text = (map.Stats?.Upvotes ?? 0).ToString();
        this.FindControl<TextBlock>("BsDownloads")!.Text = (map.Stats?.Downloads ?? 0).ToString();
        this.FindControl<TextBlock>("BsUploadedDate")!.Text = map.CreatedAt.ToString("yyyy-MM-dd");
        this.FindControl<TextBlock>("BsAi")!.Text = map.Automapper ? "是" : "否";

        // Difficulties
        var diffs = new System.Text.StringBuilder();
        if (map.Versions != null && map.Versions.Count > 0 && map.Versions[0].Diffs != null)
        {
            foreach (var d in map.Versions[0].Diffs)
            {
                diffs.Append($"{d.Characteristic}/{d.Difficulty} ");
            }
        }
        this.FindControl<TextBlock>("BsDifficulties")!.Text = diffs.ToString().Trim();

        // Load cover image from cache service (with retry, never throws)
        var coverImage = this.FindControl<Image>("BsCoverImage");
        if (coverImage != null)
        {
            coverImage.Source = null;
            var coverUrl = map.GetCoverUrl();
            if (!string.IsNullOrEmpty(coverUrl))
            {
                var bitmap = await _coverCache.GetCoverAsync(coverUrl);
                // Only apply cover if the selection hasn't changed
                if (bitmap != null && _selectedBsMap == map)
                {
                    coverImage.Source = bitmap;
                }
            }
        }
    }

    private async void OnBsPlayPreviewClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        if (_selectedBsMap == null) return;

        // Use the actual previewURL from BeatSaver API (format: https://cfcdn.beatsaver.com/{hash}.mp3)
        string? previewUrl = _selectedBsMap.GetPreviewUrl();
        if (string.IsNullOrEmpty(previewUrl))
        {
            vm.ActionText = "试听：";
            vm.StatusText = "该曲目不提供在线预览音频";
            vm.ProgressValue = 100;
            return;
        }
        
        vm.ActionText = "试听：";
        vm.StatusText = $"正在加载在线预览: {_selectedBsMap.Name}";
        vm.ProgressValue = 0;

        try
        {
            // Download to temp file with retry
            string? tempFile = await _coverCache.DownloadToTempFileAsync(previewUrl, ".mp3");
            if (tempFile == null)
            {
                vm.StatusText = "在线预览加载失败，网络连接异常";
                vm.ProgressValue = 100;
                return;
            }

            // Play on background thread
            string fileToPlay = tempFile;
            bool success = await Task.Run(() =>
            {
                try
                {
                    vm.AudioPreview.PlayLocalFile(fileToPlay);
                    return true;
                }
                catch
                {
                    try { if (File.Exists(fileToPlay)) File.Delete(fileToPlay); } catch { }
                    return false;
                }
            });

            if (success)
            {
                vm.StatusText = $"正在播放: {_selectedBsMap.Name}";
                
                _bsAudioTimer?.Stop();
                _bsAudioTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                _bsAudioTimer.Tick += (s, args) =>
                {
                    var progressBar = this.FindControl<ProgressBar>("BsAudioProgressBar");
                    if (progressBar == null) return;
                    if (vm.AudioPreview.IsPlaying)
                    {
                        var total = vm.AudioPreview.TotalTime.TotalSeconds;
                        var current = vm.AudioPreview.CurrentTime.TotalSeconds;
                        if (total > 0)
                            progressBar.Value = Math.Min(100, (current / total) * 100);
                    }
                    else if (vm.AudioPreview.IsStopped)
                    {
                        progressBar.Value = 0;
                        _bsAudioTimer?.Stop();
                    }
                };
                _bsAudioTimer.Start();
            }
            else
            {
                vm.StatusText = "在线预览播放失败，无法解析音频格式";
            }
        }
        catch (Exception ex)
        {
            vm.StatusText = $"在线预览加载失败: {ex.Message}";
        }
        vm.ProgressValue = 100;
    }

    private void OnBsPausePreviewClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        if (vm.AudioPreview.IsPlaying)
            vm.AudioPreview.Pause();
        else if (vm.AudioPreview.IsPaused)
            vm.AudioPreview.Resume();
    }

    private async void OnBsMapPreviewClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        if (_selectedBsMap == null) return;

        string? downloadUrl = _selectedBsMap.GetDownloadUrl();
        string? mapId = _selectedBsMap.Id;
        if (string.IsNullOrEmpty(downloadUrl) && string.IsNullOrEmpty(mapId))
        {
            vm.ActionText = "提示：";
            vm.StatusText = "该曲目不提供下载，无法预览谱面";
            return;
        }

        vm.ActionText = "预览：";
        vm.StatusText = $"正在加载谱面预览: {_selectedBsMap.Name}";
        vm.ProgressValue = 0;

        var previewWindow = new MapPreviewWindow();
        await previewWindow.LoadMapAsync(downloadUrl ?? "", _selectedBsMap.Name, mapId);
        await previewWindow.ShowDialog(this);

        vm.StatusText = $"谱面预览已关闭: {_selectedBsMap.Name}";
        vm.ProgressValue = 100;
    }

    private async void OnLocalMapPreviewClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        if (vm.SelectedSong == null || string.IsNullOrEmpty(vm.SelectedSong.songFolder))
        {
            vm.ActionText = "提示：";
            vm.StatusText = "请先选择一首歌曲";
            return;
        }

        if (!Directory.Exists(vm.SelectedSong.songFolder))
        {
            vm.ActionText = "提示：";
            vm.StatusText = "歌曲文件夹不存在";
            return;
        }

        var previewWindow = new MapPreviewWindow();
        await previewWindow.LoadLocalMapAsync(vm.SelectedSong.songFolder, vm.SelectedSong._songName);
        await previewWindow.ShowDialog(this);
    }

    private async void OnDelicatedMapPreviewClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        if (string.IsNullOrEmpty(vm.SelectedDelicatedSong))
        {
            vm.ActionText = "提示：";
            vm.StatusText = "请先选择一首歌曲";
            return;
        }

        if (!vm.DelicatedSongList.TryGetValue(vm.SelectedDelicatedSong, out var song) || song == null)
        {
            vm.ActionText = "提示：";
            vm.StatusText = "未找到歌曲信息";
            return;
        }

        if (!Directory.Exists(song.songFolder))
        {
            vm.ActionText = "提示：";
            vm.StatusText = "歌曲文件夹不存在";
            return;
        }

        var previewWindow = new MapPreviewWindow();
        await previewWindow.LoadLocalMapAsync(song.songFolder, song._songName);
        await previewWindow.ShowDialog(this);
    }

    private async void OnExportSearchResultsClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        if (_currentFilterPreset == null || _totalResults == 0)
        {
            vm.ActionText = "提示：";
            vm.StatusText = "没有搜索结果可导出！";
            vm.ProgressValue = 100;
            return;
        }

        var topLevel = GetTopLevel(this);
        if (topLevel == null) return;
        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "保存歌单",
            DefaultExtension = "bplist",
            FileTypeChoices = new[] { new FilePickerFileType("Beat Saber Playlist") { Patterns = new[] { "*.bplist" } } }
        });

        if (file != null)
        {
            string path = file.Path.LocalPath;
            vm.ActionText = "导出：";
            vm.ProgressValue = 0;

            try
            {
                bool requiresCache = vm.BeatSaverSearch.RequiresLocalCache(_currentFilterPreset);
                if (requiresCache)
                {
                    if (!vm.LocalCache.IsCacheAvailable)
                    { vm.StatusText = "本地缓存不可用"; vm.ProgressValue = 100; return; }
                    CanUseBeatSpiderSharp(vm, _currentFilterPreset, true, out var engineLabel);
                    vm.StatusText = $"正在使用本地缓存筛选 ({engineLabel})...";
                    var allMaps = await FilterLocalCacheAsync(vm, _currentFilterPreset);

                    vm.StatusText = $"正在导出歌单（共 {allMaps.Count} 首）...";
                    vm.ProgressValue = 60;
                    await ExportLocalCachePlaylistAsync(vm, allMaps, _currentFilterPreset, path);
                }
                else
                {
                    if (!vm.Config.UseBuiltInFilterEngine)
                        vm.StatusText = "在线导出不支持 BeatSpiderSharp，已回退应用内置引擎...";
                    else
                        vm.StatusText = "正在获取全部页面...";
                    var allMaps = await vm.BeatSaverSearch.FetchAllMapsForPresetAsync(_currentFilterPreset, useSharedCache: false, pct =>
                    { Dispatcher.UIThread.Post(() => { vm.ProgressValue = pct / 2; vm.StatusText = $"获取... {pct}%"; }); });

                    vm.StatusText = $"正在导出歌单（共 {allMaps.Count} 首）...";
                    vm.ProgressValue = 60;

                    string coverText = PlaylistExportService.ExtractCoverTextFromPresetName(_currentFilterPreset.Name);
                    await Task.Run(() => vm.PlaylistExporter.ExportMapsToPlaylist(allMaps, path, _currentFilterPreset.Name, coverText));
                }

                vm.StatusText = "歌单已保存！";
                vm.ProgressValue = 100;
            }
            catch (Exception ex)
            {
                vm.StatusText = $"导出失败: {ex.Message}";
                vm.ProgressValue = 100;
            }
        }
    }

    private static bool IsDuplicate(string str)
    {
        return Regex.IsMatch(str, @"\[([0-9]+)\]$");
    }

    private async Task<bool> ShowConfirmDialogAsync(string title, string message)
    {
        var bgBrush = this.TryFindResource("AppBackgroundBrush", out var bg) && bg is IBrush ib ? ib : Brush.Parse("#F4F7FC");
        var textBrush = this.TryFindResource("TextPrimaryBrush", out var fg) && fg is IBrush fb ? fb : Brush.Parse("#1A1E24");
        
        var bsBlueBg = this.TryFindResource("BsBlueBgBrush", out var bBg) && bBg is IBrush ibBg ? ibBg : Brush.Parse("#E0F2FE");
        var bsBlueBorder = this.TryFindResource("BsBlueBorderBrush", out var bBd) && bBd is IBrush ibBd ? ibBd : Brush.Parse("#0078D4");
        var bsBlueText = this.TryFindResource("BsBlueTextBrush", out var bTx) && bTx is IBrush ibTx ? ibTx : Brush.Parse("#005A9E");
        
        var btnBg = this.TryFindResource("ButtonBackgroundBrush", out var nBg) && nBg is IBrush inBg ? inBg : Brushes.White;
        var borderBrush = this.TryFindResource("BorderBrush", out var nBd) && nBd is IBrush inBd ? inBd : Brush.Parse("#D5DDEB");

        var dlg = new Window
        {
            Title = title,
            Width = 400,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            ShowInTaskbar = false,
            Background = bgBrush,
            Foreground = textBrush
        };
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 16 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = textBrush });
        var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 10, Margin = new Thickness(0, 10, 0, 0) };
        
        var btnNo = new Button { 
            Content = "否", 
            Width = 70, 
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = btnBg,
            Foreground = textBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(0, 8)
        };
        var btnYes = new Button { 
            Content = "是", 
            Width = 70, 
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = bsBlueBg,
            Foreground = bsBlueText,
            BorderBrush = bsBlueBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(0, 8)
        };
        
        btnPanel.Children.Add(btnNo);
        btnPanel.Children.Add(btnYes);
        panel.Children.Add(btnPanel);
        dlg.Content = panel;

        btnYes.Click += (s, e) => Dispatcher.UIThread.Post(() => dlg.Close(true));
        btnNo.Click += (s, e) => Dispatcher.UIThread.Post(() => dlg.Close(false));

        return await dlg.ShowDialog<bool>(this);
    }

    private async Task ShowAlertDialogAsync(string title, string message)
    {
        var bgBrush = this.TryFindResource("AppBackgroundBrush", out var bg) && bg is IBrush ib ? ib : Brush.Parse("#F4F7FC");
        var textBrush = this.TryFindResource("TextPrimaryBrush", out var fg) && fg is IBrush fb ? fb : Brush.Parse("#1A1E24");
        
        var bsBlueBg = this.TryFindResource("BsBlueBgBrush", out var bBg) && bBg is IBrush ibBg ? ibBg : Brush.Parse("#E0F2FE");
        var bsBlueBorder = this.TryFindResource("BsBlueBorderBrush", out var bBd) && bBd is IBrush ibBd ? ibBd : Brush.Parse("#0078D4");
        var bsBlueText = this.TryFindResource("BsBlueTextBrush", out var bTx) && bTx is IBrush ibTx ? ibTx : Brush.Parse("#005A9E");

        var dlg = new Window
        {
            Title = title,
            Width = 450,
            Height = 200,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            ShowInTaskbar = false,
            Background = bgBrush,
            Foreground = textBrush
        };
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 16 };
        var textBox = new TextBox 
        { 
            Text = message, 
            TextWrapping = TextWrapping.Wrap, 
            Foreground = textBrush,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            IsReadOnly = true,
            Padding = new Thickness(0)
        };
        panel.Children.Add(textBox);
        var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 10, Margin = new Thickness(0, 10, 0, 0) };
        
        var btnOk = new Button { 
            Content = "确定", 
            Width = 70, 
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = bsBlueBg,
            Foreground = bsBlueText,
            BorderBrush = bsBlueBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(0, 8)
        };
        
        btnPanel.Children.Add(btnOk);
        panel.Children.Add(btnPanel);
        dlg.Content = panel;

        btnOk.Click += (s, e) => Dispatcher.UIThread.Post(() => dlg.Close());

        await dlg.ShowDialog(this);
    }

    private async Task DownloadCacheWithProgressAsync(MainViewModel vm)
    {
        vm.ActionText = "下载：";
        vm.StatusText = "正在下载本地缓存...";
        vm.ProgressValue = 0;

        EventHandler<CacheDownloadProgress> handler = (s, p) =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                vm.ProgressValue = (int)p.Percentage;
                vm.StatusText = p.Status != null && p.Status.StartsWith("正在下载")
                    ? $"{p.Status} {p.Percentage:F1}%"
                    : (p.Status ?? "下载中...");
            });
        };

        vm.LocalCache.DownloadProgress += handler;
        try
        {
            await vm.LocalCache.DownloadCacheAsync();
        }
        finally
        {
            vm.LocalCache.DownloadProgress -= handler;
        }
        vm.ProgressValue = 100;
    }

    private async void OnBatchExportClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        var batchWindow = new BatchExportWindow();
        await batchWindow.ShowDialog(this);

        if (batchWindow.SelectedPresets.Count == 0) return;

        await BatchExportPresetsAsync(vm, batchWindow.SelectedPresets, batchWindow.OutputDirectory);
    }

    private async Task BatchExportPresetsAsync(MainViewModel vm, List<FilterPreset> presets, string outputDir)
    {
        if (!Directory.Exists(outputDir)) Directory.CreateDirectory(outputDir);

        vm.ActionText = "批处理：";
        vm.StatusText = $"正在批处理导出 {presets.Count} 个预设...";
        vm.ProgressValue = 0;

        int successCount = 0, failCount = 0, zeroResultCount = 0;

        bool allRequireLocalCache = presets.All(p => vm.BeatSaverSearch.RequiresLocalCache(p));

        if (allRequireLocalCache)
        {
            vm.EnsureLocalCacheInitialized();
            if (!vm.LocalCache.IsCacheAvailable)
            { vm.StatusText = "需要本地缓存但未下载"; vm.ProgressValue = 100; return; }

            bool outdated = await vm.LocalCache.IsCacheOutdatedAsync();
            if (outdated)
            {
                bool update = await ShowConfirmDialogAsync("缓存已过期", "本地缓存已过期（超过7天），是否更新？");
                if (update) await DownloadCacheWithProgressAsync(vm);
            }

            int total = presets.Count;
            for (int i = 0; i < total; i++)
            {
                var preset = presets[i];
                try
                {
                    vm.StatusText = $"正在筛选: {preset.Name}...";
                    var maps = await FilterLocalCacheAsync(vm, preset);
                    if (maps.Count == 0) { zeroResultCount++; }
                    else
                    {
                        string filePath = Path.Combine(outputDir, PlaylistExportService.SanitizeFileName(preset.Name) + ".bplist");
                        await ExportLocalCachePlaylistAsync(vm, maps, preset, filePath);
                        successCount++;
                    }
                }
                catch { failCount++; }
                vm.ProgressValue = (i + 1) * 100 / total;
            }
        }
        else
        {
            vm.StatusText = !vm.Config.UseBuiltInFilterEngine
                ? "在线批处理不支持 BeatSpiderSharp，已回退应用内置引擎..."
                : "正在通过API获取数据...";
            int total = presets.Count;
            for (int i = 0; i < total; i++)
            {
                var preset = presets[i];
                try
                {
                    vm.StatusText = $"正在获取: {preset.Name}...";
                    var maps = await vm.BeatSaverSearch.FetchAllMapsForPresetAsync(preset, useSharedCache: false, null);
                    if (maps == null || maps.Count == 0) { zeroResultCount++; }
                    else
                    {
                        string coverText = PlaylistExportService.ExtractCoverTextFromPresetName(preset.Name);
                        string filePath = Path.Combine(outputDir, PlaylistExportService.SanitizeFileName(preset.Name) + ".bplist");
                        vm.PlaylistExporter.ExportMapsToPlaylist(maps, filePath, preset.Name, coverText);
                        successCount++;
                    }
                }
                catch { failCount++; }
                vm.ProgressValue = (i + 1) * 100 / total;
            }
        }

        vm.StatusText = $"批处理完成: 成功 {successCount}, 失败 {failCount}, 无结果 {zeroResultCount}";
        vm.ProgressValue = 100;
    }

    private static bool CanUseBeatSpiderSharp(MainViewModel vm, FilterPreset? preset, bool requiresLocalCache, out string engineLabel)
    {
        if (vm.Config.UseBuiltInFilterEngine)
        {
            engineLabel = "应用内置引擎";
            return false;
        }
        if (!requiresLocalCache)
        {
            engineLabel = "应用内置引擎（在线模式不支持 BeatSpiderSharp，已回退）";
            return false;
        }
        if (!vm.LocalCache.IsCacheAvailable)
        {
            engineLabel = "应用内置引擎（本地缓存不可用，已回退）";
            return false;
        }
        if (preset != null && BsfToPresetConverter.HasUnmappableConditions(preset))
        {
            engineLabel = "应用内置引擎（含 BeatSpiderSharp 不支持的条件，已回退）";
            return false;
        }
        engineLabel = "BeatSpiderSharp";
        return true;
    }

    private async Task<List<BeatSaverMap>> FilterLocalCacheAsync(MainViewModel vm, FilterPreset preset)
    {
        var progress = new Progress<int>(pct => Dispatcher.UIThread.Post(() => vm.ProgressValue = pct));
        if (!CanUseBeatSpiderSharp(vm, preset, true, out _))
            return await Task.Run(() => vm.LocalCache.ParallelFilterMaps(preset, progress));
        return await vm.LocalCache.FilterWithBeatSpiderSharpAsync(preset, progress);
    }

    private async Task ExportLocalCachePlaylistAsync(MainViewModel vm, List<BeatSaverMap> maps, FilterPreset preset, string path)
    {
        if (!CanUseBeatSpiderSharp(vm, preset, true, out _))
        {
            string coverText = PlaylistExportService.ExtractCoverTextFromPresetName(preset.Name);
            await Task.Run(() => vm.PlaylistExporter.ExportMapsToPlaylist(maps, path, preset.Name, coverText));
            return;
        }

        var svc = new BeatSaberIndependentMapsManager.Services.BeatSpiderPlaylistService();
        await svc.ExportPlaylistAsync(maps, preset.Name, "BSIMM", path);
    }

    private async void OnDownloadSearchResultsClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        if (_currentFilterPreset == null || _totalResults == 0)
        {
            vm.StatusText = "没有可下载的筛选结果";
            return;
        }

        var topLevel = GetTopLevel(this);
        if (topLevel == null) return;
        var folder = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择歌曲下载目录",
            AllowMultiple = false
        });
        if (folder == null || folder.Count == 0) return;
        string dest = folder[0].Path.LocalPath;

        vm.ActionText = "下载：";
        vm.ProgressValue = 0;
        try
        {
            vm.StatusText = "正在收集筛选结果...";
            var maps = await GetAllMapsForCurrentPresetAsync(vm);
            if (maps.Count == 0)
            {
                vm.StatusText = "没有可下载的谱面";
                vm.ProgressValue = 100;
                return;
            }

            vm.StatusText = $"正在用 BeatSpiderSharp 下载 {maps.Count} 首...";
            var dl = new BeatSpiderDownloadService();
            var failed = await dl.DownloadAsync(maps, dest, skipExisting: true,
                folderTemplate: $"{Templates.BSR} ({Templates.SONG_NAME} - {Templates.MAPPER})");
            vm.StatusText = failed.Count == 0
                ? $"下载完成：{maps.Count} 首"
                : $"下载完成：成功 {maps.Count - failed.Count}，失败 {failed.Count}";
            vm.ProgressValue = 100;
        }
        catch (Exception ex)
        {
            vm.StatusText = $"下载失败: {ex.Message}";
            vm.ProgressValue = 100;
        }
    }

    private async void OnUpdatePackMapsClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        string packName = vm.SelectedMusicPack;
        if (string.IsNullOrEmpty(packName) || !vm.MusicPackInfo.TryGetValue(packName, out var packSongs))
        {
            vm.StatusText = "请先选择曲包";
            return;
        }
        if (!vm.LocalCache.IsCacheAvailable)
        {
            vm.StatusText = "需要本地缓存才能检查谱面更新";
            return;
        }

        vm.ActionText = "更新：";
        vm.ProgressValue = 0;
        vm.MusicPackUpdateStatus = "检查中...";
        vm.StatusText = "正在对比本地谱面与官方哈希...";

        try
        {
            var dl = new BeatSpiderDownloadService();
            var outdated = await dl.FindOutdatedAsync(packSongs,
                key => vm.LocalCache.TryGetOfficialHash(key, out var hash) ? hash : null,
                new Progress<int>(pct => Dispatcher.UIThread.Post(() => vm.ProgressValue = pct)));

            if (outdated.Count == 0)
            {
                vm.MusicPackUpdateStatus = "已是最新";
                vm.StatusText = "曲包谱面已是最新版本";
                vm.ProgressValue = 100;
                return;
            }

            vm.MusicPackUpdateStatus = $"{outdated.Count} 首可更新";
            bool go = await ShowConfirmDialogAsync("更新谱面",
                $"发现 {outdated.Count} 首本地谱面落后于官方版本。是否下载最新版并替换？\n旧文件夹会在下载成功后删除。");
            if (!go)
            {
                vm.StatusText = "已取消更新";
                return;
            }

            vm.StatusText = "正在从缓存读取最新谱面信息...";
            var latest = vm.LocalCache.GetMapsByIds(outdated.Select(o => o.Key),
                new Progress<int>(pct => Dispatcher.UIThread.Post(() => vm.ProgressValue = pct)));

            var maps = new List<BeatSaverMap>();
            foreach (var item in outdated)
            {
                string bsr = BsrHashIndex.NormalizeBsr(item.Key);
                if (latest.TryGetValue(bsr, out var map))
                    maps.Add(map);
                else
                {
                    var fallback = BeatSpiderDownloadService.FromMinimal(
                        bsr, item.OfficialHash, item.Song._songName, item.Song._levelAuthorName, null);
                    if (fallback != null)
                        maps.Add(fallback.ToBeatSaverMap());
                }
            }

            if (!vm.MusicPackPath.TryGetValue(packName, out var packPath) || string.IsNullOrEmpty(packPath))
            {
                vm.StatusText = "找不到曲包目录";
                return;
            }

            string tempDir = Path.Combine(Path.GetTempPath(), "bsimm-upd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                vm.StatusText = $"正在下载 {maps.Count} 首更新...";
                var failed = await dl.DownloadAsync(maps, tempDir, skipExisting: false, folderTemplate: Templates.BSR);
                int updated = dl.ReplaceUpdatedFolders(outdated, failed, tempDir);
                vm.MusicPackUpdateStatus = failed.Count == 0
                    ? $"已更新 {updated} 首"
                    : $"已更新 {updated} 首，失败 {failed.Count}";
                vm.StatusText = vm.MusicPackUpdateStatus;
                vm.ProgressValue = 100;
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }
        catch (Exception ex)
        {
            vm.MusicPackUpdateStatus = "检查失败";
            vm.StatusText = $"更新失败: {ex.Message}";
            vm.ProgressValue = 100;
        }
    }

    private async Task<List<BeatSaverMap>> GetAllMapsForCurrentPresetAsync(MainViewModel vm)
    {
        bool requiresCache = vm.BeatSaverSearch.RequiresLocalCache(_currentFilterPreset);
        if (requiresCache)
        {
            if (!vm.LocalCache.IsCacheAvailable)
                return new List<BeatSaverMap>();
            return await FilterLocalCacheAsync(vm, _currentFilterPreset!);
        }
        return await vm.BeatSaverSearch.FetchAllMapsForPresetAsync(_currentFilterPreset, useSharedCache: false, pct =>
        {
            Dispatcher.UIThread.Post(() => { vm.ProgressValue = pct / 2; vm.StatusText = $"获取... {pct}%"; });
        }) ?? new List<BeatSaverMap>();
    }

    private async void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        var settingsWindow = new SettingsWindow(vm.Config, vm.LocalCache);
        await settingsWindow.ShowDialog(this);
    }

}
