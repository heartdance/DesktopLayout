using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using DesktopLayout.Services;

namespace DesktopLayout.Controls;

/// <summary>
/// Body of the settings dialog, hosted by the page inside a <see cref="DialogWindow"/>. It only
/// reads and writes its own controls: the page decides which changes mean copying backups to a new
/// folder or touching the Windows startup entry, so that work stays on the page's worker thread.
/// </summary>
public sealed partial class SettingsView : UserControl
{
    /// <summary>The few counts worth offering; a hand edited value is added to the list on demand.</summary>
    private static readonly int[] KeepCountChoices = [3, 5, 10, 20];

    private string _originalBackupDirectory = AppSettings.DefaultBackupDirectory;
    private int _originalBackupCount;

    public SettingsView()
    {
        InitializeComponent();
        CornerComboBox.ItemsSource = LayoutOptions.CornerNames;
        AutoBackupSwitch.Checked += (_, _) => KeepCountBox.IsEnabled = AutoBackupSwitch.IsChecked == true;
        AutoBackupSwitch.Unchecked += (_, _) => KeepCountBox.IsEnabled = AutoBackupSwitch.IsChecked == true;
        BackupPathBox.TextChanged += (_, _) => UpdateBackupPathHint();
        PreviewMouseDown += OnPreviewMouseDown;
        VersionText.Text = AppVersion;
        RepoLink.Inlines.Add(new Run(RepositoryUrl));
    }

    private const string RepositoryUrl = "github.com/heartdance/DesktopLayout";

    // The version is the <Version> in the csproj, surfaced as InformationalVersion. The SDK appends
    // "+<git-sha>" when it can read the repo, so trim everything after the '+'.
    private static string AppVersion
    {
        get
        {
            var info = typeof(SettingsView).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
            if (info.Length == 0)
            {
                return "未知";
            }

            var plus = info.IndexOf('+');
            return plus >= 0 ? info[..plus] : info;
        }
    }

    private void OnRepoLinkNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo { FileName = e.Uri.AbsoluteUri, UseShellExecute = true });
        e.Handled = true;
    }

    // WPF keeps keyboard focus on the text box when the click lands on labels or empty space,
    // so the focus underline would stay lit until the dialog closes. Clicks on focusable
    // controls (buttons, combo boxes, the text box itself) still move focus on their own.
    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!BackupPathBox.IsKeyboardFocusWithin)
        {
            return;
        }

        for (var el = e.OriginalSource as DependencyObject; el is not null && !ReferenceEquals(el, this); el = VisualTreeHelper.GetParent(el))
        {
            if (el is FrameworkElement { Focusable: true })
            {
                return;
            }
        }

        Keyboard.ClearFocus();
    }

    /// <summary>Fills the controls from the stored settings and from what the system says about startup.</summary>
    public void LoadFrom(AppSettings settings, int backupCount)
    {
        _originalBackupDirectory = settings.BackupDirectory;
        _originalBackupCount = backupCount;

        CornerComboBox.SelectedIndex = MathX.Clamp((int)settings.ExtraIconCorner, 0, LayoutOptions.CornerNames.Length - 1);
        RescaleSwitch.IsChecked = settings.RescaleOnSizeChange;
        AutoBackupSwitch.IsChecked = settings.AutoBackupBeforeRestore;
        LoadKeepCounts(MathX.Clamp(settings.AutomaticBackupKeepCount, 1, 99));
        KeepCountBox.IsEnabled = settings.AutoBackupBeforeRestore;
        AutoArrangeWarnSwitch.IsChecked = settings.WarnAutoArrange;

        BackupPathBox.Text = settings.BackupDirectory;
        UpdateBackupPathHint();

        AutoStartSwitch.IsChecked = AutoStartManager.IsEnabled();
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
            RescaleOnSizeChange = RescaleSwitch.IsChecked == true,
            AutoBackupBeforeRestore = AutoBackupSwitch.IsChecked == true,
            AutomaticBackupKeepCount = KeepCount,
            BackupDirectory = BackupPathBox.Text.Trim(),
            WarnAutoArrange = AutoArrangeWarnSwitch.IsChecked == true,
        };

    public bool AutoStartRequested => AutoStartSwitch.IsChecked == true;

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

    private void OnBrowseClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "选择备份保存文件夹" };
            var current = BackupPathBox.Text.Trim();
            if (Directory.Exists(current))
            {
                dialog.SelectedPath = current;
            }

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK && dialog.SelectedPath.Length > 0)
            {
                BackupPathBox.Text = dialog.SelectedPath;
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
