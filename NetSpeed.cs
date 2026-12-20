using System;
using System.Drawing;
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

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool UserExit;

    NetworkInterface[] nics = new NetworkInterface[0];
    long lastRx, lastTx;
    int tick, W;
    string down = "0 B/s", up = "0 B/s";
    Font font;
    Color bg, fg;
    System.Windows.Forms.Timer timer;
    ToolStripMenuItem startItem;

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

        bool light = false;
        try
        {
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
            light = v is int && (int)v == 1;
        }
        catch { }
        bg = light ? Color.FromArgb(243, 243, 243) : Color.FromArgb(32, 32, 32);
        fg = light ? Color.Black : Color.White;
        BackColor = bg;
        font = new Font("Segoe UI", 8.25f);

        startItem = new ToolStripMenuItem("Start with Windows");
        startItem.Checked = Registry.CurrentUser.OpenSubKey(RunKey).GetValue("NetSpeed") != null;
        startItem.Click += delegate { ToggleStartup(); };
        ToolStripMenuItem exit = new ToolStripMenuItem("Exit");
        exit.Click += delegate { UserExit = true; Close(); };
        ContextMenuStrip = new ContextMenuStrip();
        ContextMenuStrip.Items.Add(startItem);
        ContextMenuStrip.Items.Add(exit);

        RefreshNics();
        ReadTotals(out lastRx, out lastTx);

        timer = new System.Windows.Forms.Timer();
        timer.Interval = 1000;
        timer.Tick += OnTick;
        timer.Start();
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
        Embed();
    }

    // Make this window a child of the taskbar and place it left of the tray.
    void Embed()
    {
        IntPtr tray = FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) return;
        if (GetParent(Handle) != tray)
        {
            int st = GetWindowLong(Handle, -16);
            st = (st & ~unchecked((int)0x80000000)) | 0x40000000 | 0x10000000 | 0x04000000; // -POPUP +CHILD +VISIBLE +CLIPSIBLINGS
            SetWindowLong(Handle, -16, st);
            SetParent(Handle, tray);
        }
        DoLayout(tray);
    }

    void DoLayout(IntPtr tray)
    {
        IntPtr notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
        IntPtr rebar = FindWindowEx(tray, IntPtr.Zero, "ReBarWindow32", null);
        if (notify == IntPtr.Zero || rebar == IntPtr.Zero) return;

        RECT t, n, rb;
        GetWindowRect(tray, out t);
        GetWindowRect(notify, out n);
        GetWindowRect(rebar, out rb);

        int trayW = t.Right - t.Left, trayH = t.Bottom - t.Top;
        if (trayW < trayH) return; // vertical taskbar not supported

        int x = (n.Left - t.Left) - W;
        int rbLeft = rb.Left - t.Left;
        int newRbW = x - rbLeft;
        if (newRbW > 50 && (rb.Right - rb.Left) != newRbW)
            MoveWindow(rebar, rbLeft, rb.Top - t.Top, newRbW, rb.Bottom - rb.Top, true);

        RECT me;
        GetWindowRect(Handle, out me);
        if (me.Left != t.Left + x || me.Top != t.Top || me.Right - me.Left != W || me.Bottom - me.Top != trayH)
            SetWindowPos(Handle, IntPtr.Zero, x, 0, W, trayH, 0x4 | 0x10 | 0x40);
    }

    // Give the taskbar its space back when the user exits.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (UserExit)
        {
            try
            {
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                IntPtr notify = FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null);
                IntPtr rebar = FindWindowEx(tray, IntPtr.Zero, "ReBarWindow32", null);
                RECT t, n, rb;
                GetWindowRect(tray, out t);
                GetWindowRect(notify, out n);
                GetWindowRect(rebar, out rb);
                MoveWindow(rebar, rb.Left - t.Left, rb.Top - t.Top, n.Left - rb.Left, rb.Bottom - rb.Top, true);
            }
            catch { }
        }
        base.OnFormClosing(e);
    }

    void ToggleStartup()
    {
        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
        {
            if (startItem.Checked) { k.DeleteValue("NetSpeed", false); startItem.Checked = false; }
            else { k.SetValue("NetSpeed", "\"" + Application.ExecutablePath + "\""); startItem.Checked = true; }
        }
    }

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

        IntPtr tray = FindWindow("Shell_TrayWnd", null);
        if (tray != IntPtr.Zero)
        {
            if (GetParent(Handle) != tray) Embed();
            else DoLayout(tray);
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int half = Height / 2;
        TextFormatFlags f = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(e.Graphics, "\u2193 " + down, font, new Rectangle(0, 0, Width - 4, half), fg, f);
        TextRenderer.DrawText(e.Graphics, "\u2191 " + up, font, new Rectangle(0, half, Width - 4, half), fg, f);
    }

    static bool TaskbarReady()
    {
        IntPtr tray = FindWindow("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) return false;
        return FindWindowEx(tray, IntPtr.Zero, "TrayNotifyWnd", null) != IntPtr.Zero
            && FindWindowEx(tray, IntPtr.Zero, "ReBarWindow32", null) != IntPtr.Zero;
    }

    static void Log(string msg)
    {
        try
        {
            System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "netspeed.log"),
                DateTime.Now.ToString("s") + " " + msg + "\r\n");
        }
        catch { }
    }

    [STAThread]
    static void Main()
    {
        bool created;
        using (Mutex m = new Mutex(true, "NetSpeedMeterSingleInstance", out created))
        {
            if (!created) return;
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Log("UI error: " + e.Exception); };
            Log("started");
            // Keep going if Explorer (and the taskbar) restarts or starts late at login.
            while (!UserExit)
            {
                try
                {
                    while (!TaskbarReady()) Thread.Sleep(1000);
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
    }
}
