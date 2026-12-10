using DesktopLayout.Services.Native;
using Microsoft.Win32;

namespace DesktopLayout.Services;

/// <summary>
/// The desktop icon spacing Windows is configured with, read from the same registry values the
/// control panel writes. Offered to the grid fit as a candidate rather than trusted outright: the
/// horizontal value does track Explorer's grid, but the vertical one is only a minimum — Explorer
/// raises it when the icons and their labels need more room than the configured spacing gives — and
/// a change to either only takes hold once Explorer restarts.
/// </summary>
internal static class ShellIconSpacing
{
    private const string WindowMetricsKey = @"Control Panel\Desktop\WindowMetrics";
    private const int TwipsPerInch = 1440;

    /// <summary>Spacing in the pixels of the monitor hosting the desktop, 0 when it cannot be read.</summary>
    public static (int Horizontal, int Vertical) For(IntPtr view)
    {
        var dpi = NativeMethods.GetDpiForWindow(view);
        return dpi == 0 ? (0, 0) : (Read("IconSpacing", dpi), Read("IconVerticalSpacing", dpi));
    }

    private static int Read(string name, uint dpi)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(WindowMetricsKey);
            if (key?.GetValue(name) is not { } value)
            {
                return 0;
            }

            // Stored as a string of twips, negated by convention.
            var twips = value switch
            {
                string text when int.TryParse(text, out var written) => written,
                int number => number,
                _ => 0,
            };

            return twips == 0 ? 0 : (int)Math.Round(Math.Abs((double)twips) * dpi / TwipsPerInch);
        }
        catch (Exception)
        {
            // Nothing to lose by failing here: the grid simply has to come from the icons alone.
            return 0;
        }
    }
}
