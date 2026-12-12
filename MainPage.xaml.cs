using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DesktopLayout.Controls;
using DesktopLayout.Services;

namespace DesktopLayout;

/// <summary>
/// The whole app in one view: read the desktop, store layouts as JSON files, preview them and
/// put one back. Everything the user may change lives in the settings dialog opened from here.
/// Every call that talks to Explorer runs on a worker thread so the UI stays live.
/// </summary>
public sealed partial class MainPage : UserControl
{
    private readonly DesktopLayoutService _desktop = new();
    private readonly BackupStore _store;
    private readonly ObservableCollection<LayoutBackup> _backups = [];
    private DesktopSnapshot? _live;
    private string _desktopStatus = "正在读取桌面…";
    private bool _busy;
    private AppSettings _settings = new();
    private ExtraIconCorner _lastCorner;

    public MainPage()
    {
        InitializeComponent();
        _settings = AppSettingsStore.Load();
        _lastCorner = _settings.ExtraIconCorner;
        _store = new BackupStore(_settings.BackupDirectory)
        {
            AutomaticKeepCount = _settings.AutomaticBackupKeepCount,
        };

        BackupList.ItemsSource = _backups;
        Preview.Clear("正在加载备份…");
        Loaded += async (_, _) => await ReloadAsync(readDesktop: true);
    }

    private LayoutBackup? Selected => BackupList.SelectedItem as LayoutBackup;

    /// <summary>
    /// Every checked backup, in list order rather than click order, so a confirm dialog reads
    /// top to bottom the way the list does.
    /// </summary>
    private List<LayoutBackup> SelectedBackups
    {
        get
        {
            var picked = new HashSet<string>(BackupList.SelectedItems.OfType<LayoutBackup>().Select(static b => b.Id));
            return _backups.Where(b => picked.Contains(b.Id)).ToList();
        }
    }

