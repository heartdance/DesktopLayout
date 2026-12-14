using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopLayout.Controls;
using DesktopLayout.Services;

namespace DesktopLayout;

/// <summary>
/// The whole app in one view: read the desktop, store layouts as JSON files, preview them and
/// put one back. Everything the user may change lives in the settings dialog opened from here.
/// Every call that talks to Explorer runs on a worker thread so the UI stays live.
/// Text comes from <see cref="Loc"/>; XAML labels switch live, and <see cref="ApplyLanguage"/>
/// re-runs the passes that assign text from code.
/// </summary>
public sealed partial class MainPage : UserControl
{
    /// <summary>Marks that the header line is derived from the live snapshot rather than a fixed message.</summary>
    private const string StatusFromSnapshot = "snapshot";

    private readonly DesktopLayoutService _desktop = new();
    private readonly BackupStore _store;
    private readonly ObservableCollection<LayoutBackup> _backups = [];
    private DesktopSnapshot? _live;
    private string _desktopStatusKey = "MainDesktopLoading";
    private RestoreReport? _lastReport;
    private bool _busy;
    private AppSettings _settings = new();
    private ExtraIconCorner _lastCorner;
    private TextBlock? _renameGlyph;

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
        Preview.Clear("MainBackupsLoading");
        Loc.LanguageChanged += (_, _) => ApplyLanguage();
        // Detail title/time carry a brush read at build time, so redraw the detail on a theme switch.
        ThemeService.ThemeChanged += (_, _) => ShowDetail(_lastReport);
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
                Preview.Clear("MainBackupLoadFailed");
            }

            Report(Loc.Get("MainReadFailedTitle"), ex.GetBaseException().Message, InfoBarSeverity.Warning);
            _desktopStatusKey = "MainReadFailedStatus";
            DesktopStatusText.Text = Loc.Get("MainReadFailedStatus");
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
            Report(
                Loc.Get("MainBackupDoneTitle"),
                Loc.Format("MainBackupSaved", saved.Title, saved.Icons.Count),
                InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            _busy = false;
            SetButtonsEnabled(true);
            Report(Loc.Get("MainBackupFailedTitle"), ex.GetBaseException().Message, InfoBarSeverity.Warning);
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
            Report(Loc.Get("MainRestoreFailedTitle"), ex.GetBaseException().Message, InfoBarSeverity.Warning);
        }
    }

    /// <summary>
    /// Refills the selected backup with how the desktop looks right now. The desktop is left alone —
    /// only the JSON file changes — so the confirm dialog has to say that, or the button reads as
    /// another way of touching the icons.
    /// </summary>
    private async void OnReplaceClicked(object sender, RoutedEventArgs e)
    {
        var backup = Selected;
        if (backup is null || _busy)
        {
            return;
        }

        var dialog = new DialogWindow
        {
            Title = Loc.Get("MainReplaceTitle"),
            Body = TextBody(Loc.Format("MainReplaceBody", backup.Title)),
            PrimaryButtonText = Loc.Get("MainReplaceConfirm"),
            CloseButtonText = Loc.Get("DialogCancel"),
        };

        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        _busy = true;
        SetButtonsEnabled(false);
        ResultBar.IsOpen = false;
        try
        {
            // One desktop read feeds both the stored layout and the header line.
            var (snapshot, updated) = await Task.Run(() =>
            {
                var live = _desktop.Capture();
                return (live, _store.Replace(backup, live));
            });

            UpdateDesktopStatus(snapshot);

            // The capture is the newest one, so the row belongs at the top of a time-sorted list.
            var index = _backups.IndexOf(backup);
            if (index >= 0)
            {
                _backups.RemoveAt(index);
            }

            _backups.Insert(0, updated);
            BackupList.SelectedItem = updated;

            _busy = false;
            SetButtonsEnabled(true);
            ShowDetail();
            Report(
                Loc.Get("MainReplaceDoneTitle"),
                Loc.Format("MainReplaceDone", updated.Title, updated.Icons.Count),
                InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            _busy = false;
            SetButtonsEnabled(true);
            Report(Loc.Get("MainReplaceFailedTitle"), ex.GetBaseException().Message, InfoBarSeverity.Warning);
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
            Title = batch ? Loc.Format("MainDeleteTitleBatch", targets.Count) : Loc.Get("MainDeleteTitleSingle"),
            Body = TextBody(batch
                ? Loc.Format("MainDeleteBodyBatch", targets.Count) + "\n\n" + Describe(targets)
                : Loc.Format("MainDeleteBodySingle", targets[0].Title)),
            PrimaryButtonText = batch ? Loc.Format("MainDeleteConfirmBatch", targets.Count) : Loc.Get("MainDeleteConfirmSingle"),
            CloseButtonText = Loc.Get("DialogCancel"),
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
                        failed.Add(Loc.Format("MainDeleteFailedItem", target.Title, ex.GetBaseException().Message));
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
                Report(
                    Loc.Get("MainDeleteFailedTitle"),
                    errors.Count == 0 ? Loc.Get("MainDeleteNothingDeleted") : errors[0],
                    InfoBarSeverity.Warning);
                return;
            }

            SelectOnly(_backups.Count == 0 ? -1 : Math.Min(anchor, _backups.Count - 1));
            ShowDetail();
            var done = deleted.Count == 1
                ? Loc.Format("MainDeleteSingleDone", deleted[0].Title)
                : Loc.Format("MainDeleteBatchDone", deleted.Count);
            if (errors.Count > 0)
            {
                Report(
                    Loc.Get("MainDeletePartialTitle"),
                    Loc.Format("MainDeletePartial", done, errors.Count, errors[0]),
                    InfoBarSeverity.Warning);
                return;
            }

            Report(Loc.Get("MainDeleteDoneTitle"), done, InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            _busy = false;
            SetButtonsEnabled(true);
            Report(Loc.Get("MainDeleteFailedTitle"), ex.GetBaseException().Message, InfoBarSeverity.Warning);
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
        var lines = targets.Take(shown).Select(static t => Loc.Format("MainDeleteListItem", t.Title));
        var text = string.Join("\n", lines);
        return targets.Count > shown ? text + "\n" + Loc.Format("MainDeleteListTotal", targets.Count) : text;
    }

    private void OnClearSelectionClicked(object sender, RoutedEventArgs e)
    {
        var anchor = Selected is { } current ? _backups.IndexOf(current) : 0;
        SelectOnly(_backups.Count == 0 ? -1 : MathX.Clamp(anchor, 0, _backups.Count - 1));
    }

    /// <summary>Swaps the detail title for the inline edit box; the rename is applied in place, no dialog.</summary>
    private void OnRenameClicked(object sender, RoutedEventArgs e)
    {
        var backup = Selected;
        if (backup is null || _busy)
        {
            return;
        }

        RenameBox.Text = backup.Title;
        DetailTitle.Visibility = Visibility.Collapsed;
        RenameEditHost.Visibility = Visibility.Visible;
        // Focus needs the layout pass that makes the box visible to run first.
        RenameBox.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            RenameBox.Focus();
            RenameBox.SelectAll();
        }));
    }

    private async void OnRenameConfirmed(object sender, RoutedEventArgs e)
    {
        var backup = Selected;
        var title = RenameBox.Text.Trim();
        ExitRenameEdit();
        if (backup is null || title.Length == 0 || title == backup.Title)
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

    private void OnRenameCancelled(object sender, RoutedEventArgs e) => ExitRenameEdit();

    private void OnRenameBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnRenameConfirmed(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            OnRenameCancelled(sender, e);
            e.Handled = true;
        }
    }

    private void ExitRenameEdit()
    {
        DetailTitle.Visibility = Visibility.Visible;
        RenameEditHost.Visibility = Visibility.Collapsed;
    }

    private async void OnSettingsClicked(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var view = new SettingsView();
        view.LoadFrom(_settings, _backups.Count);
        view.Changed += OnSettingChanged;

        // No buttons at all: options apply as they are edited, the path has its own confirm row,
        // and the title bar closes the dialog.
        var dialog = new DialogWindow
        {
            Title = Loc.Get("MainSettingsDialogTitle"),
            ShowTitle = false,
            Body = view,
            ShowButtons = false,
        };

        await dialog.ShowAsync();
        view.Changed -= OnSettingChanged;
    }

    private async void OnSettingChanged(object? sender, EventArgs e)
    {
        if (sender is SettingsView view)
        {
            await ApplyLiveAsync(view);
        }
    }

    /// <summary>
    /// Saves and applies whatever the dialog holds right now. The view is disabled while the work
    /// runs, so one change finishes before the next can start. Failures land in the view's status
    /// line instead of the page's bar, which sits behind the modal dialog.
    /// </summary>
    private async Task ApplyLiveAsync(SettingsView view)
    {
        var updated = view.ToSettings(_settings);

        // Switch the language before the work runs, so the notes it collects are already in it.
        var languageChanged = Loc.Preference != Loc.ParsePreference(updated.Language);
        if (languageChanged)
        {
            Loc.Apply(Loc.ParsePreference(updated.Language));
        }

        var themeChanged = ThemeService.Preference != ThemeService.ParsePreference(updated.Theme);
        if (themeChanged)
        {
            ThemeService.Apply(ThemeService.ParsePreference(updated.Theme));
        }

        var moved = !AppSettingsStore.SameDirectory(_settings.BackupDirectory, updated.BackupDirectory);
        var requestedAutoStart = view.AutoStartRequested;

        view.IsEnabled = false;
        view.ShowStatus("", isError: false);
        List<string> notes;
        bool ok;
        try
        {
            (notes, ok) = await Task.Run(() => ApplySettings(updated, requestedAutoStart, languageChanged));
        }
        catch (Exception ex)
        {
            view.IsEnabled = true;
            view.ShowStatus(ex.GetBaseException().Message, isError: true);
            return;
        }

        view.IsEnabled = true;
        _settings = updated;
        AutoArrangeBar.IsOpen = _live?.AutoArrange == true && updated.WarnAutoArrange;

        // A new folder means a different set of backups, so the list has to be read again.
        if (moved)
        {
            await ReloadAsync(readDesktop: false);
        }

        // Rows hold language-dependent text computed by the model, so a language switch redraws them.
        if (languageChanged)
        {
            RebuildBackupRows();
        }

        view.MarkApplied(updated, _backups.Count);
        view.ShowStatus(string.Join(Loc.Get("CommonNoteSep"), notes), isError: !ok);
    }

    /// <summary>
    /// Persists the settings and applies the two that reach outside the app: moving the backup
    /// folder, and the Windows startup entry. Returns what happened for the result bar, plus
    /// false when one of the steps could not be completed.
    /// </summary>
    private (List<string> Notes, bool Ok) ApplySettings(AppSettings updated, bool autoStartRequested, bool languageChanged)
    {
        var notes = new List<string>();
        var ok = true;

        if (!AppSettingsStore.SameDirectory(_settings.BackupDirectory, updated.BackupDirectory))
        {
            var copied = _store.RelocateTo(updated.BackupDirectory);
            notes.Add(copied > 0
                ? Loc.Format("MainSettingCopiedBackups", copied, updated.BackupDirectory)
                : Loc.Format("MainSettingMovedFolder", updated.BackupDirectory));
        }

        _store.AutomaticKeepCount = updated.AutomaticBackupKeepCount;

        if (autoStartRequested != AutoStartManager.IsEnabled())
        {
            var error = AutoStartManager.SetEnabled(autoStartRequested);
            if (error is null)
            {
                notes.Add(autoStartRequested ? Loc.Get("MainSettingAutoStartOn") : Loc.Get("MainSettingAutoStartOff"));
            }
            else
            {
                ok = false;
                notes.Add(error);
            }
        }
        else if (languageChanged && autoStartRequested)
        {
            // The shortcut carries the app name as its description, so rewrite it in the new language.
            AutoStartManager.SetEnabled(true);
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
        // A selection change or refresh abandons any half-finished inline rename.
        ExitRenameEdit();
        _lastReport = report;
        var picked = SelectedBackups;
        UpdateSelectionBar(picked.Count);

        if (picked.Count == 0)
        {
            DetailActions.Visibility = Visibility.Collapsed;
            var empty = _backups.Count == 0;
            _renameGlyph = null;
            DetailTitle.Text = Loc.Get(empty ? "MainDetailNoBackups" : "MainSelectBackup");
            DetailSubtitle.Text = Loc.Get(empty ? "MainDetailNoBackupsHint" : "MainDetailSelectHint");
            Preview.Clear(empty ? "MainDetailNoBackups" : "MainPreviewSelectHint");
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
            ReplaceButton.Visibility = Visibility.Collapsed;
            DeleteButtonLabel.Text = Loc.Format("MainDeleteLabelBatch", picked.Count);
            _renameGlyph = null;
            DetailTitle.Text = Loc.Format("MainDetailMultiTitle", picked.Count);
            DetailSubtitle.Text = Loc.Get("MainDetailMultiHint");
            Preview.Clear("MainPreviewMultiSelected", picked.Count);
            if (report is null)
            {
                ResultBar.IsOpen = false;
            }

            return;
        }

        var backup = picked[0];
        RestoreButton.Visibility = Visibility.Visible;
        DeleteButtonLabel.Text = Loc.Get("MainDeleteButton");
        DetailActions.Visibility = Visibility.Visible;
        SetDetailTitle(backup.Title, backup.DisplayTime);
        var backupGeometry = backup.ScreenWidth > 0
            ? Loc.Format("MainDetailScreen", backup.ScreenWidth, backup.ScreenHeight, backup.ScalePercent)
            : Loc.Format("MainDetailIconArea", backup.ViewWidth, backup.ViewHeight);
        var parts = new List<string>
        {
            Loc.Format("ModelIconsCount", backup.Icons.Count),
            backupGeometry,
        };
        var backupIconSize = ShellIconSize.Label(backup.IconExtent);
        if (backupIconSize is not null)
        {
            parts.Add(backupIconSize);
        }

        DetailSubtitle.Text = string.Join(Loc.Get("CommonDotSep"), parts);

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
        var parts = new List<string> { Loc.Format("MainRestoreCount", report.Restored) };
        if (report.MissingFromDesktop.Count > 0)
        {
            parts.Add(Loc.Format("MainRestoreIgnored", report.MissingFromDesktop.Count, Join(report.MissingFromDesktop)));
        }

        if (report.MovedToCorner.Count > 0)
        {
            parts.Add(Loc.Format(
                "MainRestoreCorner",
                report.MovedToCorner.Count,
                LayoutOptions.CornerName(_lastCorner),
                Join(report.MovedToCorner)));
        }

        if (report.Rescaled)
        {
            parts.Add(Loc.Get("MainRestoreRescaled"));
        }

        var message = Loc.Format("CommonSentence", string.Join(Loc.Get("CommonNoteSep"), parts)) + report.Warning;
        if (report.Warning is not null)
        {
            Report(Loc.Get("MainRestoreWarnTitle"), message, InfoBarSeverity.Warning);
            return;
        }

        Report(Loc.Get("MainRestoreDoneTitle"), message, InfoBarSeverity.Success);
    }

    private static string Join(IReadOnlyList<string> names)
    {
        var separator = Loc.Get("CommonListSep");
        return names.Count <= 4
            ? string.Join(separator, names)
            : string.Join(separator, names.Take(3)) + Loc.Format("MainNamesMore", names.Count);
    }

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
        ReplaceButton.IsEnabled = enabled;
        DeleteButton.IsEnabled = enabled;
        if (_renameGlyph is { } glyph)
        {
            glyph.IsEnabled = enabled;
        }
        ClearSelectionButton.IsEnabled = enabled;
        SelectAllButton.IsEnabled = enabled;
        DesktopStatusText.Text = enabled ? StatusLine() : Loc.Get("MainBusy");
    }

    /// <summary>Keeps the batch controls above the list in step with how many backups are picked.</summary>
    private void UpdateSelectionBar(int count)
    {
        var batch = count > 1;
        SelectionCountText.Visibility = batch ? Visibility.Visible : Visibility.Collapsed;
        SelectionCountText.Text = Loc.Format("MainSelectedCount", count);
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
        _desktopStatusKey = StatusFromSnapshot;
        AutoArrangeBar.IsOpen = snapshot.AutoArrange && _settings.WarnAutoArrange;
        DesktopStatusText.Text = BuildDesktopStatus(snapshot);
    }

    private string StatusLine() =>
        _desktopStatusKey == StatusFromSnapshot && _live is { } snapshot
            ? BuildDesktopStatus(snapshot)
            : Loc.Get(_desktopStatusKey);

    private static string BuildDesktopStatus(DesktopSnapshot snapshot)
    {
        var text = snapshot.ScreenWidth > 0
            ? Loc.Format("MainStatusWithScreen", snapshot.Icons.Count, snapshot.ScreenWidth, snapshot.ScreenHeight, snapshot.ScalePercent)
            : Loc.Format("MainStatusScaleOnly", snapshot.Icons.Count, snapshot.ScalePercent);
        var iconSize = ShellIconSize.Label(snapshot.IconExtent);
        return iconSize is null ? text : text + Loc.Get("CommonDotSep") + iconSize;
    }

    /// <summary>
    /// Backup name in the title's normal weight, the edit glyph right behind it, the timestamp
    /// trailing as small grey text.
    /// </summary>
    private void SetDetailTitle(string title, string time)
    {
        DetailTitle.Inlines.Clear();
        DetailTitle.Inlines.Add(new Run(title));
        DetailTitle.Inlines.Add(BuildRenameGlyph());
        DetailTitle.Inlines.Add(new Run("  " + time)
        {
            FontSize = 12,
            FontWeight = FontWeights.Normal,
            Foreground = (Brush)FindResource("TextFillColorSecondaryBrush"),
        });
    }

    /// <summary>
    /// The rename command as a bare pencil glued to the name's right edge instead of a button.
    /// Rebuilt on every detail refresh, so its tooltip and brushes follow language and theme switches.
    /// </summary>
    private Inline BuildRenameGlyph()
    {
        var glyph = new TextBlock
        {
            Text = "\uE70F",
            Style = (Style)FindResource("GlyphActionStyle"),
            ToolTip = Loc.Get("MainRenameButton"),
            IsEnabled = !_busy,
        };
        glyph.MouseLeftButtonUp += OnRenameClicked;
        _renameGlyph = glyph;
        return new InlineUIContainer(glyph) { BaselineAlignment = BaselineAlignment.Center };
    }

    /// <summary>
    /// Re-runs every text pass after a language switch. The XAML labels are DynamicResources and
    /// already updated themselves; what is left is the text assigned from code and the list rows,
    /// whose summary comes from computed properties the bindings have no reason to re-read.
    /// </summary>
    private void ApplyLanguage()
    {
        DesktopStatusText.Text = _busy ? Loc.Get("MainBusy") : StatusLine();
        RebuildBackupRows();
        ShowDetail(_lastReport);
    }

    /// <summary>Re-creates the list rows and puts the same backups back into the selection.</summary>
    private void RebuildBackupRows()
    {
        var picked = new HashSet<string>(SelectedBackups.Select(static b => b.Id));
        BackupList.ItemsSource = null;
        BackupList.ItemsSource = _backups;
        foreach (var backup in _backups)
        {
            if (picked.Contains(backup.Id))
            {
                BackupList.SelectedItems.Add(backup);
            }
        }
    }
}
