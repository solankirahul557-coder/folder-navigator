// Folder Navigator - hold right mouse button to open a radial menu of 6 folders.
// Written for the C# 5 compiler that ships with Windows (.NET Framework 4.x). Build with build.ps1.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // FolderNavigator.exe --open "C:\some\folder"  -> open/bring to front, then exit
        if (args.Length == 2 && args[0] == "--open")
        {
            string err = FolderOpener.Open(Environment.ExpandEnvironmentVariables(args[1]), Config.Load().AllPaths());
            Environment.ExitCode = err == null ? 0 : 1;
            return;
        }
        bool created;
        var mutex = new Mutex(true, "FolderNavigator_SingleInstance_Mutex", out created);
        if (!created)
        {
            MessageBox.Show("Folder Navigator is already running.\nLook for its icon in the system tray.",
                "Folder Navigator", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Native.SetProcessDPIAware();
        try { Startup.Migrate(); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new NavigatorContext());
        GC.KeepAlive(mutex);
    }
}

// ---------------------------------------------------------------- Config

class Slot
{
    public string Name = "";
    public string Path = "";
}

class Config
{
    public const int SlotCount = 6;
    public Slot[] Slots = new Slot[SlotCount];
    public int HoldMs = 2000;
    public bool Enabled = true;

    public static string Dir
    {
        get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FolderNavigator"); }
    }
    public static string FilePath { get { return System.IO.Path.Combine(Dir, "config.txt"); } }
    public static bool Exists { get { return File.Exists(FilePath); } }

    public string[] AllPaths()
    {
        var all = new List<string>();
        foreach (var s in Slots)
            if (s != null && !string.IsNullOrEmpty(s.Path)) all.Add(Environment.ExpandEnvironmentVariables(s.Path.Trim().Trim('"')));
        return all.ToArray();
    }

    public static Config Load()
    {
        var c = new Config();
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        c.Slots[0] = new Slot { Name = "Desktop", Path = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
        c.Slots[1] = new Slot { Name = "Documents", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        c.Slots[2] = new Slot { Name = "Downloads", Path = System.IO.Path.Combine(profile, "Downloads") };
        c.Slots[3] = new Slot { Name = "Pictures", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
        c.Slots[4] = new Slot { Name = "Videos", Path = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos) };
        c.Slots[5] = new Slot { Name = "Home", Path = profile };
        if (!Exists) return c;
        try
        {
            foreach (var raw in File.ReadAllLines(FilePath))
            {
                int eq = raw.IndexOf('=');
                if (eq < 0) continue;
                string key = raw.Substring(0, eq).Trim().ToLowerInvariant();
                string val = raw.Substring(eq + 1);
                if (key == "hold") { int ms; if (int.TryParse(val, out ms)) c.HoldMs = Math.Max(200, Math.Min(10000, ms)); }
                else if (key == "enabled") c.Enabled = val.Trim() != "0";
                else if (key.StartsWith("slot"))
                {
                    int i;
                    if (int.TryParse(key.Substring(4), out i) && i >= 0 && i < SlotCount)
                    {
                        int bar = val.IndexOf('|');
                        c.Slots[i] = bar < 0 ? new Slot { Name = val, Path = "" }
                                             : new Slot { Name = val.Substring(0, bar), Path = val.Substring(bar + 1) };
                    }
                }
            }
        }
        catch { }
        return c;
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        var lines = new List<string>();
        lines.Add("hold=" + HoldMs);
        lines.Add("enabled=" + (Enabled ? "1" : "0"));
        for (int i = 0; i < SlotCount; i++)
            lines.Add("slot" + i + "=" + Slots[i].Name.Replace("|", "/") + "|" + Slots[i].Path);
        File.WriteAllLines(FilePath, lines.ToArray());
    }
}

static class Startup
{
    // A shortcut in the user's Startup folder. (Windows was found to skip this tool's
    // entry in the registry Run key at logon, while it always opens the Startup folder.)
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "FolderNavigator";

    static string ShortcutPath
    {
        get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Folder Navigator.lnk"); }
    }

    public static bool IsEnabled()
    {
        return File.Exists(ShortcutPath);
    }

    // Earlier versions used the registry Run key: switch those to the Startup shortcut,
    // and keep an existing shortcut pointing at this copy of the program.
    public static void Migrate()
    {
        bool hadRunKey;
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
            hadRunKey = k != null && k.GetValue(ValueName) != null;
        if (hadRunKey || IsEnabled()) Set(true);
    }

    public static void Set(bool on)
    {
        // Remove the old registry entry used by earlier versions.
        using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            if (k.GetValue(ValueName) != null) k.DeleteValue(ValueName);

        if (!on) { if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath); return; }
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        try
        {
            object lnk = shell.GetType().InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { ShortcutPath });
            Type lt = lnk.GetType();
            lt.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { Application.ExecutablePath });
            lt.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, lnk, new object[] { System.IO.Path.GetDirectoryName(Application.ExecutablePath) });
            lt.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, lnk, null);
            Marshal.ReleaseComObject(lnk);
        }
        finally { Marshal.ReleaseComObject(shell); }
    }
}

