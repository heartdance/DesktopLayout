using System.Text.Json.Serialization;

namespace DesktopLayout.Services;

/// <summary>A single desktop icon together with the position it occupies, in desktop coordinates.</summary>
public sealed record IconPlacement(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("x")] int X,
    [property: JsonPropertyName("y")] int Y);

/// <summary>Snapshot of the live desktop, including the geometry needed to interpret it.</summary>
public sealed record DesktopSnapshot
{
    public required IReadOnlyList<IconPlacement> Icons { get; init; }

    /// <summary>Width of the icon view's client area, the same space icon positions live in.</summary>
    public required int ViewWidth { get; init; }

    public required int ViewHeight { get; init; }

    /// <summary>Size of one icon cell, used when packing loose icons into a corner.</summary>
    public required int CellWidth { get; init; }

    public required int CellHeight { get; init; }

    /// <summary>Where the icon grid starts: the position of the top-left icon, not 0,0.</summary>
    public int OriginX { get; init; }

    public int OriginY { get; init; }

    /// <summary>True when Explorer is set to auto arrange icons, which overrides any manual layout.</summary>
    public bool AutoArrange { get; init; }
}

/// <summary>A stored desktop layout, one JSON file per backup.</summary>
public sealed record LayoutBackup
{
    [JsonPropertyName("schema")]
    public int Schema { get; init; } = 1;

    /// <summary>User visible title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Set for backups taken automatically right before a restore.</summary>
    [JsonPropertyName("auto")]
    public bool IsAutomatic { get; init; }

    [JsonPropertyName("viewWidth")]
    public int ViewWidth { get; init; }

    [JsonPropertyName("viewHeight")]
    public int ViewHeight { get; init; }

    [JsonPropertyName("cellWidth")]
    public int CellWidth { get; init; }

    [JsonPropertyName("cellHeight")]
    public int CellHeight { get; init; }

    [JsonPropertyName("originX")]
    public int OriginX { get; init; }

    [JsonPropertyName("originY")]
    public int OriginY { get; init; }

    [JsonPropertyName("icons")]
    public List<IconPlacement> Icons { get; init; } = [];

    /// <summary>File name without extension.</summary>
    [JsonIgnore]
    public string Id { get; init; } = string.Empty;

    [JsonIgnore]
    public string? FilePath { get; init; }

    /// <summary>Shown next to the title so automatic backups are recognisable.</summary>
    [JsonIgnore]
    public string AutoLabel => IsAutomatic ? "自动" : string.Empty;

    [JsonIgnore]
    public string DisplayTime => CreatedAToLocal();

    [JsonIgnore]
    public string Summary => $"{Icons.Count} 个图标 · {ViewWidth}×{ViewHeight}";

    private string CreatedAToLocal() => CreatedAt == default
        ? "未知时间"
        : CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
}

/// <summary>Where icons that are absent from a backup get parked when restoring.</summary>
public enum ExtraIconCorner
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

/// <summary>Outcome of applying a backup to the desktop.</summary>
public sealed record RestoreReport
{
    public int Restored { get; init; }

    /// <summary>Names stored in the backup that no longer exist on the desktop; they are skipped.</summary>
    public List<string> MissingFromDesktop { get; init; } = [];

    /// <summary>Desktop icons absent from the backup; they were packed into a corner.</summary>
    public List<string> MovedToCorner { get; init; } = [];

    /// <summary>Positions were rescaled because the desktop geometry changed since the backup.</summary>
    public bool Rescaled { get; init; }

    public string? Warning { get; init; }
}
