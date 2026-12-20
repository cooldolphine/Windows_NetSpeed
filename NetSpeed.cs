using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[StructLayout(LayoutKind.Sequential)]
struct RECT { public int Left, Top, Right, Bottom; }

class Meter : Form
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hgt, bool repaint);
    [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int idx, int val);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    static readonly string CfgFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "netspeed.txt");
    static readonly IntPtr HWND_TOP = IntPtr.Zero, HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);

    public static bool UserExit;
    static bool floating, hasFloatPos;
    static Point floatPos;
    static Color? customBg;

    NetworkInterface[] nics = new NetworkInterface[0];
    long lastRx, lastTx;
    int tick, W;
    string down = "0 B/s", up = "0 B/s";
    Font font;
    Color bg, fg;
    bool dragging;
    Point dragOffset;
    System.Windows.Forms.Timer timer;

    // ---------- settings ----------
    static void LoadCfg()
    {
        try
        {
            foreach (string line in File.ReadAllLines(CfgFile))
            {
                int i = line.IndexOf('=');
                if (i < 0) continue;
                string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                string[] p = v.Split(',');
                if (k == "float") floating = (v == "1");
                else if (k == "pos") { floatPos = new Point(int.Parse(p[0]), int.Parse(p[1])); hasFloatPos = true; }
                else if (k == "bg") customBg = Color.FromArgb(int.Parse(p[0]), int.Parse(p[1]), int.Parse(p[2]));
            }
        }
        catch { }
    }

    static void SaveCfg()
    {
        try
        {
            string s = "float=" + (floating ? "1" : "0") + "\r\n";
            if (hasFloatPos) s += "pos=" + floatPos.X + "," + floatPos.Y + "\r\n";
            if (customBg.HasValue) s += "bg=" + customBg.Value.R + "," + customBg.Value.G + "," + customBg.Value.B + "\r\n";
            File.WriteAllText(CfgFile, s);
        }
        catch { }
    }

    // ---------- setup ----------
    Meter()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000);
        DoubleBuffered = true;

        float scale;
        using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;
        W = (int)(92 * scale);
        Size = new Size(W, (int)(40 * scale));
        font = new Font("Segoe UI", 8.25f);
        ApplyColors();

        ToolStripMenuItem floatItem = new ToolStripMenuItem("Float above taskbar");
        floatItem.Checked = floating;
        floatItem.Click += delegate { floating = !floating; SaveCfg(); RestartApp(); };
        ToolStripMenuItem colorItem = new ToolStripMenuItem("Background color...");
        colorItem.Click += delegate { PickColor(); };
        ToolStripMenuItem resetItem = new ToolStripMenuItem("Reset color");
        resetItem.Click += delegate { customBg = null; SaveCfg(); ApplyColors(); };
        ToolStripMenuItem exit = new ToolStripMenuItem("Exit");
        exit.Click += delegate { UserExit = true; Close(); };
        ContextMenuStrip = new ContextMenuStrip();
        ContextMenuStrip.Items.Add(floatItem);
        ContextMenuStrip.Items.Add(colorItem);
        ContextMenuStrip.Items.Add(resetItem);
        ContextMenuStrip.Items.Add(exit);

        RefreshNics();
        ReadTotals(out lastRx, out lastTx);

        timer = new System.Windows.Forms.Timer();
        timer.Interval = 1000;
        timer.Tick += OnTick;
        timer.Start();
    }

    void ApplyColors()
    {
        if (customBg.HasValue) bg = customBg.Value;
        else
        {
            bool light = false;
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
                light = v is int && (int)v == 1;
            }
            catch { }
            bg = light ? Color.FromArgb(243, 243, 243) : Color.FromArgb(32, 32, 32);
        }
        double luma = 0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B;
        fg = luma > 140 ? Color.Black : Color.White;
        BackColor = bg;
        Invalidate();
    }

    void PickColor()
    {
        using (ColorDialog d = new ColorDialog())
        {
            d.Color = bg;
            d.FullOpen = true;
            if (d.ShowDialog() == DialogResult.OK) { customBg = d.Color; SaveCfg(); ApplyColors(); }
        }
    }

    void RestartApp()
    {
        UserExit = true; // stops the keep-alive loop; the new process takes over
        try { Process.Start(Application.ExecutablePath, "restart"); } catch { }
        Close();
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= 0x08000000; // NOACTIVATE
            return cp;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        UpdatePlacement();
    }

    // ---------- placement ----------
    void UpdatePlacement()
    {
        IntPtr tray = FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) return;
        if (floating) { PlaceFloating(tray); return; }
        if (GetParent(Handle) != tray) Embed(tray);
        else DoLayout(tray);
    }

    static bool NotifyRect(IntPtr tray, out RECT n)
    {
        n = new RECT();
        IntPtr notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
        if (notify == IntPtr.Zero) return false;
        GetWindowRect(notify, out n);
        return (n.Right - n.Left) >= 10;
    }

    // Make this window a child of the taskbar (Windows 10 and 11).
    void Embed(IntPtr tray)
    {
        RECT n;
        if (!NotifyRect(tray, out n)) { PlaceFloating(tray); return; } // can't embed: float instead
        SetWindowPos(Handle, HWND_NOTOPMOST, 0, 0, 0, 0, 0x13);
        int st = GetWindowLong(Handle, -16);
        st = (st & ~unchecked((int)0x80000000)) | 0x40000000 | 0x10000000 | 0x04000000; // -POPUP +CHILD +VISIBLE +CLIPSIBLINGS
        SetWindowLong(Handle, -16, st);
        SetParent(Handle, tray);
        DoLayout(tray);
    }

    void DoLayout(IntPtr tray)
    {
        RECT t, n;
        if (!NotifyRect(tray, out n)) return;
        GetWindowRect(tray, out t);
        int trayW = t.Right - t.Left, trayH = t.Bottom - t.Top;
        if (trayW < trayH) return; // vertical taskbar not supported

        int x = (n.Left - t.Left) - W;
        if (x < 0) return;

        // Windows 10 only: shrink the app-icon area so icons don't run under the meter.
        IntPtr rebar = FindWindowEx(tray, IntPtr.Zero, "ReBarWindow32", null);
        bool win10 = rebar != IntPtr.Zero;
        if (win10)
        {
            RECT rb;
            GetWindowRect(rebar, out rb);
            int rbLeft = rb.Left - t.Left;
            int newRbW = x - rbLeft;
            if (newRbW > 50 && (rb.Right - rb.Left) != newRbW)
                MoveWindow(rebar, rbLeft, rb.Top - t.Top, newRbW, rb.Bottom - rb.Top, true);
        }

        RECT me;
        GetWindowRect(Handle, out me);
        bool moved = me.Left != t.Left + x || me.Top != t.Top || me.Right - me.Left != W || me.Bottom - me.Top != trayH;
        // On Windows 11 the taskbar is XAML-drawn, so also keep re-asserting our z-order.
        if (moved || !win10)
            SetWindowPos(Handle, HWND_TOP, x, 0, W, trayH, 0x10 | 0x40);
    }

    void PlaceFloating(IntPtr tray)
    {
        if (dragging) return;
        RECT t, n;
        GetWindowRect(tray, out t);
        int trayW = t.Right - t.Left, trayH = t.Bottom - t.Top;
        int h = trayW >= trayH ? trayH : Height;
        int x, y;
        if (hasFloatPos) { x = floatPos.X; y = floatPos.Y; }
        else
        {
            x = NotifyRect(tray, out n) ? n.Left - W : t.Right - W - 300;
            y = trayW >= trayH ? t.Top : t.Bottom - h;
        }
        SetWindowPos(Handle, HWND_TOPMOST, x, y, W, h, 0x10 | 0x40);
    }

    // Give the Windows 10 taskbar its full width back when the user exits.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (UserExit)
        {
            try
            {
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                IntPtr rebar = FindWindowEx(tray, IntPtr.Zero, "ReBarWindow32", null);
                RECT t, n, rb;
                if (rebar != IntPtr.Zero && NotifyRect(tray, out n))
                {
                    GetWindowRect(tray, out t);
                    GetWindowRect(rebar, out rb);
                    MoveWindow(rebar, rb.Left - t.Left, rb.Top - t.Top, n.Left - rb.Left, rb.Bottom - rb.Top, true);
                }
            }
            catch { }
        }
        base.OnFormClosing(e);
    }

    // ---------- dragging (floating mode only) ----------
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && GetParent(Handle) == IntPtr.Zero) { dragging = true; dragOffset = e.Location; }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging) Location = new Point(Location.X + e.X - dragOffset.X, Location.Y + e.Y - dragOffset.Y);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging)
        {
            dragging = false;
            floatPos = Location;
            hasFloatPos = true;
            SaveCfg();
        }
        base.OnMouseUp(e);
    }

    // ---------- speed ----------
    void RefreshNics()
    {
        try { nics = NetworkInterface.GetAllNetworkInterfaces(); } catch { }
    }

    void ReadTotals(out long rx, out long tx)
    {
        rx = 0; tx = 0;
        foreach (NetworkInterface n in nics)
        {
            try
            {
                if (n.OperationalStatus != OperationalStatus.Up) continue;
                if (n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                IPv4InterfaceStatistics s = n.GetIPv4Statistics();
                rx += s.BytesReceived;
                tx += s.BytesSent;
            }
            catch { }
        }
    }

    static string Fmt(double b)
    {
        if (b >= 1048576) return (b / 1048576).ToString("0.00") + " MB/s";
        if (b >= 1024) return (b / 1024).ToString("0.0") + " KB/s";
        return b.ToString("0") + " B/s";
    }

    void OnTick(object s, EventArgs e)
    {
        if (++tick % 10 == 0) RefreshNics();
        long rx, tx;
        ReadTotals(out rx, out tx);
        long dr = rx - lastRx, dt = tx - lastTx;
        if (dr < 0) dr = 0;
        if (dt < 0) dt = 0;
        lastRx = rx; lastTx = tx;
        down = Fmt(dr);
        up = Fmt(dt);
        UpdatePlacement();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int half = Height / 2;
        TextFormatFlags f = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(e.Graphics, "\u2193 " + down, font, new Rectangle(0, 0, Width - 4, half), fg, f);
        TextRenderer.DrawText(e.Graphics, "\u2191 " + up, font, new Rectangle(0, half, Width - 4, half), fg, f);
    }

    // ---------- startup ----------
    static bool TaskbarReady(int waited)
    {
        IntPtr tray = FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) return false;
        if (FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null) != IntPtr.Zero) return true;
        return waited >= 15; // give up waiting and use floating mode
    }

    static void Log(string msg)
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "netspeed.log"), DateTime.Now.ToString("s") + " " + msg + "\r\n");
        }
        catch { }
    }

    [STAThread]
    static void Main(string[] args)
    {
        bool restarted = args.Length > 0 && args[0] == "restart";
        Mutex m = new Mutex(false, "NetSpeedMeterSingleInstance");
        bool got = false;
        try { got = m.WaitOne(restarted ? 8000 : 0); }
        catch (AbandonedMutexException) { got = true; }
        if (!got) return;

        try
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Log("UI error: " + e.Exception); };
            LoadCfg();
            Log("started, float=" + floating);
            // Keep going if Explorer (and the taskbar) restarts or starts late at login.
            while (!UserExit)
            {
                try
                {
                    int waited = 0;
                    while (!TaskbarReady(waited)) { Thread.Sleep(1000); waited++; }
                    Thread.Sleep(2000); // let the taskbar settle after login
                    Log("taskbar ready, showing meter");
                    Application.Run(new Meter());
                    Log("meter closed, userExit=" + UserExit);
                }
                catch (Exception ex)
                {
                    Log("error: " + ex);
                    Thread.Sleep(2000);
                }
            }
        }
        finally
        {
            try { m.ReleaseMutex(); } catch { }
        }
    }
}