// ---------------------------------------------------------------- Main logic (tray + mouse hook)

class NavigatorContext : ApplicationContext
{
    enum State { Idle, Pending, PassThrough, Active, Cancelled }

    static readonly IntPtr Magic = new IntPtr(0x4E415649); // marks clicks we re-inject ourselves
    const int MoveTolerance = 12;

    Config cfg;
    NotifyIcon tray;
    ToolStripMenuItem enabledItem;
    WheelOverlay overlay;
    System.Windows.Forms.Timer holdTimer;
    Native.LowLevelMouseProc hookProc; // keep a reference so the GC does not collect it
    IntPtr hook;
    State state = State.Idle;
    Point downPt;
    SettingsForm settings;

    public NavigatorContext()
    {
        bool firstRun = !Config.Exists;
        cfg = Config.Load();

        overlay = new WheelOverlay();
        var h = overlay.Handle; // force handle creation (used for BeginInvoke)

        holdTimer = new System.Windows.Forms.Timer();
        holdTimer.Tick += OnHoldElapsed;

        var menu = new ContextMenuStrip();
        menu.Items.Add("Settings...", null, delegate { ShowSettings(); });
        enabledItem = new ToolStripMenuItem("Enabled", null, delegate { cfg.Enabled = !cfg.Enabled; enabledItem.Checked = cfg.Enabled; cfg.Save(); });
        enabledItem.Checked = cfg.Enabled;
        menu.Items.Add(enabledItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, delegate { ExitThread(); });

        tray = new NotifyIcon();
        tray.Icon = MakeTrayIcon();
        tray.Text = "Folder Navigator";
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { ShowSettings(); };
        tray.Visible = true;

        hookProc = HookCallback;
        hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, hookProc, Native.GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero)
            MessageBox.Show("Could not install the mouse hook.", "Folder Navigator", MessageBoxButtons.OK, MessageBoxIcon.Error);

