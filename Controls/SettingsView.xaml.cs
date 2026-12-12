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
/// Body of the settings dialog, hosted by the page inside a <see cref="DialogWindow"/>. There is no
/// save button: every control edit raises <see cref="Changed"/> and the page applies it right away.
/// The view only reads and writes its own controls; what a change means on disk — copying backups to
/// a new folder, touching the Windows startup entry — stays the page's worker-thread business.
/// </summary>
public sealed partial class SettingsView : UserControl
{
    /// <summary>The few counts worth offering; a hand edited value is added to the list on demand.</summary>
    private static readonly int[] KeepCountChoices = [3, 5, 10, 20];

    private string _originalBackupDirectory = AppSettings.DefaultBackupDirectory;
    private int _originalBackupCount;
    private bool _loading;

    // Set when the user confirms a typed path; lets exactly one ToSettings see the new text.
    private bool _pathConfirmed;

    /// <summary>The language rows, in <see cref="AppLanguage"/> order.</summary>
    private static readonly string[] LanguageNames =
    [
        "LanguageOptionSystem", "LanguageOptionZh", "LanguageOptionEn",
    ];

    /// <summary>The theme rows, in <see cref="AppThemeMode"/> order.</summary>
    private static readonly string[] ThemeNames =
    [
        "ThemeOptionSystem", "ThemeOptionLight", "ThemeOptionDark",
    ];

    /// <summary>Raised when the user edits an option, after the dialog first loads.</summary>
    public event EventHandler? Changed;

    public SettingsView()
    {
        InitializeComponent();
        RefreshCornerOptions();
        RefreshLanguageOptions();
        RefreshThemeOptions();
        AutoBackupSwitch.Checked += (_, _) => KeepCountBox.IsEnabled = AutoBackupSwitch.IsChecked == true;
        AutoBackupSwitch.Unchecked += (_, _) => KeepCountBox.IsEnabled = AutoBackupSwitch.IsChecked == true;
        BackupPathBox.TextChanged += (_, _) =>
        {
            UpdateBackupPathHint();
            RefreshPathCommit();
        };
        CornerComboBox.SelectionChanged += (_, _) => NotifyChanged();
        KeepCountBox.SelectionChanged += (_, _) => NotifyChanged();
        LanguageComboBox.SelectionChanged += (_, _) => NotifyChanged();
        ThemeComboBox.SelectionChanged += (_, _) => NotifyChanged();
        RescaleSwitch.Click += (_, _) => NotifyChanged();
        AutoBackupSwitch.Click += (_, _) => NotifyChanged();
        AutoArrangeWarnSwitch.Click += (_, _) => NotifyChanged();
        AutoStartSwitch.Click += (_, _) => NotifyChanged();
        BackupPathBox.PreviewKeyDown += OnBackupPathKeyDown;
        // The option labels and the two status lines are assigned from code, so a live language
        // switch has to re-pick them; everything else uses DynamicResource and updates itself.
        // Loc is static, so the hook has to come off when the dialog goes away.
        Loc.LanguageChanged += OnLanguageChanged;
        Unloaded += (_, _) => Loc.LanguageChanged -= OnLanguageChanged;
        PreviewMouseDown += OnPreviewMouseDown;
        VersionText.Text = AppVersion;
        RepoLink.Inlines.Add(new Run(RepositoryUrl));
    }

    private void NotifyChanged()
    {
        if (!_loading)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool PathPending => !AppSettingsStore.SameDirectory(_originalBackupDirectory, BackupPathBox.Text);

    private void RefreshPathCommit()
    {
        PathCommitPanel.Visibility = PathPending ? Visibility.Visible : Visibility.Collapsed;
        PathConfirmButton.IsEnabled = HasValidBackupDirectory;
    }

    // A typed path only takes effect through the confirm button (or Enter), never while typing.
    private void TryCommitPath()
    {
        if (_loading || !PathPending || !HasValidBackupDirectory)
        {
            return;
        }

        _pathConfirmed = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnPathConfirmClicked(object sender, RoutedEventArgs e) => TryCommitPath();

    private void OnPathCancelClicked(object sender, RoutedEventArgs e) => BackupPathBox.Text = _originalBackupDirectory;

    private void OnBackupPathKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            TryCommitPath();
        }
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        RefreshCornerOptions();
        RefreshLanguageOptions();
        RefreshThemeOptions();
        AutoStartHint.Text = Loc.Get(AutoStartManager.IsSupported ? "SettingsAutoStartAvailable" : "SettingsAutoStartUnavailable");
        UpdateBackupPathHint();
    }

    private void RefreshLanguageOptions()
    {
        var index = LanguageComboBox.SelectedIndex;
        var wasLoading = _loading;
        _loading = true;
        LanguageComboBox.ItemsSource = LanguageNames.Select(Loc.Get).ToList();
        LanguageComboBox.SelectedIndex = index;
        _loading = wasLoading;
    }

