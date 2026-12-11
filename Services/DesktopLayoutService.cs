using System.ComponentModel;
using System.Runtime.InteropServices;
using DesktopLayout.Services.Native;

namespace DesktopLayout.Services;

/// <summary>
/// Reads and writes the position of the icons shown on the Windows desktop.
/// The desktop is a regular list view owned by Explorer, so positions are read
/// and written with <c>LVM_*</c> messages. Reading an item's label needs a small
/// buffer inside Explorer's own address space, which is what <see cref="RemoteMemory"/> provides.
/// </summary>
public sealed class DesktopLayoutService
{
    private const int TextCapacity = 1024; // characters, matching the shell's own limit
    private const int ScratchSize = 256;   // big enough for LVITEM / POINT / RECT
    private const int DefaultCell = 96;

    /// <summary>Below this a fitted step is label jitter rather than a grid.</summary>
    private const int MinGridPitch = 24;

    private const int MaxGridPitch = 2000;

    /// <summary>
    /// How many icons have to agree on a step before it is taken for Explorer's grid. A bare
    /// majority is not enough: a handful of icons dropped by hand line up on a step of their own,
    /// and following that one moves every other icon towards them.
    /// </summary>
    private const double GridAgreement = 0.7;

    /// <summary>Item rectangles are sampled over this many icons to size a cell.</summary>
    private const int CellSampleCount = 8;

    /// <summary>
    /// The grid the desktop lays its icons out on: where a cell starts, how big it is, and whether
    /// those numbers were actually read off the icons. The list view takes any coordinate it is
    /// handed, so a grid we invented ourselves moves icons onto cells Explorer never uses — which is
    /// how a restore ends up spacing icons wider than the backup recorded them.
    /// </summary>
    private record struct GridLayout(
        int OriginX,
        int OriginY,
        int CellWidth,
        int CellHeight,
        bool SnapsX,
        bool SnapsY);

    /// <summary>Reads the live layout of the desktop.</summary>
    public DesktopSnapshot Capture()
    {
        using var view = OpenView();
        return view.ToSnapshot();
    }

    /// <summary>
    /// Applies <paramref name="backup"/> to the desktop. Icons named in the backup that are
    /// gone from the desktop are skipped; desktop icons missing from the backup are packed
    /// into <paramref name="corner"/>.
    /// </summary>
    public RestoreReport Restore(LayoutBackup backup, ExtraIconCorner corner, bool rescale)
    {
        if (backup is null)
        {
            throw new ArgumentNullException(nameof(backup));
        }

        using var view = OpenView();
        var report = new RestoreReport();

        // Index every live icon by label so a backup entry can be matched to it. Labels are
        // matched case insensitively and consumed once each to keep duplicate names sane.
        var byName = new Dictionary<string, Queue<int>>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < view.Items.Count; i++)
        {
            var name = view.Items[i].Name;
            if (string.IsNullOrEmpty(name))
            {
                continue;
            }

            if (!byName.TryGetValue(name, out var queue))
            {
                byName[name] = queue = new Queue<int>();
            }

            queue.Enqueue(i);
        }

        var stored = new List<(int Index, IconPlacement Placement)>(backup.Icons.Count);
        foreach (var placement in backup.Icons)
        {
            if (string.IsNullOrEmpty(placement.Name))
            {
                continue;
            }

            if (byName.TryGetValue(placement.Name, out var queue) && queue.Count > 0)
            {
                stored.Add((queue.Dequeue(), placement));
            }
            else
            {
                report.MissingFromDesktop.Add(placement.Name);
            }
        }

        var extras = new List<int>();
        foreach (var entry in byName)
        {
            extras.AddRange(entry.Value);
        }

        extras.Sort();

        var viewWidth = view.Client.Width;
        var viewHeight = view.Client.Height;
        var cellWidth = Math.Max(1, view.CellWidth);
        var cellHeight = Math.Max(1, view.CellHeight);

        var scaleX = 1.0;
        var scaleY = 1.0;
        if (rescale && backup.ViewWidth > 0 && backup.ViewHeight > 0)
        {
            scaleX = (double)viewWidth / backup.ViewWidth;
            scaleY = (double)viewHeight / backup.ViewHeight;
            report = report with
            {
                Rescaled = Math.Abs(scaleX - 1) > 0.02 || Math.Abs(scaleY - 1) > 0.02,
            };
            if (!report.Rescaled)
            {
                scaleX = scaleY = 1.0;
            }
        }