        if (firstRun)
        {
            cfg.Save();
            tray.ShowBalloonTip(5000, "Folder Navigator is running",
                "Hold the right mouse button for 2 seconds anywhere, drag to a folder and release. Double-click this tray icon to change folders.",
                ToolTipIcon.Info);
            ShowSettings();
        }
    }

    protected override void ExitThreadCore()
    {
        if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
        tray.Visible = false;
        tray.Dispose();
        overlay.Dispose();
        base.ExitThreadCore();
    }

    void ShowSettings()
    {
        if (settings != null && !settings.IsDisposed) { settings.Activate(); return; }
        settings = new SettingsForm(cfg);
        settings.FormClosed += delegate
        {
            if (settings.DialogResult == DialogResult.OK) enabledItem.Checked = cfg.Enabled;
            settings = null;
        };
        settings.Show();
        settings.Activate();
    }

    // ---- mouse hook

    IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
            if (info.dwExtraInfo != Magic)
            {
                bool swallow = false;
                try { swallow = HandleMouse(wParam.ToInt32(), new Point(info.pt.x, info.pt.y)); }
                catch { state = State.Idle; }
                if (swallow) return new IntPtr(1);
            }
        }
        return Native.CallNextHookEx(hook, nCode, wParam, lParam);
    }

    bool HandleMouse(int msg, Point pt)
    {
        switch (state)
        {
            case State.Idle:
                if (msg == Native.WM_RBUTTONDOWN && cfg.Enabled)
                {
                    state = State.Pending;
                    downPt = pt;
                    holdTimer.Interval = cfg.HoldMs;
                    holdTimer.Start();
                    return true; // hold the click back until we know what the user wants
                }
                break;

            case State.Pending:
                if (msg == Native.WM_MOUSEMOVE && Distance(pt, downPt) > MoveTolerance)
                {
                    // user is right-dragging (e.g. in Explorer/Blender): give the press back to the app
                    holdTimer.Stop();
                    state = State.PassThrough;
                    overlay.BeginInvoke((MethodInvoker)delegate { SendRight(true, false); });
                }
                else if (msg == Native.WM_RBUTTONUP)
                {
                    // short click: replay a normal right-click
                    holdTimer.Stop();
                    state = State.Idle;
                    overlay.BeginInvoke((MethodInvoker)delegate { SendRight(true, true); });
                    return true;
                }
                break;

            case State.PassThrough:
                if (msg == Native.WM_RBUTTONUP) state = State.Idle;
                break;

            case State.Active:
                if (msg == Native.WM_MOUSEMOVE)
                {
                    overlay.UpdatePointer(pt);
                }
                else if (msg == Native.WM_RBUTTONUP)
                {
                    int sel = overlay.SelectionAt(pt);
                    overlay.HideWheel();
                    state = State.Idle;
                    if (sel >= 0) overlay.BeginInvoke((MethodInvoker)delegate { Open(sel); });
                    return true;
                }
                else if (msg == Native.WM_LBUTTONDOWN)
                {
                    overlay.HideWheel(); // left click cancels
                    state = State.Cancelled;
                    return true;
                }
                break;

            case State.Cancelled:
                if (msg == Native.WM_LBUTTONUP) return true;
                if (msg == Native.WM_RBUTTONUP) { state = State.Idle; return true; }
                break;
        }
        return false;
    }

    void OnHoldElapsed(object sender, EventArgs e)
    {
        holdTimer.Stop();
        if (state != State.Pending) return;
        state = State.Active;
        overlay.ShowWheel(downPt, cfg);
        overlay.UpdatePointer(Cursor.Position);
    }

    static double Distance(Point a, Point b)
    {
        double dx = a.X - b.X, dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    static void SendRight(bool down, bool up)
    {
        var inputs = new List<Native.INPUT>();
        if (down) inputs.Add(MouseInput(Native.MOUSEEVENTF_RIGHTDOWN));
        if (up) inputs.Add(MouseInput(Native.MOUSEEVENTF_RIGHTUP));
        Native.SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(Native.INPUT)));
    }

    static Native.INPUT MouseInput(uint flags)
    {
        var i = new Native.INPUT();
        i.type = Native.INPUT_MOUSE;
        i.mi.dwFlags = flags;
        i.mi.dwExtraInfo = Magic;
        return i;
    }

    void Open(int index)
    {
        var slot = cfg.Slots[index];
        string path = Environment.ExpandEnvironmentVariables((slot.Path ?? "").Trim().Trim('"'));
        if (path.Length == 0)
        {
            tray.ShowBalloonTip(3000, "Folder Navigator", "No folder set for this slot. Double-click the tray icon to set one.", ToolTipIcon.Info);
            return;
        }
        // Done on a background thread so the mouse hook never waits on it.
        var t = new Thread(() =>
        {
            string why = FolderOpener.Open(path, cfg.AllPaths());
            if (why != null)
            {
                overlay.BeginInvoke((MethodInvoker)delegate
                {
                    tray.ShowBalloonTip(4000, "Could not open " + slot.Name, path + "\n" + why, ToolTipIcon.Warning);
                });
            }
        });
        t.IsBackground = true;
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    static Icon MakeTrayIcon()
    {
        using (var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (var b = new SolidBrush(Color.FromArgb(235, 40, 40, 46))) g.FillEllipse(b, 1, 1, 30, 30);
                using (var p = new Pen(Color.FromArgb(150, 255, 255, 255), 2f)) g.DrawEllipse(p, 7, 7, 18, 18);
                using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, 11, 11, 10, 10);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }
}

