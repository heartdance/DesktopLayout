using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace DesktopLayout.Services;

/// <summary>
/// Turns running at sign-in on and off by writing a shortcut into the user's Startup folder.
/// A registry <c>...\CurrentVersion\Run</c> entry looks like the obvious choice but is not: a
/// packaged app's writes there are redirected into its own registry store, so Windows never sees
/// them. The Startup folder is ordinary user content and is not redirected, and the shortcut
/// still shows up in the Startup list of Task Manager.
/// </summary>
public static class AutoStartManager
{
    private const string ShortcutFileName = "DesktopLayout.lnk";

    /// <summary>The shortcut file, or null when the Startup folder cannot be located.</summary>
    private static string? ShortcutPath
    {
        get
        {
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            return folder.Length == 0 ? null : Path.Combine(folder, ShortcutFileName);
        }
    }

    /// <summary>What the shortcut runs: this executable's own path.</summary>
    public static (string Target, string Arguments)? LaunchTarget => PlainTarget();

    /// <summary>Whether this build can register itself at all.</summary>
    public static bool IsSupported => ShortcutPath is not null && LaunchTarget is not null;

    public static bool IsEnabled()
    {
        var path = ShortcutPath;
        return path is not null && File.Exists(path);
    }

    /// <summary>
    /// Creates or removes the startup shortcut. Returns null on success, otherwise a message that
    /// explains what went wrong so the UI can show it as is.
    /// </summary>
    public static string? SetEnabled(bool enabled)
    {
        var path = ShortcutPath;
        if (path is null)
        {
            return Loc.Get("ErrorNoStartupFolder");
        }

        try
        {
            if (!enabled)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                return File.Exists(path) ? Loc.Get("ErrorShortcutNotRemoved") : ClearRegistryLeftover();
            }

            var target = LaunchTarget;
            if (!target.HasValue)
            {
                return Loc.Get("ErrorNoAppPath");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            WriteShortcut(path, target.Value);

            if (!File.Exists(path))
            {
                return Loc.Get("ErrorShortcutNotWritten");
            }

            return ClearRegistryLeftover();
        }
        catch (Exception ex)
        {
            return Loc.Format("ErrorAutoStartFailed", ex.GetBaseException().Message);
        }
    }

    /// <summary>
    /// Older builds wrote a <c>...\CurrentVersion\Run</c> value, which a packaged app cannot
    /// really write. Removing it is best effort: it lives in the package's own registry store.
    /// </summary>
    private static string? ClearRegistryLeftover()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            key?.DeleteValue("DesktopLayout", throwOnMissingValue: false);
            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Shell shortcuts are a binary format, so the link is built with the scripting host that
    /// every Windows install has rather than by hand.
    /// </summary>
    private static void WriteShortcut(string path, (string Target, string Arguments) launch)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell")
                        ?? throw new DesktopLayoutException(Loc.Get("ErrorNoScriptHost"));

        dynamic shell = Activator.CreateInstance(shellType)
                        ?? throw new DesktopLayoutException(Loc.Get("ErrorScriptHostFailed"));

        try
        {
            dynamic shortcut = shell.CreateShortcut(path);
            shortcut.TargetPath = launch.Target;
            shortcut.Arguments = launch.Arguments;
            shortcut.WorkingDirectory = Path.GetDirectoryName(launch.Target) ?? string.Empty;
            shortcut.Description = Loc.Get("AppTitle");
            shortcut.Save();
        }
        finally
        {
            if (Marshal.IsComObject(shell))
            {
                Marshal.ReleaseComObject(shell);
            }
        }
    }

    private static (string Target, string Arguments)? PlainTarget()
    {
        try
        {
            var path = Process.GetCurrentProcess().MainModule?.FileName;
            return string.IsNullOrEmpty(path) || !File.Exists(path)
                ? null
                : (path!, string.Empty);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