    // The corner labels come from Loc, so a language switch has to re-assign them; the selection
    // index is kept so the combo keeps showing the same corner in the new wording.
    private void RefreshCornerOptions()
    {
        var index = CornerComboBox.SelectedIndex;
        var wasLoading = _loading;
        _loading = true;
        CornerComboBox.ItemsSource = LayoutOptions.CornerNames;
        CornerComboBox.SelectedIndex = index;
        _loading = wasLoading;
    }

    private void RefreshThemeOptions()
    {
        var index = ThemeComboBox.SelectedIndex;
        var wasLoading = _loading;
        _loading = true;
        ThemeComboBox.ItemsSource = ThemeNames.Select(Loc.Get).ToList();
        ThemeComboBox.SelectedIndex = index;
        _loading = wasLoading;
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
                return Loc.Get("SettingsUnknown");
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
        _loading = true;
        try
        {
            Load(settings);
        }
        finally
        {
            _loading = false;
        }
    }

    private void Load(AppSettings settings)
    {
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
        AutoStartHint.Text = Loc.Get(AutoStartManager.IsSupported ? "SettingsAutoStartAvailable" : "SettingsAutoStartUnavailable");

        LanguageComboBox.SelectedIndex = MathX.Clamp((int)Loc.ParsePreference(settings.Language), 0, LanguageNames.Length - 1);
        ThemeComboBox.SelectedIndex = MathX.Clamp((int)ThemeService.ParsePreference(settings.Theme), 0, ThemeNames.Length - 1);
    }

    /// <summary>
    /// The settings as they stand in the dialog right now. An unconfirmed path stays out of it, and
    /// a confirmed one is consumed on the first read so later applies of other options can't repeat it.
    /// </summary>
    public AppSettings ToSettings(AppSettings current)
    {
        var directory = _pathConfirmed ? BackupPathBox.Text.Trim() : _originalBackupDirectory;
        _pathConfirmed = false;
        return current with
        {
            ExtraIconCorner = (ExtraIconCorner)CornerComboBox.SelectedIndex,
            RescaleOnSizeChange = RescaleSwitch.IsChecked == true,
            AutoBackupBeforeRestore = AutoBackupSwitch.IsChecked == true,
            AutomaticBackupKeepCount = KeepCount,
            BackupDirectory = directory,
            WarnAutoArrange = AutoArrangeWarnSwitch.IsChecked == true,
            Language = Loc.PreferenceKey((AppLanguage)MathX.Clamp(
                LanguageComboBox.SelectedIndex, 0, LanguageNames.Length - 1)),
            Theme = ThemeService.PreferenceKey((AppThemeMode)MathX.Clamp(
                ThemeComboBox.SelectedIndex, 0, ThemeNames.Length - 1)),
        };
    }

    public bool AutoStartRequested => AutoStartSwitch.IsChecked == true;

    /// <summary>
    /// Called after the page has saved the settings: the typed path becomes the new baseline, so the
    /// hint under it describes the folder that is now in use instead of the one left behind.
    /// </summary>
    public void MarkApplied(AppSettings applied, int backupCount)
    {
        _originalBackupDirectory = applied.BackupDirectory;
        _originalBackupCount = backupCount;
        UpdateBackupPathHint();
        RefreshPathCommit();
    }

    /// <summary>One-line result at the bottom of the page; empty text hides it, errors show in red.</summary>
    public void ShowStatus(string text, bool isError)
    {
        StatusText.Text = text;
        StatusText.Foreground = (Brush)FindResource(isError ? "SystemFillColorCriticalBrush" : "TextFillColorSecondaryBrush");
        StatusText.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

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
            using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = Loc.Get("SettingsFolderPicker") };
            var current = BackupPathBox.Text.Trim();
            if (Directory.Exists(current))
            {
                dialog.SelectedPath = current;
            }

            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK && dialog.SelectedPath.Length > 0)
            {
                // Editing the box is only a draft now; the confirm row applies it.
                BackupPathBox.Text = dialog.SelectedPath;
            }
        }
        catch (Exception ex)
        {
            BackupPathHint.Text = Loc.Format("SettingsFolderPickerFailed", ex.GetBaseException().Message);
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
            BackupPathHint.Text = Loc.Get("SettingsPathEmpty");
            return;
        }

        if (AppSettingsStore.SameDirectory(_originalBackupDirectory, path))
        {
            BackupPathHint.Text = Loc.Format("SettingsPathCurrent", _originalBackupCount);
            return;
        }

        try
        {
            if (!Directory.Exists(path))
            {
                BackupPathHint.Text = Loc.Format("SettingsPathMissingFolder", _originalBackupCount);
                return;
            }

            var existing = Directory.EnumerateFiles(path, "*.json").Count();
            BackupPathHint.Text = existing == 0
                ? Loc.Format("SettingsPathEmptyFolder", _originalBackupCount)
                : Loc.Format("SettingsPathHasJson", existing);
        }
        catch (Exception ex)
        {
            BackupPathHint.Text = ex.GetBaseException().Message;
        }
    }
}