// ---------------------------------------------------------------- Opening folders

static class FolderOpener
{
    static readonly Guid IID_IShellBrowser = new Guid("000214E2-0000-0000-C000-000000000046");

    [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider_
    {
        [PreserveSig] int QueryService(ref Guid sid, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser_
    {
        [PreserveSig] int GetWindow(out IntPtr hwnd);
    }

    // Returns null on success, or a short error message. Call on an STA thread.
    // allSlots: every slot's path. A folder that contains another slot (e.g. Desktop) only
    // matches a window showing exactly that folder, not windows somewhere inside it.
    public static string Open(string path, string[] allSlots = null)
    {
        Native.AllowSetForegroundWindow(-1);
        try
        {
            if (Directory.Exists(path))
            {
                string want = Normalize(path);
                bool allowInside = true;
                if (allSlots != null)
                    foreach (string s in allSlots)
                        if (Normalize(s).StartsWith(want + "\\")) { allowInside = false; break; }
                if (ActivateExisting(path, allowInside)) return null;
            }
        }
        catch { } // fall back to opening a new window

        // Ask the running shell to open it (much faster than starting a new explorer.exe).
        long r = Native.ShellExecute(IntPtr.Zero, "open", path, null, null, 1).ToInt64(); // folders, files, apps, URLs
        if (r > 32) return null;
        return r == 2 || r == 3 ? "Folder or file not found." : "Windows error code " + r + ".";
    }

    // If an Explorer window is already showing this folder (or a folder inside it),
    // bring it to the front instead of opening another window.
    static bool ActivateExisting(string path, bool allowInside)
    {
        string want = Normalize(path);
        IntPtr exact = IntPtr.Zero, inside = IntPtr.Zero;
        int insideRank = int.MaxValue;
        Type t = Type.GetTypeFromProgID("Shell.Application");
        object shell = Activator.CreateInstance(t);
        try
        {
            object wins = Call(shell, "Windows");
            int count = Convert.ToInt32(Prop(wins, "Count"));
            for (int i = 0; i < count && exact == IntPtr.Zero; i++)
            {
                object w = null;
                try
                {
                    w = wins.GetType().InvokeMember("Item", System.Reflection.BindingFlags.InvokeMethod, null, wins, new object[] { i });
                    if (w == null) continue;
                    object self = Prop(Prop(Prop(w, "Document"), "Folder"), "Self");
                    string have = Normalize((string)Prop(self, "Path"));
                    bool same = have == want;
                    if (!same && !(allowInside && have.StartsWith(want + "\\"))) continue;
                    IntPtr top = new IntPtr(Convert.ToInt64(Prop(w, "HWND")));
                    if (!IsActiveTab(w, top)) continue; // open in a background tab: can't switch tabs, keep looking
                    if (same) { exact = top; break; }
                    int rank = ZRank(top); // several windows inside the folder: use the most recently used one
                    if (rank < insideRank) { insideRank = rank; inside = top; }
                }
                catch { }
                finally { if (w != null && Marshal.IsComObject(w)) Marshal.ReleaseComObject(w); }
            }
        }
        finally { Marshal.ReleaseComObject(shell); }

        IntPtr pick = exact != IntPtr.Zero ? exact : inside;
        if (pick == IntPtr.Zero) return false;
        Native.BringToFront(pick);
        return true;
    }

    // Position in the window stack (0 = topmost); lower means used more recently.
    static int ZRank(IntPtr hwnd)
    {
        int n = 0;
        for (IntPtr h = Native.GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = Native.GetWindow(h, 2 /* GW_HWNDNEXT */), n++)
            if (h == hwnd) return n;
        return int.MaxValue - 1;
    }

    // Windows 11 Explorer has tabs: each tab is listed separately, all sharing the window handle.
    static bool IsActiveTab(object w, IntPtr top)
    {
        IntPtr activeTab = Native.FindWindowEx(top, IntPtr.Zero, "ShellTabWindowClass", null);
        if (activeTab == IntPtr.Zero) return true; // no tabs (Windows 10)
        try
        {
            var sp = (IServiceProvider_)w;
            Guid sid = IID_IShellBrowser, iid = IID_IShellBrowser;
            object o;
            if (sp.QueryService(ref sid, ref iid, out o) != 0 || o == null) return true;
            IntPtr tab;
            ((IShellBrowser_)o).GetWindow(out tab);
            Marshal.ReleaseComObject(o);
            return tab == activeTab;
        }
        catch { return true; }
    }

    static string Normalize(string p)
    {
        p = (p ?? "").Trim().Trim('"');
        try { p = Path.GetFullPath(p); } catch { }
        return p.TrimEnd('\\', '/').ToLowerInvariant();
    }

    static object Prop(object o, string name)
    {
        return o.GetType().InvokeMember(name, System.Reflection.BindingFlags.GetProperty, null, o, null);
    }

    static object Call(object o, string name)
    {
        return o.GetType().InvokeMember(name, System.Reflection.BindingFlags.InvokeMethod, null, o, null);
    }
}

// ---------------------------------------------------------------- Radial overlay (per-pixel alpha window)

class WheelOverlay : Form
{
    Config cfg;
    Point center;      // screen coords of wheel centre
    Point winPos;       // screen coords of window top-left
    int winSize;
    float dpi = 1f;
    int selection = -1;
    float anim = 1f;
    bool visible;
    System.Windows.Forms.Timer animTimer;

    const float BackR = 180, RingR = 120, ItemR = 45, CenterR = 28;

    public WheelOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        animTimer = new System.Windows.Forms.Timer();
        animTimer.Interval = 15;
        animTimer.Tick += delegate
        {
            anim = Math.Min(1f, anim + 0.16f);
            Render();
            if (anim >= 1f) animTimer.Stop();
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW
                        | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    public void ShowWheel(Point at, Config config)
    {
        cfg = config;
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
        winSize = (int)Math.Ceiling((BackR + 8) * 2 * dpi);

        // keep the whole wheel on the screen where the click happened
        Rectangle scr = Screen.FromPoint(at).Bounds;
        int half = winSize / 2;
        int cx = Math.Max(scr.Left + half, Math.Min(scr.Right - half, at.X));
        int cy = Math.Max(scr.Top + half, Math.Min(scr.Bottom - half, at.Y));
        center = new Point(cx, cy);
        winPos = new Point(cx - half, cy - half);

        selection = -1;
        anim = 0f;
        visible = true;
        Render();
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, winPos.X, winPos.Y, winSize, winSize,
            Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        animTimer.Start();
    }

    public void HideWheel()
    {
        visible = false;
        animTimer.Stop();
        Native.ShowWindow(Handle, Native.SW_HIDE);
    }

    public int SelectionAt(Point pt)
    {
        double dx = pt.X - center.X, dy = pt.Y - center.Y;
        if (Math.Sqrt(dx * dx + dy * dy) < (CenterR + 6) * dpi) return -1;
        double deg = Math.Atan2(dy, dx) * 180 / Math.PI + 90; // 0 = straight up
        int idx = (int)Math.Round(deg / 60.0);
        return ((idx % 6) + 6) % 6;
    }

    public void UpdatePointer(Point pt)
    {
        if (!visible) return;
        int s = SelectionAt(pt);
        if (s != selection) { selection = s; if (!animTimer.Enabled) Render(); }
    }

    void Render()
    {
        if (cfg == null || winSize <= 0) return;
        float ease = 1f - (1f - anim) * (1f - anim) * (1f - anim);
        float k = dpi * (0.75f + 0.25f * ease);
        byte alpha = (byte)(255 * Math.Min(1f, anim * 1.4f));

        using (var bmp = new Bitmap(winSize, winSize, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);
                float cx = center.X - winPos.X, cy = center.Y - winPos.Y;

                // backdrop
                float R = BackR * k;
                using (var b = new SolidBrush(Color.FromArgb(215, 24, 24, 28))) g.FillEllipse(b, cx - R, cy - R, 2 * R, 2 * R);
                using (var p = new Pen(Color.FromArgb(55, 255, 255, 255), 1.2f * dpi)) g.DrawEllipse(p, cx - R, cy - R, 2 * R, 2 * R);

                // highlighted sector
                if (selection >= 0)
                {
                    using (var b = new SolidBrush(Color.FromArgb(55, 10, 132, 255)))
                        g.FillPie(b, cx - R, cy - R, 2 * R, 2 * R, -90 + 60 * selection - 30, 60);
                }

                using (var font = new Font("Segoe UI", 11.5f * k, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var boldFont = new Font("Segoe UI Semibold", 12f * k, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near, Trimming = StringTrimming.EllipsisWord })
                {
                    for (int i = 0; i < Config.SlotCount; i++)
                    {
                        var slot = cfg.Slots[i];
                        bool empty = string.IsNullOrWhiteSpace(slot.Path);
                        bool on = i == selection;
                        double a = (-90 + 60 * i) * Math.PI / 180;
                        float ix = cx + (float)Math.Cos(a) * RingR * k;
                        float iy = cy + (float)Math.Sin(a) * RingR * k;
                        float br = (on ? ItemR * 1.14f : ItemR) * k;

                        Color fill = on ? Color.FromArgb(255, 10, 132, 255)
                                   : empty ? Color.FromArgb(120, 70, 70, 76) : Color.FromArgb(255, 58, 58, 64);
                        using (var b = new SolidBrush(fill)) g.FillEllipse(b, ix - br, iy - br, 2 * br, 2 * br);

                        DrawFolder(g, ix, iy - 17 * k, 24 * k, on ? Color.White : empty ? Color.FromArgb(110, 255, 204, 77) : Color.FromArgb(255, 255, 204, 77));

                        string label = string.IsNullOrWhiteSpace(slot.Name) ? (empty ? "Empty" : SettingsForm.FolderName(slot.Path)) : slot.Name;
                        // up to two lines of text under the folder icon
                        var rect = new RectangleF(ix - br + 7 * k, iy - 2 * k, 2 * br - 14 * k, 32 * k);
                        using (var tb = new SolidBrush(empty && !on ? Color.FromArgb(140, 255, 255, 255) : Color.White))
                            g.DrawString(label, on ? boldFont : font, tb, rect, sf);
                    }
                }

                // centre button (release here = cancel)
                float cr = CenterR * k;
                using (var b = new SolidBrush(selection < 0 ? Color.FromArgb(245, 245, 245, 247) : Color.FromArgb(150, 245, 245, 247)))
                    g.FillEllipse(b, cx - cr, cy - cr, 2 * cr, 2 * cr);
                using (var p = new Pen(Color.FromArgb(200, 40, 40, 46), 2.4f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    float x = 8 * k;
                    g.DrawLine(p, cx - x, cy - x, cx + x, cy + x);
                    g.DrawLine(p, cx - x, cy + x, cx + x, cy - x);
                }
            }
            Push(bmp, alpha);
        }
    }

    static void DrawFolder(Graphics g, float cx, float cy, float w, Color c)
    {
        float h = w * 0.74f;
        float x = cx - w / 2, y = cy - h / 2;
        using (var b = new SolidBrush(c))
        using (var back = RoundRect(x, y, w * 0.45f, h * 0.35f, w * 0.08f))
        using (var body = RoundRect(x, y + h * 0.18f, w, h * 0.82f, w * 0.1f))
        {
            g.FillPath(b, back);
            g.FillPath(b, body);
        }
    }

    static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    void Push(Bitmap bmp, byte alpha)
    {
        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        IntPtr memDc = Native.CreateCompatibleDC(screenDc);
        IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr old = Native.SelectObject(memDc, hBmp);
        try
        {
            var size = new Native.SIZE { cx = bmp.Width, cy = bmp.Height };
            var src = new Native.POINT { x = 0, y = 0 };
            var top = new Native.POINT { x = winPos.X, y = winPos.Y };
            var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = alpha, AlphaFormat = 1 };
            Native.UpdateLayeredWindow(Handle, screenDc, ref top, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
        }
        finally
        {
            Native.SelectObject(memDc, old);
            Native.DeleteObject(hBmp);
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }
}

// ---------------------------------------------------------------- Settings window

class SettingsForm : Form
{
    static readonly string[] Positions = { "Top", "Top right", "Bottom right", "Bottom", "Bottom left", "Top left" };
    Config cfg;
    TextBox[] names = new TextBox[Config.SlotCount];
    TextBox[] paths = new TextBox[Config.SlotCount];
    NumericUpDown hold;
    CheckBox enabled, startup;

    public SettingsForm(Config config)
    {
        cfg = config;
        Text = "Folder Navigator - Settings";
        Font = new Font("Segoe UI", 9f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Font;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        ShowIcon = false;

        var root = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Padding = new Padding(14), Dock = DockStyle.Fill };

        var intro = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(640, 0),
            Text = "Hold the right mouse button, wait for the wheel, drag towards a folder and release.\n" +
                   "Release in the centre (or left-click) to cancel. Tip: you can drag a folder from Explorer onto a path box.",
            Margin = new Padding(0, 0, 0, 10)
        };
        root.Controls.Add(intro);

        var grid = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, Margin = new Padding(0) };
        grid.Controls.Add(Header("Position"), 0, 0);
        grid.Controls.Add(Header("Name"), 1, 0);
        grid.Controls.Add(Header("Folder path"), 2, 0);
        for (int i = 0; i < Config.SlotCount; i++)
        {
            int idx = i;
            grid.Controls.Add(new Label { Text = Positions[i], AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 10, 0) }, 0, i + 1);
            names[i] = new TextBox { Width = 140, Text = cfg.Slots[i].Name };
            paths[i] = new TextBox { Width = 360, Text = cfg.Slots[i].Path, AllowDrop = true };
            lastAuto[i] = FolderName(cfg.Slots[i].Path);
            paths[i].TextChanged += delegate { AutoName(idx); };
            paths[i].DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            paths[i].DragDrop += (s, e) =>
            {
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) SetPath(idx, files[0]);
            };
            var browse = new Button { Text = "Browse...", AutoSize = true };
            browse.Click += delegate
            {
                using (var dlg = new FolderBrowserDialog { Description = "Choose folder for \"" + Positions[idx] + "\"", ShowNewFolderButton = true })
                {
                    if (Directory.Exists(paths[idx].Text)) dlg.SelectedPath = paths[idx].Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK) SetPath(idx, dlg.SelectedPath);
                }
            };
            grid.Controls.Add(names[i], 1, i + 1);
            grid.Controls.Add(paths[i], 2, i + 1);
            grid.Controls.Add(browse, 3, i + 1);
        }
        root.Controls.Add(grid);

        var opts = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 12, 0, 0), WrapContents = false };
        opts.Controls.Add(new Label { Text = "Hold time (seconds):", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
        hold = new NumericUpDown { Minimum = 0.2m, Maximum = 10m, DecimalPlaces = 1, Increment = 0.1m, Width = 60, Value = Math.Max(0.2m, Math.Min(10m, cfg.HoldMs / 1000m)) };
        opts.Controls.Add(hold);
        enabled = new CheckBox { Text = "Enabled", AutoSize = true, Checked = cfg.Enabled, Margin = new Padding(20, 5, 0, 0) };
        opts.Controls.Add(enabled);
        startup = new CheckBox { Text = "Start with Windows", AutoSize = true, Margin = new Padding(20, 5, 0, 0) };
        try { startup.Checked = Startup.IsEnabled(); } catch { }
        opts.Controls.Add(startup);
        root.Controls.Add(opts);

        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Right, Margin = new Padding(0, 14, 0, 0), Anchor = AnchorStyles.Right };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        var save = new Button { Text = "Save", AutoSize = true };
        save.Click += delegate { SaveAndClose(); };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(save);
        root.Controls.Add(buttons);

        AcceptButton = save;
        CancelButton = cancel;
        Controls.Add(root);
    }