        var assigned = new List<(int Index, int X, int Y)>(stored.Count + extras.Count);
        var cells = new CellAllocator(view.Grid, view.Client);

        // Icons the view could not name still occupy their cells, so keep those reserved.
        foreach (var (name, position) in view.Items)
        {
            if (string.IsNullOrEmpty(name))
            {
                cells.Reserve(position.X, position.Y);
            }
        }

        foreach (var (index, placement) in stored)
        {
            var x = (int)Math.Round(placement.X * scaleX);
            var y = (int)Math.Round(placement.Y * scaleY);
            var cell = cells.Take(x, y);
            assigned.Add((index, cell.X, cell.Y));
        }

        report = report with { Restored = stored.Count, MovedToCorner = extras.Select(i => view.Items[i].Name).ToList() };

        // Pack the leftovers into the requested corner as a compact block.
        var perColumn = MathX.Clamp((int)Math.Ceiling(Math.Sqrt(Math.Max(1, extras.Count))), 1, 6);
        var growLeft = corner is ExtraIconCorner.TopRight or ExtraIconCorner.BottomRight;
        var growDown = corner is ExtraIconCorner.BottomLeft or ExtraIconCorner.BottomRight;
        var anchor = cells.Corner(growLeft, growDown);
        for (var i = 0; i < extras.Count; i++)
        {
            var column = i / perColumn;
            var row = i % perColumn;
            var x = anchor.X + (growLeft ? -column : column) * cellWidth;
            var y = anchor.Y + (growDown ? -row : row) * cellHeight;
            var cell = cells.Take(x, y);
            assigned.Add((extras[i], cell.X, cell.Y));
        }

        // Order by item index so overlapping moves settle predictably.
        assigned.Sort(static (a, b) => a.Index.CompareTo(b.Index));
        var failed = 0;
        var written = 0;
        foreach (var (index, x, y) in assigned)
        {
            // Leave icons that are already where they belong untouched: Explorer has no reason
            // to relayout them, which also keeps repeating the same restore a no-op.
            var here = view.Items[index].Position;
            if (here.X == x && here.Y == y)
            {
                continue;
            }

            if (view.SetPosition(index, x, y))
            {
                written++;
            }
            else
            {
                failed++;
            }
        }

        if (written > 0)
        {
            view.Repaint();
        }

        if (view.AutoArrange)
        {
            report = report with { Warning = "桌面开启了「自动排列图标」，Explorer 会立刻把图标重新排好。请先关闭该选项再恢复。" };
        }
        else if (failed > 0)
        {
            report = report with { Warning = $"有 {failed} 个图标无法移动（可能超出了桌面范围）。" };
        }

