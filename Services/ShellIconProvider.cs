using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopLayout.Services;

/// <summary>
/// Real icon images for desktop items. Names come from Explorer's desktop list, which mixes plain
/// files with namespace items (回收站, 此电脑), so a name is matched against the desktop folder
/// enumerated through <c>Shell.Application</c> — the same view Explorer shows, localized names and
/// all — and the resulting path is handed to the shell: display paths of the form <c>::{CLSID}</c>
/// are parsed to a PIDL first, ordinary paths are used directly. Results are cached per name.
/// </summary>
internal static class ShellIconProvider
{
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string>? _paths;

    public static ImageSource? TryGet(string name)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(name, out var cached))
            {
                return cached;
            }
        }

        var icon = Load(name);
        lock (Cache)
        {
            Cache[name] = icon;
        }

        return icon;
    }

    private static ImageSource? Load(string name)
    {
        var path = ResolvePath(name);
        if (path is null)
        {
            return null;
        }

        IntPtr pidl = IntPtr.Zero;
        try
        {
            uint flags = ShgfiIcon | ShgfiLargeIcon;
            var info = new ShellFileInfo();
            uint result;
            if (path.StartsWith("::", StringComparison.Ordinal))
            {
                if (SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out _) != 0 || pidl == IntPtr.Zero)
                {
                    return null;
                }

                flags |= ShgfiPidl;
                result = SHGetFileInfo(pidl, 0, ref info, (uint)Marshal.SizeOf<ShellFileInfo>(), flags);
            }
            else
            {
                result = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<ShellFileInfo>(), flags);
            }

            if (result == 0 || info.IconHandle == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(
                    info.IconHandle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                DestroyIcon(info.IconHandle);
            }
        }
        catch (Exception)
        {
            // A missing preview icon is cosmetic; the tile falls back to a plain glyph.
            return null;
        }
        finally
        {
            if (pidl != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(pidl);
            }
        }
    }

    private static string? ResolvePath(string name)
    {
        var paths = Paths();
        return paths is not null && paths.TryGetValue(name, out var path) ? path : null;
    }

    private static Dictionary<string, string>? Paths()
    {
        if (_paths is not null)
        {
            return _paths;
        }

        try
        {
            var shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!);
            if (shell is null)
            {
                return null;
            }

            dynamic folder = ((dynamic)shell).NameSpace(0);
            dynamic items = folder.Items();
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (dynamic item in items)
            {
                string itemName = item.Name;
                string itemPath = item.Path;
                if (!string.IsNullOrEmpty(itemPath))
                {
                    map[itemName] = itemPath;
                }
            }

            _paths = map;
            return _paths;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private const uint ShgfiIcon = 0x000000100;
    private const uint ShgfiLargeIcon = 0x000000000;
    private const uint ShgfiPidl = 0x000000008;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public IntPtr IconHandle;
        public int IconIndex;
        public uint Attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint SHGetFileInfo(
        string path, uint fileAttributes, ref ShellFileInfo info, uint size, uint flags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint SHGetFileInfo(
        IntPtr pidl, uint fileAttributes, ref ShellFileInfo info, uint size, uint flags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(
        [MarshalAs(UnmanagedType.LPWStr)] string displayName,
        IntPtr bindContext,
        out IntPtr pidl,
        uint reserved,
        out uint attributes);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr handle);
}
