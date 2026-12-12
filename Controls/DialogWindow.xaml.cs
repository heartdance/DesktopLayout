using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using DesktopLayout.Services;

namespace DesktopLayout.Controls;

/// <summary>Result of a dialog, mirroring the WinUI ContentDialog the app was written against.</summary>
public enum ContentDialogResult
{
    None,
    Primary,
    Close,
}

/// <summary>
/// A modal dialog that stands in for WinUI's <c>ContentDialog</c>. Set <see cref="Title"/>,
/// <see cref="Body"/>, <see cref="PrimaryButtonText"/> and <see cref="CloseButtonText"/>, then
/// <see cref="ShowAsync"/> to run it against the owner window and await the button the user hit.
/// </summary>
public partial class DialogWindow : Window
{
    private ContentDialogResult _result = ContentDialogResult.None;

    public DialogWindow()
    {
        InitializeComponent();
        ThemeService.AttachWindow(this);
    }

    /// <summary>The dialog body. Kept separate from <see cref="Window.Content"/>, which holds the shell.</summary>
    public object? Body
    {
        get => ContentHost.Content;
        set => ContentHost.Content = value;
    }

    public string PrimaryButtonText
    {
        get => (string)PrimaryButton.Content;
        set => PrimaryButton.Content = value;
    }

    public string CloseButtonText
    {
        get => (string)CloseButton.Content;
        set => CloseButton.Content = value;
    }

    /// <summary>
    /// False hides the whole button row, for dialogs whose changes take effect as they are made;
    /// the user closes those with the title bar.
    /// </summary>
    public bool ShowButtons
    {
        get => ButtonPanel.Visibility == Visibility.Visible;
        set => ButtonPanel.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>False hides the large title line inside the dialog; the caption bar keeps it.</summary>
    public bool ShowTitle
    {
        get => TitleText.Visibility == Visibility.Visible;
        set => TitleText.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Shows the dialog modally and returns which button closed it.</summary>
    public Task<ContentDialogResult> ShowAsync()
    {
        if (Owner is null)
        {
            Owner = Application.Current.MainWindow;
        }

        _result = ContentDialogResult.None;
        ShowDialog();
        return Task.FromResult(_result);
    }

    private void OnPrimary(object sender, RoutedEventArgs e)
    {
        _result = ContentDialogResult.Primary;
        Close();
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        _result = ContentDialogResult.Close;
        Close();
    }
}
