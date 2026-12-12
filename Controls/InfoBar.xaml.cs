using System.Windows;
using System.Windows.Controls;

namespace DesktopLayout.Controls;

/// <summary>Severity of an <see cref="InfoBar"/>, mirroring the WinUI control the app was written against.</summary>
public enum InfoBarSeverity
{
    Informational,
    Success,
    Warning,
    Error,
}

/// <summary>
/// A lightweight stand-in for WinUI's InfoBar: a colored banner with a title and message, shown
/// when <see cref="IsOpen"/> is true. The app sets Title/Message/Severity/IsOpen exactly as before.
/// </summary>
public partial class InfoBar : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(InfoBar), new PropertyMetadata(string.Empty, (d, _) => ((InfoBar)d).Apply()));

    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(InfoBar), new PropertyMetadata(string.Empty, (d, _) => ((InfoBar)d).Apply()));

    public static readonly DependencyProperty SeverityProperty = DependencyProperty.Register(
        nameof(Severity), typeof(InfoBarSeverity), typeof(InfoBar), new PropertyMetadata(InfoBarSeverity.Informational, (d, _) => ((InfoBar)d).Apply()));

    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(
        nameof(IsOpen), typeof(bool), typeof(InfoBar), new PropertyMetadata(false, (d, e) => ((InfoBar)d).UpdateVisibility()));

    public InfoBar()
    {
        InitializeComponent();
        Apply();
    }

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Message { get => (string)GetValue(MessageProperty); set => SetValue(MessageProperty, value); }
    public InfoBarSeverity Severity { get => (InfoBarSeverity)GetValue(SeverityProperty); set => SetValue(SeverityProperty, value); }
    public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

    private void Apply()
    {
        TitleText.Text = Title ?? string.Empty;
        TitleText.Visibility = string.IsNullOrEmpty(Title) ? Visibility.Collapsed : Visibility.Visible;
        MessageText.Text = Message ?? string.Empty;

        var (backgroundKey, accentKey, glyph) = Severity switch
        {
            InfoBarSeverity.Success => ("InfoBarSuccessBackgroundBrush", "InfoBarSuccessBorderBrush",""),
            InfoBarSeverity.Warning => ("InfoBarWarningBackgroundBrush", "InfoBarWarningBorderBrush",""),
            InfoBarSeverity.Error => ("InfoBarErrorBackgroundBrush", "InfoBarErrorBorderBrush",""),
            _ => ("InfoBarNeutralBackgroundBrush", "InfoBarNeutralBorderBrush",""),
        };

        // Resource references instead of literal colors, so an open bar repaints on a live theme switch.
        Root.SetResourceReference(Border.BackgroundProperty, backgroundKey);
        Root.SetResourceReference(Border.BorderBrushProperty, accentKey);
        Root.BorderThickness = new Thickness(1);
        Glyph.Text = glyph;
        Glyph.SetResourceReference(TextBlock.ForegroundProperty, accentKey);
        UpdateVisibility();
    }

    private void UpdateVisibility() => Visibility = IsOpen ? Visibility.Visible : Visibility.Collapsed;
}
