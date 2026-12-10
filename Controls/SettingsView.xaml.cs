using System.Diagnostics;
using System.IO;
using DesktopLayout.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace DesktopLayout.Controls;

/// <summary>
/// Body of the settings dialog, hosted by the page inside a ContentDialog. It only reads and
/// writes its own controls: the page decides which changes mean copying backups to a new folder
/// or touching the Windows startup entry, so that work stays on the page's worker thread.
/// </summary>
public sealed partial class SettingsView : UserControl
{
    /// <summary>The few counts worth offering; a hand edited value is added to the list on demand.</summary>
    private static readonly int[] KeepCountChoices = [3, 5, 10, 20];

    private readonly Microsoft.UI.WindowId _windowId;
    private string _originalBackupDirectory = AppSettings.DefaultBackupDirectory;
    private int _originalBackupCount;

    public SettingsView()
    {
        InitializeComponent();
        CornerComboBox.ItemsSource = LayoutOptions.CornerNames;
        AutoBackupSwitch.Toggled += (_, _) => KeepCountBox.IsEnabled = AutoBackupSwitch.IsOn;
        BackupPathBox.TextChanged += (_, _) => UpdateBackupPathHint();
    }

    /// <summary>The folder picker needs the window it belongs to, hence this overload.</summary>
    public SettingsView(Window owner)
        : this()
    {
        _windowId = owner.AppWindow.Id;
    }

    /// <summary>Fills the controls from the stored settings and from what the system says about startup.</summary>
    public void LoadFrom(AppSettings settings, int backupCount)
    {
        _originalBackupDirectory = settings.BackupDirectory;
        _originalBackupCount = backupCount;

        CornerComboBox.SelectedIndex = Math.Clamp((int)settings.ExtraIconCorner, 0, LayoutOptions.CornerNames.Length - 1);
        RescaleSwitch.IsOn = settings.RescaleOnSizeChange;
        AutoBackupSwitch.IsOn = settings.AutoBackupBeforeRestore;
        LoadKeepCounts(Math.Clamp(settings.AutomaticBackupKeepCount, 1, 99));
        KeepCountBox.IsEnabled = settings.AutoBackupBeforeRestore;
        AutoArrangeWarnSwitch.IsOn = settings.WarnAutoArrange;

        BackupPathBox.Text = settings.BackupDirectory;
        UpdateBackupPathHint();

        AutoStartSwitch.IsOn = AutoStartManager.IsEnabled();
        AutoStartSwitch.IsEnabled = AutoStartManager.IsSupported;
        AutoStartHint.Text = AutoStartManager.IsSupported
            ? "在本用户的“启动”文件夹里放一个快捷方式，任务管理器的“启动”里可以看到。"
            : "找不到本程序的启动路径，开机自启动不可用。";
    }

    /// <summary>The settings as they stand in the dialog right now.</summary>
    public AppSettings ToSettings(AppSettings current) =>
        current with
        {
            ExtraIconCorner = (ExtraIconCorner)CornerComboBox.SelectedIndex,
            RescaleOnSizeChange = RescaleSwitch.IsOn,
            AutoBackupBeforeRestore = AutoBackupSwitch.IsOn,
            AutomaticBackupKeepCount = KeepCount,
            BackupDirectory = BackupPathBox.Text.Trim(),
            WarnAutoArrange = AutoArrangeWarnSwitch.IsOn,
        };

    public bool AutoStartRequested => AutoStartSwitch.IsOn;

    public bool BackupDirectoryChanged => !AppSettingsStore.SameDirectory(_originalBackupDirectory, BackupPathBox.Text);

    /// <summary>True when the typed path names a folder that can be used.</summary>
    public bool HasValidBackupDirectory
    {
        get
        {
            try
            {
                AppSettingsStore.ValidateBackupDirectory(BackupPathBox.Text);
                return true;
            }
            catch (DesktopLayoutException)
            {
                return false;
            }
        }
    }

    /// <summary>Offers the usual counts, plus the stored one when it is not among them.</summary>
    private void LoadKeepCounts(int stored)
    {
        int[] choices = KeepCountChoices.Contains(stored)
            ? KeepCountChoices
            : [.. KeepCountChoices.Append(stored).OrderBy(static count => count)];

        KeepCountBox.ItemsSource = choices;
        KeepCountBox.SelectedItem = stored;
    }

    private int KeepCount => KeepCountBox.SelectedItem as int? ?? AppSettings.DefaultAutomaticKeepCount;

    private async void OnBrowseClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FolderPicker(_windowId) { SuggestedStartLocation = PickerLocationId.ComputerFolder };
            var current = BackupPathBox.Text.Trim();
            if (Directory.Exists(current))
            {
                picker.SuggestedFolder = current;
            }

            var folder = await picker.PickSingleFolderAsync();
            if (folder is not null)
            {
                BackupPathBox.Text = folder.Path;
            }
        }
        catch (Exception ex)
        {
            BackupPathHint.Text = $"无法打开文件夹选择器：{ex.GetBaseException().Message}";
        }
    }

    private void OnOpenFolderClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = AppSettingsStore.ValidateBackupDirectory(BackupPathBox.Text);
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            BackupPathHint.Text = ex.GetBaseException().Message;
        }
    }

    private void OnDefaultPathClicked(object sender, RoutedEventArgs e) => BackupPathBox.Text = AppSettings.DefaultBackupDirectory;

    /// <summary>Says what the typed path is, without creating anything while the user is still typing.</summary>
    private void UpdateBackupPathHint()
    {
        var path = BackupPathBox.Text.Trim();
        if (path.Length == 0)
        {
            BackupPathHint.Text = "路径不能为空。";
            return;
        }

        if (AppSettingsStore.SameDirectory(_originalBackupDirectory, path))
        {
            BackupPathHint.Text = $"当前存放着 {_originalBackupCount} 个备份";
            return;
        }

        try
        {
            if (!Directory.Exists(path))
            {
                BackupPathHint.Text = $"文件夹还不存在，保存时会创建，并把现有 {_originalBackupCount} 个备份复制过去";
                return;
            }

            var existing = Directory.EnumerateFiles(path, "*.json").Count();
            BackupPathHint.Text = existing == 0
                ? $"空文件夹，保存时会把现有 {_originalBackupCount} 个备份复制过去"
                : $"已有 {existing} 个 JSON 文件，同名的不会被覆盖";
        }
        catch (Exception ex)
        {
            BackupPathHint.Text = ex.GetBaseException().Message;
        }
    }
}