        return report;
    }

    /// <summary>
    /// Hands out the positions icons are put at. Where Explorer's grid was fitted, an icon is set
    /// down on its nearest cell: two icons sharing one cell get scattered to the top of a column the
    /// next time the shell relayouts, and positions that were scaled to a new desktop size are not
    /// on the grid to begin with. Where no grid could be fitted the stored position is used as it
    /// stands, because a step made up here is a step every restored icon moves by.
    /// </summary>
    private sealed class CellAllocator
    {
        private const int MaxSearchRings = 400;

        private readonly GridLayout _grid;
        private readonly int _minX;
        private readonly int _minY;
        private readonly int _maxX;
        private readonly int _maxY;
        private readonly HashSet<(int X, int Y)> _taken = [];

        public CellAllocator(GridLayout grid, NativeMethods.RECT client)
        {
            _grid = grid;
            _minX = grid.SnapsX ? grid.OriginX : 0;
            _minY = grid.SnapsY ? grid.OriginY : 0;

            // The furthest an icon may go and still sit whole inside the icon area.
            _maxX = Math.Max(_minX, client.Width - grid.CellWidth);
            _maxY = Math.Max(_minY, client.Height - grid.CellHeight);
        }

        /// <summary>The corner cell icons are packed away from.</summary>
        public (int X, int Y) Corner(bool growLeft, bool growDown) =>
            (growLeft ? _maxX : _minX, growDown ? _maxY : _minY);

        public void Reserve(int x, int y) => _taken.Add(Resolve(x, y));

        /// <summary>The nearest free spot to <paramref name="x"/>, <paramref name="y"/>.</summary>
        public (int X, int Y) Take(int x, int y)
        {
            var wanted = Resolve(x, y);
            if (_taken.Add(wanted))
            {
                return wanted;
            }

            // Ring search keeps the fallback close to where the icon was meant to go.
            for (var radius = 1; radius <= MaxSearchRings; radius++)
            {
                for (var dx = -radius; dx <= radius; dx++)
                {
                    for (var dy = -radius; dy <= radius; dy++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius)
                        {
                            continue;
                        }

                        var candidate = (X: wanted.X + dx * _grid.CellWidth, Y: wanted.Y + dy * _grid.CellHeight);
                        if (!InBounds(candidate.X, candidate.Y) || !_taken.Add(candidate))
                        {
                            continue;
                        }

                        return candidate;
                    }
                }
            }

            return wanted;
        }

        private bool InBounds(int x, int y) => x >= _minX && x <= _maxX && y >= _minY && y <= _maxY;

        private (int X, int Y) Resolve(int x, int y) => (
            _grid.SnapsX ? Align(x, _grid.OriginX, _grid.CellWidth, _maxX) : MathX.Clamp(x, _minX, _maxX),
            _grid.SnapsY ? Align(y, _grid.OriginY, _grid.CellHeight, _maxY) : MathX.Clamp(y, _minY, _maxY));

        /// <summary>The cell edge nearest <paramref name="value"/>, kept inside the icon area.</summary>
        private static int Align(int value, int origin, int pitch, int max)
        {
            var cell = (int)Math.Round((value - origin) / (double)pitch);
            return origin + MathX.Clamp(cell, 0, Math.Max(0, (max - origin) / pitch)) * pitch;
        }
    }

    private DesktopView OpenView()
    {
        var listView = WaitForDesktopListView();
        if (listView == IntPtr.Zero)
        {
            throw new DesktopLayoutException("找不到桌面图标视图（Progman / SHELLDLL_DefView / SysListView32）。");
        }

        return new DesktopView(listView);
    }

    /// <summary>
    /// Locates the desktop icon list view. Explorer hosts it under Progman, or — when a
    /// wallpaper slideshow is running — under one of the WorkerW windows.
    /// </summary>
    public static IntPtr FindDesktopListView()
    {
        var listView = ProbeTopLevel(NativeMethods.FindWindow(NativeMethods.ProgmanClass, null));
        if (listView != IntPtr.Zero)
        {
            return listView;
        }

        IntPtr result = IntPtr.Zero;
        var callback = new NativeMethods.EnumWindowsProc((hwnd, _) =>
        {
            if (NativeMethods.GetClassNameOf(hwnd) != NativeMethods.WorkerWClass)
            {
                return true;
            }

            var candidate = ProbeTopLevel(hwnd);
            if (candidate == IntPtr.Zero)
            {
                return true;
            }

            result = candidate;
            return false;
        });

        NativeMethods.EnumWindows(callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        return result;
    }

    /// <summary>
    /// <see cref="FindDesktopListView"/> retried for a moment. Explorer tears the desktop view
    /// down and rebuilds it while it relayouts, so a single miss is not fatal.
    /// </summary>
    private static IntPtr WaitForDesktopListView()
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var listView = FindDesktopListView();
            if (listView != IntPtr.Zero)
            {
                return listView;
            }

            Thread.Sleep(50);
        }

        return IntPtr.Zero;
    }

    private static IntPtr ProbeTopLevel(IntPtr top)
    {
        if (top == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        var defView = NativeMethods.FindWindowEx(top, IntPtr.Zero, NativeMethods.ShellDefViewClass, null);
        return defView == IntPtr.Zero
            ? IntPtr.Zero
            : NativeMethods.FindWindowEx(defView, IntPtr.Zero, NativeMethods.ListViewClass, null);
    }

    /// <summary>A live connection to the desktop list view plus scratch memory in Explorer.</summary>
    private sealed class DesktopView : IDisposable
    {
        private RemoteMemory? _remote;

        public DesktopView(IntPtr listView)
        {
            ListView = listView;
            NativeMethods.GetClientRect(listView, out var client);
            Client = client;

            // The manifest declares PerMonitorV2, so the monitor rect comes back in physical pixels.
            var monitor = NativeMethods.MonitorFromWindow(listView, NativeMethods.MONITOR_DEFAULTTONEAREST);
            var info = new NativeMethods.MONITORINFO { Size = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
            if (monitor != IntPtr.Zero && NativeMethods.GetMonitorInfo(monitor, ref info))
            {
                ScreenWidth = info.Monitor.Width;
                ScreenHeight = info.Monitor.Height;
            }

            var dpi = NativeMethods.GetDpiForWindow(listView);
            ScalePercent = dpi > 0 ? (int)Math.Round(dpi * 100.0 / 96.0) : 100;

            var style = NativeMethods.GetWindowLong(listView, NativeMethods.GWL_STYLE);
            AutoArrange = (style & NativeMethods.LVS_AUTOARRANGE) != 0;

            Count = (int)NativeMethods.SendMessage(listView, NativeMethods.LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero);
            if (Count < 0)
            {
                Count = 0;
            }

            if (Count > 0)
            {
                _remote = RemoteMemory.Open(listView);
            }

            Items = new List<(string Name, NativeMethods.POINT Position)>(Count);
            for (var index = 0; index < Count; index++)
            {
                Items.Add((ReadName(index), ReadPosition(index)));
            }

            Grid = MeasureGrid();
            IconExtent = ShellIconSize.Current();
        }

        /// <summary>
        /// Works out the grid the icons on this desktop stand on. Icons dropped by hand while
        /// 「将图标与网格对齐」is unticked sit anywhere at all, so a grid is the step the majority of
        /// the icons agree on rather than one every coordinate has to fit — a step nothing can
        /// disagree with is what a tidy desktop shows, but one stray icon destroys it, and the
        /// guess left behind then spreads every restored icon apart. Where no step wins, that axis is
        /// reported as unknown and positions are used as they were stored.
        /// </summary>
        private GridLayout MeasureGrid()
        {
            if (Items.Count == 0)
            {
                return new GridLayout(0, 0, DefaultCell, DefaultCell, false, false);
            }

            var cell = MeasureCell();

            // A step has to be big enough to hold an icon, and no smaller than most of one: every
            // divisor of the real step explains the icons just as well, and following the smallest
            // of those would stack icons on top of each other.
            var floorX = Math.Max(MinGridPitch, (cell?.Width ?? 0) * 2 / 3);
            var floorY = Math.Max(MinGridPitch, (cell?.Height ?? 0) * 2 / 3);
            var spacing = ShellIconSpacing.For(ListView);

            var fitX = FitAxis(Items.Select(static item => item.Position.X).ToList(), floorX, spacing.Horizontal);
            var fitY = FitAxis(Items.Select(static item => item.Position.Y).ToList(), floorY, spacing.Vertical);

            return new GridLayout(
                fitX?.Origin ?? Items.Min(static item => item.Position.X),
                fitY?.Origin ?? Items.Min(static item => item.Position.Y),
                fitX?.Pitch ?? cell?.Width ?? DefaultCell,
                fitY?.Pitch ?? cell?.Height ?? DefaultCell,
                fitX is not null,
                fitY is not null);
        }

        /// <summary>
        /// The box an icon and its label are drawn in, sampled over a few icons. It is not the grid
        /// step — the step also carries the gap between neighbours, and this grows and shrinks with
        /// the label — so it only stands in for a cell size when the positions say nothing.
        /// </summary>
        private (int Width, int Height)? MeasureCell()
        {
            var width = 0;
            var height = 0;
            for (var index = 0; index < Math.Min(Items.Count, CellSampleCount); index++)
            {
                if (!TryGetItemRect(index, out var rect))
                {
                    continue;
                }

                width = Math.Max(width, rect.Width);
                height = Math.Max(height, rect.Height);
            }

            return width > 0 && height > 0 ? (width, height) : null;
        }

        /// <summary>
        /// The step, if there is one, that most of these coordinates share. A real step shows up
        /// either as the gap between two neighbouring icons or as the spacing Windows is configured
        /// with, and the second is what tells a grid apart from its multiples on a desktop that
        /// leaves whole cells empty. The origin is the first icon sharing the winning step, because
        /// the grid starts where the icons sit rather than at 0,0.
        /// </summary>
        private static (int Origin, int Pitch)? FitAxis(IReadOnlyList<int> coordinates, int smallestPlausible, int configuredPitch)
        {
            var distinct = coordinates.Distinct().OrderBy(static value => value).ToList();

            var candidates = new SortedSet<int>();
            for (var index = 1; index < distinct.Count; index++)
            {
                candidates.Add(distinct[index] - distinct[index - 1]);
            }

            if (configuredPitch >= smallestPlausible)
            {
                candidates.Add(configuredPitch);
            }

            foreach (var pitch in candidates.Where(candidate => candidate >= smallestPlausible && candidate <= MaxGridPitch))
            {
                // Icons on one grid leave the same remainder against any other icon on it.
                var shared = distinct
                    .GroupBy(value => (value - distinct[0]) % pitch)
                    .OrderByDescending(group => group.Count())
                    .ThenBy(group => group.Key)
                    .First();
                if (shared.Count() < Math.Max(2, Math.Ceiling(distinct.Count * GridAgreement)))
                {
                    continue;
                }

                return (shared.Min(), pitch);
            }

            return null;
        }

        public IntPtr ListView { get; }

        public NativeMethods.RECT Client { get; }

        public int ScreenWidth { get; }

        public int ScreenHeight { get; }

        public int ScalePercent { get; }

        public int IconExtent { get; }

        public GridLayout Grid { get; }

        public int CellWidth => Grid.CellWidth;

        public int CellHeight => Grid.CellHeight;

        public int OriginX => Grid.OriginX;

        public int OriginY => Grid.OriginY;

        public bool AutoArrange { get; }

        public int Count { get; }

        public List<(string Name, NativeMethods.POINT Position)> Items { get; }

        public DesktopSnapshot ToSnapshot() => new()
        {
            Icons = Items.Select(static item => new IconPlacement(item.Name, item.Position.X, item.Position.Y)).ToList(),
            ViewWidth = Client.Width,
            ViewHeight = Client.Height,
            ScreenWidth = ScreenWidth,
            ScreenHeight = ScreenHeight,
            ScalePercent = ScalePercent,
            IconExtent = IconExtent,
            CellWidth = CellWidth,
            CellHeight = CellHeight,
            OriginX = OriginX,
            OriginY = OriginY,
            AutoArrange = AutoArrange,
        };

        public bool SetPosition(int index, int x, int y)
        {
            var lParam = new IntPtr(((long)y << 16) | ((uint)x & 0xFFFF));
            return NativeMethods.SendMessage(ListView, NativeMethods.LVM_SETITEMPOSITION, new IntPtr(index), lParam) != IntPtr.Zero;
        }

        /// <summary>
        /// Asks Explorer to repaint the icon view. Moving an item already dirties its old and
        /// new rectangles, so this is only a nudge: never force a synchronous paint into
        /// Explorer's thread, and do not erase the background (that flashes the wallpaper).
        /// </summary>
        public void Repaint() => NativeMethods.InvalidateRect(ListView, IntPtr.Zero, false);

        public void Dispose() => _remote?.Dispose();

        private string ReadName(int index) => _remote?.ReadItemText(ListView, index) ?? string.Empty;

        private NativeMethods.POINT ReadPosition(int index) =>
            _remote is { } remote ? remote.ReadPoint(ListView, NativeMethods.LVM_GETITEMPOSITION, index) : default;

        private bool TryGetItemRect(int index, out NativeMethods.RECT rect)
        {
            rect = default;
            return _remote is { } remote && remote.ReadRect(ListView, NativeMethods.LVM_GETITEMRECT, index, out rect);
        }
    }

    /// <summary>
    /// A block of committed memory inside Explorer, plus the local staging buffer used to
    /// shuttle structures across the process boundary.
    /// </summary>
    private sealed class RemoteMemory : IDisposable
    {
        private IntPtr _process;
        private readonly IntPtr _local;
        private IntPtr _remoteBase;
        private readonly IntPtr _remoteScratch;
        private readonly IntPtr _remoteText;

        private RemoteMemory(IntPtr process, IntPtr remoteBase, IntPtr remoteScratch, IntPtr remoteText)
        {
            _process = process;
            _remoteBase = remoteBase;
            _remoteScratch = remoteScratch;
            _remoteText = remoteText;
            _local = Marshal.AllocHGlobal(ScratchSize + TextCapacity * 2);
        }

        public static RemoteMemory Open(IntPtr listView)
        {
            NativeMethods.GetWindowThreadProcessId(listView, out var processId);
            if (processId == 0)
            {
                throw new DesktopLayoutException("无法确定 Explorer 的进程 ID。");
            }

            if (!Environment.Is64BitProcess)
            {
                throw new DesktopLayoutException("需要以 64 位方式运行本程序（x64 / ARM64）才能读取桌面图标。");
            }

            const uint access = NativeMethods.PROCESS_VM_OPERATION | NativeMethods.PROCESS_VM_READ
                                                       | NativeMethods.PROCESS_VM_WRITE | NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION;
            var process = NativeMethods.OpenProcess(access, false, processId);
            if (process == IntPtr.Zero)
            {
                throw new DesktopLayoutException(
                    $"无法打开 Explorer 进程（PID {processId}）。请勿以管理员身份运行本程序。",
                    new Win32Exception(Marshal.GetLastWin32Error()));
            }

            // One allocation holds the scratch structure and the text buffer, kept apart so the
            // scratch area can be reused for every item without re-writing the pointer fields.
            var size = ScratchSize + TextCapacity * 2;
            var baseAddress = NativeMethods.VirtualAllocEx(process, IntPtr.Zero, new IntPtr(size),
                NativeMethods.MEM_COMMIT, NativeMethods.PAGE_READWRITE);
            if (baseAddress == IntPtr.Zero)
            {
                NativeMethods.CloseHandle(process);
                throw new DesktopLayoutException("无法在 Explorer 进程中分配内存。",
                    new Win32Exception(Marshal.GetLastWin32Error()));
            }

            return new RemoteMemory(process, baseAddress, baseAddress, IntPtr.Add(baseAddress, ScratchSize));
        }

        public string ReadItemText(IntPtr listView, int index)
        {
            var item = new NativeMethods.LVITEM
            {
                Mask = NativeMethods.LVIF_TEXT,
                Item = index,
                SubItem = 0,
                Text = _remoteText,
                TextMax = TextCapacity,
            };

            if (!Write(_remoteScratch, item))
            {
                return string.Empty;
            }

            var characters = NativeMethods.SendMessage(listView, NativeMethods.LVM_GETITEMTEXT, new IntPtr(index), _remoteScratch).ToInt64();
            if (characters <= 0)
            {
                return string.Empty;
            }

            characters = Math.Min(characters, TextCapacity - 1);
            if (!NativeMethods.ReadProcessMemory(_process, _remoteText, _local, new IntPtr(characters * 2), out var read)
                || read.ToInt64() != characters * 2)
            {
                return string.Empty;
            }

            return Marshal.PtrToStringUni(_local, (int)characters) ?? string.Empty;
        }

        public NativeMethods.POINT ReadPoint(IntPtr listView, int message, int index)
        {
            NativeMethods.SendMessage(listView, message, new IntPtr(index), _remoteScratch);
            return ReadStructure<NativeMethods.POINT>(_remoteScratch);
        }

        /// <summary>
        /// Reads a rectangle back from Explorer. The buffer is in/out: its first edge carries the
        /// requested kind of rectangle, and the scratch area still holds whatever the last call
        /// left there, so it has to be written first — otherwise the call is simply refused.
        /// </summary>
        public bool ReadRect(IntPtr listView, int message, int index, out NativeMethods.RECT rect)
        {
            if (!Write(_remoteScratch, new NativeMethods.RECT { Left = NativeMethods.LVIR_BOUNDS }))
            {
                rect = default;
                return false;
            }

            if (NativeMethods.SendMessage(listView, message, new IntPtr(index), _remoteScratch) == IntPtr.Zero)
            {
                rect = default;
                return false;
            }

            rect = ReadStructure<NativeMethods.RECT>(_remoteScratch);
            return true;
        }

        private bool Write<T>(IntPtr destination, T value) where T : struct
        {
            var size = Marshal.SizeOf<T>();
            Marshal.StructureToPtr(value, _local, false);
            return NativeMethods.WriteProcessMemory(_process, destination, _local, new IntPtr(size), out var written)
                   && written.ToInt64() == size;
        }

        private T ReadStructure<T>(IntPtr source) where T : struct
        {
            var size = Marshal.SizeOf<T>();
            if (size > ScratchSize
                || !NativeMethods.ReadProcessMemory(_process, source, _local, new IntPtr(size), out _))
            {
                return default;
            }

            return Marshal.PtrToStructure<T>(_local);
        }

        public void Dispose()
        {
            if (_remoteBase != IntPtr.Zero)
            {
                NativeMethods.VirtualFreeEx(_process, _remoteBase, IntPtr.Zero, NativeMethods.MEM_RELEASE);
                _remoteBase = IntPtr.Zero;
            }

            if (_local != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_local);
            }

            if (_process != IntPtr.Zero)
            {
                NativeMethods.CloseHandle(_process);
                _process = IntPtr.Zero;
            }
        }
    }
}

public sealed class DesktopLayoutException : Exception
{
    public DesktopLayoutException(string message) : base(message)
    {
    }

    public DesktopLayoutException(string message, Exception inner) : base(message, inner)
    {
    }
}
