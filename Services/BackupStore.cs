using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesktopLayout.Services;

/// <summary>
/// Keeps one JSON file per backup in a folder the user picks, defaulting to
/// <c>%LOCALAPPDATA%\DesktopLayout\Backups</c>.
/// </summary>
public sealed class BackupStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public BackupStore()
        : this(AppSettings.DefaultBackupDirectory)
    {
    }

    public BackupStore(string rootDirectory)
    {
        RootDirectory = AppSettingsStore.ValidateBackupDirectory(rootDirectory);
    }

    public string RootDirectory { get; private set; }

    /// <summary>How many automatic pre-restore backups to keep before the oldest are dropped.</summary>
    public int AutomaticKeepCount { get; set; } = AppSettings.DefaultAutomaticKeepCount;

    /// <summary>All stored backups, newest first.</summary>
    public IReadOnlyList<LayoutBackup> LoadAll()
    {
        var results = new List<LayoutBackup>();
        foreach (var file in Directory.EnumerateFiles(RootDirectory, "*.json"))
        {
            try
            {
                using var stream = File.OpenRead(file);
                var backup = JsonSerializer.Deserialize<LayoutBackup>(stream, SerializerOptions);
                if (backup is null)
                {
                    continue;
                }

                results.Add(backup with
                {
                    Id = Path.GetFileNameWithoutExtension(file),
                    FilePath = file,
                });
            }
            catch (Exception)
            {
                // A corrupt or foreign file in the folder should not hide the readable backups.
            }
        }

        results.Sort(static (a, b) => b.CreatedAt.CompareTo(a.CreatedAt));
        return results;
    }

    /// <summary>Writes <paramref name="backup"/> to disk and returns the stored copy.</summary>
    public LayoutBackup Save(LayoutBackup backup)
    {
        var id = backup.Id;
        if (string.IsNullOrEmpty(id))
        {
            id = $"{backup.CreatedAt:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..4]}";
        }

        var path = Path.Combine(RootDirectory, id + ".json");
        var stored = backup with { Id = id, FilePath = path };
        File.WriteAllText(path, JsonSerializer.Serialize(stored, SerializerOptions));

        // Every restore adds one of these, so they would crowd out the backups worth keeping.
        if (stored.IsAutomatic)
        {
            foreach (var stale in LoadAll().Where(static b => b.IsAutomatic).Skip(AutomaticKeepCount))
            {
                Delete(stale);
            }
        }

        return stored;
    }

    /// <summary>Renames a backup in place. Returns the updated copy.</summary>
    public LayoutBackup Rename(LayoutBackup backup, string title)
    {
        var updated = backup with { Title = title };
        Save(updated);
        return updated;
    }

    public void Delete(LayoutBackup backup)
    {
        if (backup.FilePath is { } path && File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Moves the store to <paramref name="targetDirectory"/>, copying the backups that are not
    /// there yet. The originals stay where they were, so a wrong path never loses anything.
    /// Returns how many files were copied.
    /// </summary>
    public int RelocateTo(string targetDirectory)
    {
        var target = AppSettingsStore.ValidateBackupDirectory(targetDirectory);
        if (AppSettingsStore.SameDirectory(RootDirectory, target))
        {
            RootDirectory = target;
            return 0;
        }

        var copied = 0;
        foreach (var file in Directory.EnumerateFiles(RootDirectory, "*.json"))
        {
            var destination = Path.Combine(target, Path.GetFileName(file));
            if (File.Exists(destination))
            {
                continue;
            }

            File.Copy(file, destination);
            copied++;
        }

        RootDirectory = target;
        return copied;
    }

    /// <summary>
    /// Overwrites <paramref name="target"/>'s file with a fresh capture of the desktop. The backup
    /// keeps its title and its file name, so it stays the same entry in the list; the capture time
    /// moves to now because that is the moment the stored layout describes. The result also stops
    /// being an automatic one: pruning by keep count must not drop a file the user just filled in.
    /// </summary>
    public LayoutBackup Replace(LayoutBackup target, DesktopSnapshot snapshot)
    {
        var content = FromSnapshot(snapshot, target.Title);
        return Save(content with { Id = target.Id });
    }

    /// <summary>Builds a backup from a live desktop snapshot.</summary>
    public LayoutBackup FromSnapshot(DesktopSnapshot snapshot, string? title = null, bool automatic = false)
    {
        var now = DateTimeOffset.Now;
        return new LayoutBackup
        {
            Title = title ?? DefaultTitle(now),
            CreatedAt = now,
            IsAutomatic = automatic,
            ViewWidth = snapshot.ViewWidth,
            ViewHeight = snapshot.ViewHeight,
            ScreenWidth = snapshot.ScreenWidth,
            ScreenHeight = snapshot.ScreenHeight,
            ScalePercent = snapshot.ScalePercent,
            IconExtent = snapshot.IconExtent,
            CellWidth = snapshot.CellWidth,
            CellHeight = snapshot.CellHeight,
            OriginX = snapshot.OriginX,
            OriginY = snapshot.OriginY,
            Icons = [.. snapshot.Icons],
        };
    }

    public static string DefaultTitle(DateTimeOffset when) => when.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
}
