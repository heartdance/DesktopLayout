using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopLayout.Services;

/// <summary>
/// Everything the user may change, kept in a single JSON file so the app behaves the same
/// the next time it opens. Records are immutable, which also makes it safe for a worker thread
/// to read the settings a restore is running with.
/// </summary>
public sealed record AppSettings
{
    /// <summary>Where backups live until the user picks another folder.</summary>
    public static string DefaultBackupDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopLayout", "Backups");

    public const int DefaultAutomaticKeepCount = 5;

    /// <summary>Corner that icons unknown to a backup get packed into when restoring.</summary>
    [JsonPropertyName("extraIconCorner")]
    public ExtraIconCorner ExtraIconCorner { get; init; } = ExtraIconCorner.BottomRight;

    /// <summary>Scale stored positions when the desktop is a different size than at backup time.</summary>
    [JsonPropertyName("rescaleOnSizeChange")]
    public bool RescaleOnSizeChange { get; init; } = true;

    /// <summary>Take a throwaway backup of the live desktop before every restore.</summary>
    [JsonPropertyName("autoBackupBeforeRestore")]
    public bool AutoBackupBeforeRestore { get; init; } = true;

    /// <summary>How many of those throwaway backups survive before the oldest are dropped.</summary>
    [JsonPropertyName("automaticBackupKeepCount")]
    public int AutomaticBackupKeepCount { get; init; } = DefaultAutomaticKeepCount;

    /// <summary>Folder the backup JSON files are written to.</summary>
    [JsonPropertyName("backupDirectory")]
    public string BackupDirectory { get; init; } = DefaultBackupDirectory;

    /// <summary>Warn when Explorer's own auto arrange would undo a restore.</summary>
    [JsonPropertyName("warnAutoArrange")]
    public bool WarnAutoArrange { get; init; } = true;

    /// <summary>
    /// "system", "zh" or "en". Kept as text so a hand edited value that matches none of them
    /// cannot take the whole file down with it; <see cref="AppSettingsStore.Normalize"/> fixes it up.
    /// </summary>
    [JsonPropertyName("language")]
    public string Language { get; init; } = "system";

    /// <summary>
    /// "system", "light" or "dark", same text-kept rationale as <see cref="Language"/>.
    /// </summary>
    [JsonPropertyName("theme")]
    public string Theme { get; init; } = "system";
}

/// <summary>Corner labels shared by the settings UI and the restore report, in enum order.</summary>
public static class LayoutOptions
{
    private static readonly ExtraIconCorner[] Corners =
    [
        ExtraIconCorner.TopLeft, ExtraIconCorner.TopRight, ExtraIconCorner.BottomLeft, ExtraIconCorner.BottomRight,
    ];

    /// <summary>Read each time it is asked for, because the labels follow the active language.</summary>
    public static string[] CornerNames => [.. Corners.Select(CornerName)];

    public static string CornerName(ExtraIconCorner corner) =>
        Loc.Get($"EnumCorner{Corners[MathX.Clamp((int)corner, 0, Corners.Length - 1)]}");
}

/// <summary>
/// Reads and writes <see cref="AppSettings"/> at <c>%LOCALAPPDATA%\DesktopLayout\settings.json</c>.
/// </summary>
public static class AppSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static string RootDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopLayout");

    public static string FilePath { get; } = Path.Combine(RootDirectory, "settings.json");

    /// <summary>A missing or broken file falls back to the defaults rather than blocking the app.</summary>
    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }

            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), SerializerOptions);
            return loaded is null ? new AppSettings() : Normalize(loaded);
        }
        catch (Exception)
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        var normalized = Normalize(settings);
        Directory.CreateDirectory(RootDirectory);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(normalized, SerializerOptions));
    }

    /// <summary>
    /// Clamps the numbers and resolves the backup folder, so a hand edited settings file can
    /// never send a restore off into an unwritable path.
    /// </summary>
    public static AppSettings Normalize(AppSettings settings)
    {
        var directory = settings.BackupDirectory;
        try
        {
            directory = ValidateBackupDirectory(directory);
        }
        catch (DesktopLayoutException)
        {
            directory = AppSettings.DefaultBackupDirectory;
        }

        var corner = Enum.IsDefined(typeof(ExtraIconCorner), settings.ExtraIconCorner)
            ? settings.ExtraIconCorner
            : new AppSettings().ExtraIconCorner;

        return settings with
        {
            BackupDirectory = directory,
            AutomaticBackupKeepCount = MathX.Clamp(settings.AutomaticBackupKeepCount, 1, 99),
            ExtraIconCorner = corner,
            Language = Loc.PreferenceKey(Loc.ParsePreference(settings.Language)),
            Theme = ThemeService.PreferenceKey(ThemeService.ParsePreference(settings.Theme)),
        };
    }

    /// <summary>
    /// The full path for a folder the user typed in. Creates it when it does not exist yet, and
    /// throws <see cref="DesktopLayoutException"/> with a message that can be shown as is.
    /// </summary>
    public static string ValidateBackupDirectory(string? candidate)
    {
        var text = (candidate ?? string.Empty).Trim().Trim('"');
        if (text.Length == 0)
        {
            throw new DesktopLayoutException(Loc.Get("ErrorPathEmpty"));
        }

        string full;
        try
        {
            full = Path.GetFullPath(text);
        }
        catch (Exception ex)
        {
            throw new DesktopLayoutException(Loc.Format("ErrorPathInvalid", text), ex.GetBaseException());
        }

        if (File.Exists(full))
        {
            throw new DesktopLayoutException(Loc.Format("ErrorPathIsFile", full));
        }

        try
        {
            Directory.CreateDirectory(full);
        }
        catch (Exception ex)
        {
            throw new DesktopLayoutException(Loc.Format("ErrorPathUnusable", full, ex.GetBaseException().Message));
        }

        return full;
    }

    /// <summary>True when both paths name the same folder; Windows paths are case insensitive.</summary>
    public static bool SameDirectory(string? left, string? right)
    {
        try
        {
            return string.Equals(Path.GetFullPath(left ?? string.Empty).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(right ?? string.Empty).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