    static Label Header(string text)
    {
        return new Label { Text = text, AutoSize = true, Font = new Font("Segoe UI Semibold", 9f), Margin = new Padding(0, 0, 0, 4) };
    }

    static readonly string[] DefaultNames = { "Desktop", "Documents", "Downloads", "Pictures", "Videos", "Home", "Empty" };
    string[] lastAuto = new string[Config.SlotCount];

    void SetPath(int i, string path)
    {
        paths[i].Text = path; // TextChanged updates the name
    }

    public static string FolderName(string path)
    {
        path = (path ?? "").Trim().Trim('"').TrimEnd('\\', '/');
        if (path.Length == 0) return "";
        string n = Path.GetFileName(path);
        return string.IsNullOrEmpty(n) ? path : n;
    }

    // The name follows the folder unless you typed your own name.
    void AutoName(int i)
    {
        string cur = names[i].Text.Trim();
        bool auto = cur.Length == 0 || cur == lastAuto[i] || Array.IndexOf(DefaultNames, cur) >= 0;
        string n = FolderName(paths[i].Text);
        if (auto) names[i].Text = n;
        lastAuto[i] = n;
    }

    void SaveAndClose()
    {
        for (int i = 0; i < Config.SlotCount; i++)
            cfg.Slots[i] = new Slot { Name = names[i].Text.Trim(), Path = paths[i].Text.Trim().Trim('"') };
        cfg.HoldMs = (int)(hold.Value * 1000);
        cfg.Enabled = enabled.Checked;
        try { cfg.Save(); }
        catch (Exception ex) { MessageBox.Show(this, "Could not save settings:\n" + ex.Message, "Folder Navigator"); return; }
        try { Startup.Set(startup.Checked); }
        catch (Exception ex) { MessageBox.Show(this, "Could not change the startup setting:\n" + ex.Message, "Folder Navigator"); }
        DialogResult = DialogResult.OK;
        Close();
    }
}

// ---------------------------------------------------------------- Win32

static class Native
{
    public const int WH_MOUSE_LL = 14;
    public const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202,
                     WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205;
    public const uint INPUT_MOUSE = 0, MOUSEEVENTF_RIGHTDOWN = 0x0008, MOUSEEVENTF_RIGHTUP = 0x0010;
    public const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80,
                     WS_EX_NOACTIVATE = 0x8000000, WS_EX_TOPMOST = 0x8;
    public const int ULW_ALPHA = 2, SW_HIDE = 0;
    public const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

    public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT { public uint type; public MOUSEINPUT mi; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc fn, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetTopWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr pid);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();

    public static void BringToFront(IntPtr h)
    {
        if (IsIconic(h)) ShowWindow(h, 9); // SW_RESTORE
        // Windows only lets the foreground app change focus, so borrow its input state briefly.
        uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
        uint me = GetCurrentThreadId();
        bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
        BringWindowToTop(h);
        SetForegroundWindow(h);
        if (attached) AttachThreadInput(me, fgThread, false);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr ShellExecute(IntPtr hwnd, string op, string file, string args, string dir, int show);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
}
