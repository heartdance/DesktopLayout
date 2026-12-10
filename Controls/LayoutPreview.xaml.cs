using DesktopLayout.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace DesktopLayout.Controls;

/// <summary>
/// Draws a stored layout to scale: the frame stands for the desktop's icon area and every tile
/// is an icon sitting where the backup recorded it. Icons that no longer exist on the desktop are
/// marked, because restoring skips them.
/// </summary>
public sealed partial class LayoutPreview : UserControl
{
    private static readonly IReadOnlyList<IconPlacement> Empty = [];

    private IReadOnlyList<IconPlacement> _icons = Empty;
    private HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);
    private string _placeholder = "选择一个备份即可查看布局预览";
    private int _viewWidth;
    private int _viewHeight;
    private int _cellWidth;
    private int _cellHeight;
    private int _originX;
    private int _originY;

    public LayoutPreview()
    {
        InitializeComponent();
        SizeChanged += (_, _) => Rebuild();
    }

    public void Show(
        IReadOnlyList<IconPlacement> icons,
        int viewWidth,
        int viewHeight,
        int cellWidth,
        int cellHeight,
        IEnumerable<string>? ignoredNames = null,
        int originX = 0,
        int originY = 0)
    {
        _icons = icons;
        _viewWidth = viewWidth;
        _viewHeight = viewHeight;
        _cellWidth = cellWidth;
        _cellHeight = cellHeight;
        _originX = originX;
        _originY = originY;
        if (originX == 0 && originY == 0 && icons.Count > 0)
        {
            // Backups saved before the grid origin was recorded: the first icon stands in for it.
            _originX = icons.Min(static icon => icon.X);
            _originY = icons.Min(static icon => icon.Y);
        }
        _ignored = ignoredNames is null
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(ignoredNames, StringComparer.OrdinalIgnoreCase);
        _placeholder = icons.Count == 0 ? "这个备份里没有图标" : "选择一个备份即可查看布局预览";
        Rebuild();
    }

    public void Clear(string message)
    {
        _icons = Empty;
        _ignored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _placeholder = message;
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
            Placeholder.Text = _placeholder;
            Placeholder.Visibility = Visibility.Visible;
            return;
        }

        // Fit the desktop rectangle into the control, keeping its aspect ratio.
        var scale = Math.Min(width / _viewWidth, height / _viewHeight);
        var areaWidth = _viewWidth * scale;
        var areaHeight = _viewHeight * scale;
        var originX = (width - areaWidth) / 2;
        var originY = (height - areaHeight) / 2;

        DrawGrid(originX, originY, areaWidth, areaHeight, scale);

        if (_icons.Count == 0)
        {
            Placeholder.Text = _placeholder;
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

    private void DrawGrid(double originX, double originY, double areaWidth, double areaHeight, double scale)
    {
        var outline = new Rectangle
        {
            Width = areaWidth,
            Height = areaHeight,
            Stroke = ThemeBrush("CardStrokeColorDefaultBrush", Colors.Gray),
            StrokeThickness = 1,
        };
        Canvas.SetLeft(outline, originX);
        Canvas.SetTop(outline, originY);
        Surface.Children.Add(outline);

        if (_cellWidth <= 0 || _cellHeight <= 0 || scale <= 0)
        {
            return;
        }

        var stroke = ThemeBrush("ControlStrokeColorDefaultBrush", Colors.Gray);
        var stepX = _cellWidth * scale;
        var stepY = _cellHeight * scale;

        // The desktop snaps icons to this grid, so drawing it makes the preview readable as a
        // map of the real thing. The grid starts where the first icon sits, not at the corner.
        for (var x = _originX * scale + stepX; x < areaWidth - 1; x += stepX)
        {
            Surface.Children.Add(new Line
            {
                X1 = originX + x,
                Y1 = originY,
                X2 = originX + x,
                Y2 = originY + areaHeight,
                Stroke = stroke,
                StrokeThickness = 0.5,
            });
        }

        for (var y = _originY * scale + stepY; y < areaHeight - 1; y += stepY)
        {
            Surface.Children.Add(new Line
            {
                X1 = originX,
                Y1 = originY + y,
                X2 = originX + areaWidth,
                Y2 = originY + y,
                Stroke = stroke,
                StrokeThickness = 0.5,
            });
        }
    }

    private void AddTile(IconPlacement icon, double originX, double originY, int cellWidth, int cellHeight, double scale)
    {
        var boxWidth = cellWidth * scale;
        var boxHeight = cellHeight * scale;
        var ignored = _ignored.Contains(icon.Name);

        var glyphSize = Math.Max(5, Math.Min(boxWidth * 0.6, boxHeight * 0.46));
        var glyph = new Border
        {
            Width = glyphSize,
            Height = glyphSize,
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 1, 0, 2),
            Background = ignored
                ? ThemeBrush("SystemFillColorDisabledBrush", Colors.Gray)
                : ThemeBrush("AccentFillColorDefaultBrush", Colors.SteelBlue),
        };

        var fontSize = Math.Clamp(boxHeight * 0.3, 7, 11);
        var label = new TextBlock
        {
            Text = icon.Name,
            FontSize = fontSize,
            MaxWidth = boxWidth,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = ignored
                ? ThemeBrush("TextFillColorDisabledBrush", Colors.Gray)
                : ThemeBrush("TextFillColorSecondaryBrush", Colors.Gray),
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

        var box = new Border
        {
            Child = tile,
            Background = ThemeBrush("SubtleFillColorSecondaryBrush", Colors.Transparent),
            CornerRadius = new CornerRadius(3),
        };

        ToolTipService.SetToolTip(box, ignored
            ? $"{icon.Name}（桌面已不存在此图标，恢复时将被忽略）"
            : $"{icon.Name}（{icon.X}, {icon.Y}）");

        Canvas.SetLeft(box, originX + (icon.X * scale));
        Canvas.SetTop(box, originY + (icon.Y * scale));
        Surface.Children.Add(box);
    }

    private static SolidColorBrush ThemeBrush(string key, Windows.UI.Color fallback)
    {
        if (Application.Current.Resources.TryGetValue(key, out var value) && value is SolidColorBrush brush)
        {
            return brush;
        }

        return new SolidColorBrush(fallback);
    }
}
