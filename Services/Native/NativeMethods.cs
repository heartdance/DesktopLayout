using System.Runtime.InteropServices;
using System.Text;

namespace DesktopLayout.Services.Native;

/// <summary>
/// Win32 bindings used to read and write the position of the desktop icon
/// list view (the <c>SysListView32</c> control hosted by <c>Progman</c>).
/// </summary>
internal static class NativeMethods
{
    private const string User32 = "user32.dll";
    private const string Kernel32 = "kernel32.dll";

    // Window classes used by the shell to host desktop icons.
    public const string ProgmanClass = "Progman";
    public const string ShellDefViewClass = "SHELLDLL_DefView";
    public const string ListViewClass = "SysListView32";
    public const string WorkerWClass = "WorkerW";

    // Messages.
    public const int LVM_FIRST = 0x1000;
    public const int LVM_GETITEMCOUNT = LVM_FIRST + 4;   // 0x1004
    public const int LVM_GETITEMRECT = LVM_FIRST + 14;   // 0x100E
    public const int LVM_SETITEMPOSITION = LVM_FIRST + 15; // 0x100F
    public const int LVM_SETITEMPOSITION32 = LVM_FIRST + 49; // 0x1031, lParam = pointer to POINT
    public const int LVM_GETITEMPOSITION = LVM_FIRST + 16; // 0x1010
    public const int LVM_GETITEMTEXT = LVM_FIRST + 115;  // 0x1073, LVM_GETITEMTEXTW

    public const uint LVIF_TEXT = 0x0001;

    /// <summary>The whole cell an icon and its label live in — what <see cref="LVM_GETITEMRECT"/> is asked for.</summary>
    public const int LVIR_BOUNDS = 0;

    public const int GWL_STYLE = -16;
    public const uint LVS_AUTOARRANGE = 0x00000100;

    public const uint MEM_COMMIT = 0x1000;
    public const uint MEM_RELEASE = 0x8000;
    public const uint PAGE_READWRITE = 0x04;

    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    public const uint PROCESS_VM_OPERATION = 0x0008;
    public const uint PROCESS_VM_READ = 0x0010;
    public const uint PROCESS_VM_WRITE = 0x0020;

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    /// <summary>
    /// LVITEMW as laid out in a 64-bit process. Only the leading fields are ever
    /// filled in; the tail keeps the struct the size Explorer expects.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct LVITEM
    {
        public uint Mask;
        public int Item;
        public int SubItem;
        public uint State;
        public uint StateMask;
        public IntPtr Text;
        public int TextMax;
        public int Image;
        public IntPtr Param;
        public int Indent;
        public int GroupId;
        public uint Columns;
        public IntPtr ColumnMask;
        public IntPtr ColumnFormat;
        public int Group;
    }

    [DllImport(User32, SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "FindWindowW")]
    public static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport(User32, SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "FindWindowExW")]
    public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName);

    [DllImport(User32, SetLastError = true)]
    public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport(User32, SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport(User32)]
    public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport(User32)]
    public static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

    [DllImport(User32, SetLastError = true)]
    public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

    [DllImport(User32, SetLastError = true)]
    public static extern bool InvalidateRect(IntPtr hWnd, IntPtr rect, bool eraseBackground);

    [DllImport(User32, SetLastError = true)]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    /// <summary>Dot per inch of the monitor the window is on, needed to turn twips into pixels.</summary>
    [DllImport(User32)]
    public static extern uint GetDpiForWindow(IntPtr hWnd);

    public const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public int Size;
        public RECT Monitor;
        public RECT WorkArea;
        public uint Flags;
    }

    [DllImport(User32)]
    public static extern IntPtr MonitorFromWindow(IntPtr hWnd, uint flag);

    [DllImport(User32, SetLastError = true)]
    public static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern bool CloseHandle(IntPtr handle);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, IntPtr size, uint allocationType, uint protection);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern bool VirtualFreeEx(IntPtr process, IntPtr address, IntPtr size, uint freeType);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern bool ReadProcessMemory(IntPtr process, IntPtr baseAddress, IntPtr buffer, IntPtr size, out IntPtr read);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern bool WriteProcessMemory(IntPtr process, IntPtr baseAddress, IntPtr buffer, IntPtr size, out IntPtr written);

    public static string GetClassNameOf(IntPtr hWnd)
    {
        var builder = new StringBuilder(256);
        GetClassName(hWnd, builder, builder.Capacity);
        return builder.ToString();
    }
}