    private async Task ReloadAsync(bool readDesktop)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        SetButtonsEnabled(false);
        try
        {
            // The desktop read is the slow half and the list does not depend on it, so they run
            // side by side and the list paints as soon as the JSON files are in.
            var captureTask = readDesktop ? Task.Run(_desktop.Capture) : null;

            var stored = await Task.Run(_store.LoadAll);
            var selectedId = Selected?.Id;
            _backups.Clear();
            foreach (var backup in stored)
            {
                _backups.Add(backup);
            }

            RestoreSelection(selectedId);
            ListLoadingOverlay.Visibility = Visibility.Collapsed;
            ShowDetail();

            if (captureTask is not null)
            {
                UpdateDesktopStatus(await captureTask);
                // The detail pane marks icons the desktop no longer has, which needs _live.
                ShowDetail();
            }

            _busy = false;
            SetButtonsEnabled(true);
        }
        catch (Exception ex)
        {
            _busy = false;
            SetButtonsEnabled(true);
            ListLoadingOverlay.Visibility = Visibility.Collapsed;
            if (_backups.Count == 0)
            {
                Preview.Clear("备份加载失败");
            }

            Report("无法读取桌面", ex.GetBaseException().Message, InfoBarSeverity.Warning);
            DesktopStatusText.Text = "读取桌面图标失败";
        }
    }

    private async void OnBackupClicked(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        SetButtonsEnabled(false);
        try
        {
            var saved = await Task.Run(() =>
            {
                var snapshot = _desktop.Capture();
                return _store.Save(_store.FromSnapshot(snapshot));
            });

            UpdateDesktopStatus(await Task.Run(_desktop.Capture));

            _backups.Insert(0, saved);
            BackupList.SelectedItem = saved;
            _busy = false;
            SetButtonsEnabled(true);
            ShowDetail();
            Report("备份完成", $"已保存「{saved.Title}」，共 {saved.Icons.Count} 个图标。", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            _busy = false;
            SetButtonsEnabled(true);
            Report("备份失败", ex.GetBaseException().Message, InfoBarSeverity.Warning);
        }
    }

    private async void OnRefreshClicked(object sender, RoutedEventArgs e) => await ReloadAsync(readDesktop: true);

    private async void OnRestoreClicked(object sender, RoutedEventArgs e)
    {
        var backup = Selected;
        if (backup is null || _busy)
        {
            return;
        }

        _busy = true;
        SetButtonsEnabled(false);
        ResultBar.IsOpen = false;
        try
        {
            // Read once so a settings change made while the restore runs cannot split mid-way.
            var corner = _settings.ExtraIconCorner;
            var rescale = _settings.RescaleOnSizeChange;
            var autoBackup = _settings.AutoBackupBeforeRestore;
            _lastCorner = corner;

            // Store the current arrangement first: a restore is otherwise impossible to undo.
            var report = await Task.Run(() =>
            {
                if (autoBackup)
                {
                    _store.Save(_store.FromSnapshot(_desktop.Capture(), automatic: true));
                }

                return _desktop.Restore(backup, corner, rescale);
            });

            UpdateDesktopStatus(await Task.Run(_desktop.Capture));

            var stored = await Task.Run(_store.LoadAll);
            var selectedId = backup.Id;
            _backups.Clear();
            foreach (var item in stored)
            {
                _backups.Add(item);
            }

            RestoreSelection(selectedId);
            _busy = false;
            SetButtonsEnabled(true);
            ShowDetail(report);
        }
        catch (Exception ex)
        {
            _busy = false;
            SetButtonsEnabled(true);
            Report("恢复失败", ex.GetBaseException().Message, InfoBarSeverity.Warning);
        }
    }

    private async void OnDeleteClicked(object sender, RoutedEventArgs e) => await DeleteSelectedBackupsAsync();

    private async void OnBackupListPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Delete)
        {
            return;
        }

        e.Handled = true;
        await DeleteSelectedBackupsAsync();
    }

    /// <summary>
    /// Confirms, then deletes every picked backup. Reached from the button and from the Delete key,
    /// so it carries its own busy guard and reports the outcome in the result bar.
    /// </summary>
    private async Task DeleteSelectedBackupsAsync()
    {
        var targets = SelectedBackups;
        if (targets.Count == 0 || _busy)
        {
            return;
        }

        var batch = targets.Count > 1;
        var dialog = new DialogWindow
        {
            Title = batch ? $"删除 {targets.Count} 个备份" : "删除备份",
            Body = TextBody(batch
                ? $"确定要删除选中的 {targets.Count} 个备份吗？此操作无法撤销。\n\n{Describe(targets)}"
                : $"确定要删除「{targets[0].Title}」吗？此操作无法撤销。"),
            PrimaryButtonText = batch ? $"删除 {targets.Count} 个" : "删除",
            CloseButtonText = "取消",
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        // Whatever sat above the first deleted row becomes the new selection, so the detail pane
        // keeps showing something instead of going blank.
        var anchor = _backups.IndexOf(targets[0]);
        _busy = true;
        SetButtonsEnabled(false);
        try
        {
            // One locked or read-only file must not abort the rest, and must not leave the list
            // claiming a backup is gone while its file is still on disk.
            var (deleted, errors) = await Task.Run(() =>
            {
                var gone = new List<LayoutBackup>();
                var failed = new List<string>();
                foreach (var target in targets)
                {
                    try
                    {
                        _store.Delete(target);
                        gone.Add(target);
                    }
                    catch (Exception ex)
                    {
                        failed.Add($"{target.Title}：{ex.GetBaseException().Message}");
                    }
                }

                return (gone, failed);
            });

            foreach (var target in deleted)
            {
                _backups.Remove(target);
            }

            _busy = false;
            SetButtonsEnabled(true);
            if (deleted.Count == 0)
            {
                ShowDetail();
                Report("删除失败", errors.Count == 0 ? "备份文件没有被删除。" : errors[0], InfoBarSeverity.Warning);
                return;
            }

            SelectOnly(_backups.Count == 0 ? -1 : Math.Min(anchor, _backups.Count - 1));
            ShowDetail();
            var done = deleted.Count == 1
                ? $"已删除「{deleted[0].Title}」。"
                : $"已删除 {deleted.Count} 个备份。";
            if (errors.Count > 0)
            {
                Report("已删除，但有提示", $"{done}另有 {errors.Count} 个删除失败（{errors[0]}）。", InfoBarSeverity.Warning);
                return;
            }

            Report("删除完成", done, InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            _busy = false;
            SetButtonsEnabled(true);
            Report("删除失败", ex.GetBaseException().Message, InfoBarSeverity.Warning);
        }
    }

    /// <summary>A wrapping text block, used as the body of a confirm dialog.</summary>
    private static TextBlock TextBody(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        MaxWidth = 480,
        Margin = new Thickness(0),
    };

    /// <summary>Collapses the list back to one selected row, or to none at all.</summary>
    private void SelectOnly(int index)
    {
        // Assigning SelectedItem replaces the whole selection; null clears it. Doing it in two
        // steps also clears the batch when the anchor index itself does not change.
        BackupList.SelectedItem = null;
        if (index >= 0 && index < _backups.Count)
        {
            BackupList.SelectedItem = _backups[index];
        }
    }

    /// <summary>Short bulleted list for the confirm dialog, capped so a large batch still fits.</summary>
    private static string Describe(IReadOnlyList<LayoutBackup> targets)
    {
        const int shown = 8;
        var lines = targets.Take(shown).Select(static t => $"· {t.Title}");
        var text = string.Join("\n", lines);
        return targets.Count > shown ? $"{text}\n· …等共 {targets.Count} 个" : text;
    }

    private void OnClearSelectionClicked(object sender, RoutedEventArgs e)
    {
        var anchor = Selected is { } current ? _backups.IndexOf(current) : 0;
        SelectOnly(_backups.Count == 0 ? -1 : MathX.Clamp(anchor, 0, _backups.Count - 1));
    }

    private async void OnRenameClicked(object sender, RoutedEventArgs e)
    {
        var backup = Selected;
        if (backup is null)
        {
            return;
        }

        var input = new TextBox { Text = backup.Title, MinWidth = 320 };
        var dialog = new DialogWindow
        {
            Title = "重命名备份",
            Body = input,
            PrimaryButtonText = "保存",
            CloseButtonText = "取消",
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var title = input.Text.Trim();
        if (title.Length == 0)
        {
            return;
        }

        var updated = await Task.Run(() => _store.Rename(backup, title));
        var index = _backups.IndexOf(backup);
        if (index >= 0)
        {
            _backups[index] = updated;
        }

        BackupList.SelectedItem = updated;
    }

    private async void OnSettingsClicked(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var view = new SettingsView();
        view.LoadFrom(_settings, _backups.Count);

        var dialog = new DialogWindow
        {
            Title = "设置",
            ShowTitle = false,
            Body = view,
            PrimaryButtonText = "保存",
            CloseButtonText = "取消",
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        if (!view.HasValidBackupDirectory)
        {
            Report("设置未保存", "备份保存路径不可用，请在设置里重新选择。", InfoBarSeverity.Warning);
            return;
        }

        var updated = view.ToSettings(_settings);
        var moved = !AppSettingsStore.SameDirectory(_settings.BackupDirectory, updated.BackupDirectory);
        var requestedAutoStart = view.AutoStartRequested;

        _busy = true;
        SetButtonsEnabled(false);
        List<string> notes;
        bool ok;
        try
        {
            (notes, ok) = await Task.Run(() => ApplySettings(updated, requestedAutoStart));
        }
        catch (Exception ex)
        {
            _busy = false;
            SetButtonsEnabled(true);
            Report("设置未保存", ex.GetBaseException().Message, InfoBarSeverity.Warning);
            return;
        }

        _settings = updated;
        AutoArrangeBar.IsOpen = _live?.AutoArrange == true && updated.WarnAutoArrange;
        _busy = false;
        SetButtonsEnabled(true);

        // A new folder means a different set of backups, so the list has to be read again.
        if (moved)
        {
            await ReloadAsync(readDesktop: false);
        }

        var message = notes.Count == 0 ? "已更新恢复选项。" : string.Join("；", notes) + "。";
        Report(ok ? "设置已保存" : "设置已保存，但有提示", message, ok ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
    }

    /// <summary>
    /// Persists the settings and applies the two that reach outside the app: moving the backup
    /// folder, and the Windows startup entry. Returns what happened for the result bar, plus
    /// false when one of the steps could not be completed.
    /// </summary>
    private (List<string> Notes, bool Ok) ApplySettings(AppSettings updated, bool autoStartRequested)
    {
        var notes = new List<string>();
        var ok = true;

        if (!AppSettingsStore.SameDirectory(_settings.BackupDirectory, updated.BackupDirectory))
        {
            var copied = _store.RelocateTo(updated.BackupDirectory);
            notes.Add(copied > 0
                ? $"{copied} 个备份已复制到「{updated.BackupDirectory}」，原文件夹里的文件保留"
                : $"备份改存到「{updated.BackupDirectory}」");
        }

        _store.AutomaticKeepCount = updated.AutomaticBackupKeepCount;

        if (autoStartRequested != AutoStartManager.IsEnabled())
        {
            var error = AutoStartManager.SetEnabled(autoStartRequested);
            if (error is null)
            {
                notes.Add(autoStartRequested ? "已开启开机自启动" : "已关闭开机自启动");
            }
            else
            {
                ok = false;
                notes.Add(error);
            }
        }

        AppSettingsStore.Save(updated);
        return (notes, ok);
    }

    private void OnBackupSelectionChanged(object sender, SelectionChangedEventArgs e) => ShowDetail();

    private void RestoreSelection(string? id)
    {
        if (id is null || _backups.Count == 0)
        {
            BackupList.SelectedIndex = 0;
            return;
        }

        var match = _backups.FirstOrDefault(b => b.Id == id);
        BackupList.SelectedIndex = match is null ? 0 : _backups.IndexOf(match);
    }

    private void ShowDetail(RestoreReport? report = null)
    {
        var picked = SelectedBackups;
        UpdateSelectionBar(picked.Count);

        if (picked.Count == 0)
        {
            DetailActions.Visibility = Visibility.Collapsed;
            DetailTitle.Text = _backups.Count == 0 ? "还没有备份" : "选择一个备份";
            DetailSubtitle.Text = _backups.Count == 0
                ? "点击“备份当前布局”，把现在桌面上的图标位置存下来。"
                : "预览会显示图标在桌面上的位置。";
            Preview.Clear(_backups.Count == 0 ? "还没有备份" : "选择一个备份即可查看布局预览");
            if (report is null)
            {
                ResultBar.IsOpen = false;
            }

            return;
        }

        if (picked.Count > 1)
        {
            // Restoring or renaming one of several would be a guess, so only the batch delete stays.
            DetailActions.Visibility = Visibility.Visible;
            RestoreButton.Visibility = Visibility.Collapsed;
            RenameButton.Visibility = Visibility.Collapsed;
            DeleteButtonLabel.Text = $"删除这 {picked.Count} 个";
            DetailTitle.Text = $"已选中 {picked.Count} 个备份";
            DetailSubtitle.Text = "恢复和重命名一次只能针对一个备份。";
            Preview.Clear($"已选中 {picked.Count} 个备份，取消多选后可查看预览");
            if (report is null)
            {
                ResultBar.IsOpen = false;
            }

            return;
        }

        var backup = picked[0];
        RestoreButton.Visibility = Visibility.Visible;
        RenameButton.Visibility = Visibility.Visible;
        DeleteButtonLabel.Text = "删除";
        DetailActions.Visibility = Visibility.Visible;
        DetailTitle.Text = backup.Title;
        var backupGeometry = backup.ScreenWidth > 0
            ? $"分辨率 {backup.ScreenWidth}×{backup.ScreenHeight} · 缩放 {backup.ScalePercent}%"
            : $"图标区域 {backup.ViewWidth}×{backup.ViewHeight}";
        var backupIconSize = ShellIconSize.Label(backup.IconExtent);
        DetailSubtitle.Text = backupIconSize is null
            ? $"{backup.DisplayTime} · {backup.Icons.Count} 个图标 · {backupGeometry}"
            : $"{backup.DisplayTime} · {backup.Icons.Count} 个图标 · {backupGeometry} · {backupIconSize}";

        // Names the backup holds that the desktop no longer has: restoring skips exactly these.
        var ignored = _live is null
            ? null
            : backup.Icons
                .Select(static icon => icon.Name)
                .Except(_live.Icons.Select(static icon => icon.Name), StringComparer.OrdinalIgnoreCase)
                .ToList();

        Preview.Show(backup.Icons, backup.ViewWidth, backup.ViewHeight, backup.CellWidth, backup.CellHeight,
            ignored, backup.OriginX, backup.OriginY, backup.IconExtent);

        if (report is not null)
        {
            DescribeRestore(report);
        }
        else
        {
            ResultBar.IsOpen = false;
        }
    }

    private void DescribeRestore(RestoreReport report)
    {
        var parts = new List<string> { $"已恢复 {report.Restored} 个图标" };
        if (report.MissingFromDesktop.Count > 0)
        {
            parts.Add($"忽略 {report.MissingFromDesktop.Count} 个桌面已不存在的图标（{Join(report.MissingFromDesktop)}）");
        }

        if (report.MovedToCorner.Count > 0)
        {
            parts.Add($"{report.MovedToCorner.Count} 个新增图标已统一放到{LayoutOptions.CornerName(_lastCorner)}（{Join(report.MovedToCorner)}）");
        }

        if (report.Rescaled)
        {
            parts.Add("桌面尺寸与备份时不同，已按比例缩放");
        }

        if (report.Warning is { } warning)
        {
            Report("已恢复，但有提示", string.Join("；", parts) + "。" + warning, InfoBarSeverity.Warning);
            return;
        }

        Report("恢复完成", string.Join("；", parts) + "。", InfoBarSeverity.Success);
    }

    private static string Join(IReadOnlyList<string> names) =>
        names.Count <= 4 ? string.Join("、", names) : string.Join("、", names.Take(3)) + $"…等 {names.Count} 个";

    private void Report(string title, string message, InfoBarSeverity severity)
    {
        ResultBar.Title = title;
        ResultBar.Message = message;
        ResultBar.Severity = severity;
        ResultBar.IsOpen = true;
    }

    private void SetButtonsEnabled(bool enabled)
    {
        BackupButton.IsEnabled = enabled;
        RefreshButton.IsEnabled = enabled;
        SettingsButton.IsEnabled = enabled;
        RestoreButton.IsEnabled = enabled;
        DeleteButton.IsEnabled = enabled;
        RenameButton.IsEnabled = enabled;
        ClearSelectionButton.IsEnabled = enabled;
        SelectAllButton.IsEnabled = enabled;
        DesktopStatusText.Text = enabled ? _desktopStatus : "正在与桌面图标通信…";
    }

    /// <summary>Keeps the batch controls above the list in step with how many backups are picked.</summary>
    private void UpdateSelectionBar(int count)
    {
        var batch = count > 1;
        SelectionCountText.Visibility = batch ? Visibility.Visible : Visibility.Collapsed;
        SelectionCountText.Text = $"已选 {count} 项";
        ClearSelectionButton.Visibility = batch ? Visibility.Visible : Visibility.Collapsed;
        // 全选 stays available in batch mode too: picking a few and then wanting all of them is
        // the common case, and hiding the button would leave no way back.
        SelectAllButton.Visibility = _backups.Count < 2 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnSelectAllClicked(object sender, RoutedEventArgs e) => BackupList.SelectAll();

    /// <summary>Records what the desktop looks like right now, for the header line.</summary>
    private void UpdateDesktopStatus(DesktopSnapshot snapshot)
    {
        _live = snapshot;
        AutoArrangeBar.IsOpen = snapshot.AutoArrange && _settings.WarnAutoArrange;
        var iconSize = ShellIconSize.Label(snapshot.IconExtent);
        _desktopStatus = snapshot.ScreenWidth > 0
            ? $"桌面当前有 {snapshot.Icons.Count} 个图标 · 分辨率 {snapshot.ScreenWidth}×{snapshot.ScreenHeight} · 缩放 {snapshot.ScalePercent}%"
            : $"桌面当前有 {snapshot.Icons.Count} 个图标 · 缩放 {snapshot.ScalePercent}%";
        if (iconSize is not null)
        {
            _desktopStatus += $" · {iconSize}";
        }
        DesktopStatusText.Text = _desktopStatus;
    }
}
