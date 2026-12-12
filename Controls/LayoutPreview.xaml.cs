using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using DesktopLayout.Services;

namespace DesktopLayout.Controls;

/// <summary>
/// Draws a stored layout as a miniature of the desktop itself: the user's wallpaper inside a
/// screen-shaped frame, each icon rendered with its real shell icon at its recorded position.
/// Icons that no longer exist on the desktop are dimmed, because restoring skips them.
/// </summary>
public sealed partial class LayoutPreview : UserControl
{
    private static readonly IReadOnlyList<IconPlacement> Empty = [];

    private IReadOnlyList<IconPlacement> _icons = Empty;
    private HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);

    // The placeholder is kept as a key so a language switch redraws it; the page picks the wording.
    private string _placeholderKey = "MainPreviewSelectHint";
    private object[] _placeholderArgs = [];
    private int _viewWidth;
    private int _viewHeight;
    private int _cellWidth;
    private int _cellHeight;
    private int _originX;
    private int _originY;
    private int _iconExtent;

    public LayoutPreview()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Rebuild();

        // Lives with the page, so the static events are never a leak here.
        Loc.LanguageChanged += (_, _) => Rebuild();
        ThemeService.ThemeChanged += (_, _) => Rebuild();
    }

    public void Show(
        IReadOnlyList<IconPlacement> icons,
        int viewWidth,
        int viewHeight,
        int cellWidth,
        int cellHeight,
        IEnumerable<string>? ignoredNames = null,
        int originX = 0,
        int originY = 0,
        int iconExtent = 0)
    {
        _icons = icons;
        _viewWidth = viewWidth;
        _viewHeight = viewHeight;
        _cellWidth = cellWidth;
        _cellHeight = cellHeight;
        _originX = originX;
        _originY = originY;
        _iconExtent = iconExtent;
        if (originX == 0 && originY == 0 && icons.Count > 0)
        {
            // Backups saved before the grid origin was recorded: the first icon stands in for it.
            _originX = icons.Min(static icon => icon.X);
            _originY = icons.Min(static icon => icon.Y);
        }

        _ignored = ignoredNames is null
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(ignoredNames, StringComparer.OrdinalIgnoreCase);
        _placeholderKey = icons.Count == 0 ? "PreviewEmptyBackup" : "MainPreviewSelectHint";
        _placeholderArgs = [];
        Rebuild();
    }

    /// <summary>Empties the canvas and shows <paramref name="key"/> in its place.</summary>
    public void Clear(string key, params object[] args)
    {
        _icons = Empty;
        _ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _placeholderKey = key;
        _placeholderArgs = args;
        Rebuild();
    }

    private void Rebuild()
    {
        Surface.Children.Clear();

        var width = Surface.ActualWidth;
        var height = Surface.ActualHeight;
        Surface.Clip = new RectangleGeometry { Rect = new Rect(0, 0, width, height) };
        if (_viewWidth <= 0 || _viewHeight <= 0 || width <= 0 || height <= 0)
        {
            Placeholder.Text = Loc.Format(_placeholderKey, _placeholderArgs);
            Placeholder.Visibility = Visibility.Visible;
            return;
        }

        // Fit the desktop rectangle into the control, keeping its aspect ratio.
        var scale = Math.Min(width / _viewWidth, height / _viewHeight);
        var areaWidth = _viewWidth * scale;
        var areaHeight = _viewHeight * scale;
        var originX = (width - areaWidth) / 2;
        var originY = 0.0;

        DrawScreen(originX, originY, areaWidth, areaHeight);

        if (_icons.Count == 0)
        {
            Placeholder.Text = Loc.Format(_placeholderKey, _placeholderArgs);
            Placeholder.Visibility = Visibility.Visible;
            return;
        }

        Placeholder.Visibility = Visibility.Collapsed;
        var cellWidth = Math.Max(1, _cellWidth);
        var cellHeight = Math.Max(1, _cellHeight);
        foreach (var icon in _icons)
        {
            AddTile(icon, originX, originY, cellWidth, cellHeight, scale);
        }
    }

    private void DrawScreen(double originX, double originY, double areaWidth, double areaHeight)
    {
        var wallpaper = DesktopWallpaper.Current();
        Brush background = wallpaper is null
            ? new LinearGradientBrush(
                Color.FromRgb(0x0B, 0x2A, 0x5B),
                Color.FromRgb(0x11, 0x1B, 0x33),
                new Point(0, 0),
                new Point(1, 1))
            : new ImageBrush(wallpaper) { Stretch = Stretch.UniformToFill };

        var screen = new Border
        {
            Width = areaWidth,
            Height = areaHeight,
            CornerRadius = new CornerRadius(6),
            Background = background,
            BorderBrush = ThemeBrush("CardStrokeColorDefaultBrush", Colors.Gray),
            BorderThickness = new Thickness(1),
            SnapsToDevicePixels = true,
        };
        Canvas.SetLeft(screen, originX);
        Canvas.SetTop(screen, originY);
        Surface.Children.Add(screen);
    }

    private void AddTile(IconPlacement icon, double originX, double originY, int cellWidth, int cellHeight, double scale)
    {
        var boxWidth = cellWidth * scale;
        var boxHeight = cellHeight * scale;
        var ignored = _ignored.Contains(icon.Name);

        // Explorer's icon fills about half of its cell's height; sizing from the recorded extent
        // keeps 小/中/大图标 visibly distinct, so long as it stays inside the cell.
        var glyphSize = _iconExtent > 0 && cellHeight > 0
            ? boxHeight * MathX.Clamp(_iconExtent / (double)cellHeight, 0.3, 0.6)
            : Math.Max(6, Math.Min(boxWidth * 0.6, boxHeight * 0.5));

        FrameworkElement glyph = BuildGlyph(icon.Name, glyphSize, ignored);

        // Explorer's caption is about a quarter of the icon's edge; scaling the font from the
        // glyph instead of the cell keeps the icon/label proportion of the real desktop.
        var fontSize = MathX.Clamp(glyphSize * 0.28, 5, 10);
        var label = new TextBlock
        {
            Text = icon.Name,
            FontSize = fontSize,
            MaxWidth = boxWidth,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = Brushes.White,
            // Desktop captions are white text over the wallpaper; the shadow stands in for the
            // readability outline Explorer draws.
            Effect = new DropShadowEffect
            {
                BlurRadius = Math.Max(2, fontSize * 0.4),
                ShadowDepth = 0.3,
                Opacity = 0.9,
                Color = Colors.Black,
            },
        };

        var tile = new Grid
        {
            Width = boxWidth,
            Height = boxHeight,
            RowDefinitions =
            {
                new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                new RowDefinition { Height = GridLength.Auto },
            },
            Children = { glyph, label },
        };
        Grid.SetRow(glyph, 0);
        Grid.SetRow(label, 1);
        if (ignored)
        {
            tile.Opacity = 0.38;
        }

        ToolTipService.SetToolTip(tile, ignored
            ? Loc.Format("PreviewIgnoredIcon", icon.Name)
            : Loc.Format("PreviewPositionIcon", icon.Name, icon.X, icon.Y));

        Canvas.SetLeft(tile, originX + (icon.X * scale));
        Canvas.SetTop(tile, originY + (icon.Y * scale));
        Surface.Children.Add(tile);
    }

    private static FrameworkElement BuildGlyph(string name, double glyphSize, bool ignored)
    {
        var source = ShellIconProvider.TryGet(name);
        if (source is not null)
        {
            return new Image
            {
                Source = source,
                Width = glyphSize,
                Height = glyphSize,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 1, 0, Math.Max(1, glyphSize * 0.12)),
            };
        }

        return new Border
        {
            Width = glyphSize * 0.8,
            Height = glyphSize * 0.8,
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 1, 0, Math.Max(1, glyphSize * 0.12)),
            Background = ignored
                ? ThemeBrush("SystemFillColorDisabledBrush", Colors.Gray)
                : ThemeBrush("AccentFillColorDefaultBrush", Colors.SteelBlue),
        };
    }

    private static SolidColorBrush ThemeBrush(string key, Color fallback)
    {
        var resources = Application.Current.Resources;
        if (resources.Contains(key) && resources[key] is SolidColorBrush brush)
        {
            return brush;
        }

        return new SolidColorBrush(fallback);
    }
}
