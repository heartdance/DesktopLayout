using Microsoft.Win32;

namespace DesktopLayout.Services;

/// <summary>
/// The desktop icon size Explorer draws, which is the desktop right-click 「查看」selection.
/// Explorer keeps it in the desktop view bag — <c>IconSize</c> under
/// <c>HKCU\…\Shell\Bags\&lt;number&gt;\Desktop</c>, where the bag number is not fixed, so every
/// numbered bag is checked. The same pixel value names a different tier per system: Windows 11
/// runs 大 / 中等 / 小 as 96 / 48 / 32, Windows 10 as 48 / 32 / 16.
/// </summary>
internal static class ShellIconSize
{
    private static readonly string[] BagsRoots =
    [
        @"Software\Microsoft\Windows\Shell\Bags",
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags",
    ];

    /// <summary>Icon extent as Explorer records it, 0 when the view bag cannot be read.</summary>
    public static int Current()
    {
        try
        {
            foreach (var root in BagsRoots)
            {
                using var bags = Registry.CurrentUser.OpenSubKey(root);
                if (bags is null)
                {
                    continue;
                }

                foreach (var bagName in bags.GetSubKeyNames())
                {
                    if (!int.TryParse(bagName, out _))
                    {
                        continue;
                    }

                    using var desktop = bags.OpenSubKey($@"{bagName}\Desktop");
                    if (desktop?.GetValue("IconSize") is int extent && extent > 0)
                    {
                        return extent;
                    }
                }
            }

            return 0;
        }
        catch (Exception)
        {
            // Displaying the size is decoration; never let it spoil the status line.
            return 0;
        }
    }

    /// <summary>
    /// The 「查看」menu label for this extent. Ctrl+wheel leaves the desktop between presets, so
    /// the extent is matched to whichever preset is closest in proportion.
    /// </summary>
    public static string? Label(int extent)
    {
        if (extent <= 0)
        {
            return null;
        }

        var tiers = IsWindows11OrLater()
            ? new[] { (Key: "EnumIconSizeLarge", Pixels: 96.0), (Key: "EnumIconSizeMedium", Pixels: 48.0), (Key: "EnumIconSizeSmall", Pixels: 32.0) }
            : new[] { (Key: "EnumIconSizeLarge", Pixels: 48.0), (Key: "EnumIconSizeMedium", Pixels: 32.0), (Key: "EnumIconSizeSmall", Pixels: 16.0) };

        var best = tiers.OrderBy(tier => Math.Abs(Math.Log(extent / tier.Pixels))).First();
        return Loc.Get(best.Key);
    }

    private static bool IsWindows11OrLater()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return key?.GetValue("CurrentBuildNumber") is not string build
                || !int.TryParse(build, out var number)
                || number >= 22000;
        }
        catch (Exception)
        {
            return true;
        }
    }
}
