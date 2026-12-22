using System.Collections.Concurrent;

namespace LiveMeter;

/// <summary>One finished (or interrupted) battle found on disk, summarised for the Battles tab.</summary>
sealed class BattleInfo
{
    public string Path = "", Folder = "", Feed, Name = "", Top = "", Team = "", Enemy = "";
    public long? Score;
    public DateTime Started;
    public bool Settled;
    public double Length, Damage, Dps;
}

sealed partial class MainForm : Form, IBackdrop
{
    Bitmap backdrop;
    public Bitmap Image => backdrop;
    readonly Engine engine = new();
    readonly Engine earlyHud = new();
    Tail earlyEvents, earlyClock, earlyConfig, earlyState, earlyLiveInput;
    string earlyCapturePath = "";
    readonly Hero hero = new();
    readonly Segment tabs = new("Damage", "Buff uptime", "Clone Live Inv", "Battles", "Report", "CTL", "Loadout");
    readonly Pill reset = new("Reset"), folder = new("Logs folder…"), pin = new("Pin on top"), overlayBtn = new("Buff Overlay"), overlayV2Btn = new("Overlay V2"), backToLive = new("Back to live");
    readonly Field filter = new("Filter by buff or character");
    readonly Pill allBuffs = new("All holders and system buffs") { Toggle = true };
    readonly Table damage, buffs, skills, battles;
    readonly ReportView report = new();
    readonly CtlTab ctl = new();
    readonly GlassControl footer = new GlassControl { Height = 28 };
    readonly UiPulse timer; // frequent ingestion; main tables remain throttled separately
    readonly string settingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LiveMeter", "livemeter-folder.txt");
    string logsRoot = "", feedPath = "", footerText = "", latestCapturePath = "";
    string lastGuiFooter = "";
    Tail feed, state, clock, animationEvents, hitConfig, liveInput;
    long lastScan, lastRows, lastRowAt, lastPaint;
    Table[] views; bool customSize; string lastHero = "", lastBig = "";

    // Battles tab: every earlier battle on disk, summarised in the background; opening one shows it in the other tabs
    List<(string path, DateTime created, long length)> feeds = new();
    readonly ConcurrentDictionary<string, BattleInfo> summaries = new();
    readonly HashSet<string> queued = new();
    List<BattleInfo> battleItems = new();
    ReportData currentReport;
    Engine viewing; string viewingName = "", viewingPath = ""; bool loadingView; int autoOpen = -1;

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr region, uint flags);
    int paintFreeze;
    void FreezePaint(bool on)
    {
        if(!IsHandleCreated)return;
        if(on){if(paintFreeze++==0)SendMessage(Handle,0x000B,IntPtr.Zero,IntPtr.Zero);return;}   // WM_SETREDRAW off
        if(paintFreeze==0||--paintFreeze>0)return;
        SendMessage(Handle,0x000B,(IntPtr)1,IntPtr.Zero);
        // A full repaint takes several screen refreshes, and Windows shows each control as soon as it is done,
        // so the new page used to appear in pieces over the old one. Draw the whole window offscreen and put it
        // on screen with a single copy; the controls then repaint the same pixels in their own time.
        var size=ClientSize;
        if(size.Width>0&&size.Height>0){
            using var frame=new Bitmap(size.Width,size.Height);
            DrawToBitmap(frame,new Rectangle(Point.Empty,size));
            // The copy must cover the child controls too, so WS_CLIPCHILDREN is lifted while the DC is made.
            long style=GetWindowLongPtr(Handle,-16).ToInt64();
            SetWindowLongPtr(Handle,-16,(IntPtr)(style&~0x02000000L));
            IntPtr dc=GetDCEx(Handle,IntPtr.Zero,0x0002);   // DCX_CACHE
            SetWindowLongPtr(Handle,-16,(IntPtr)style);
            if(dc!=IntPtr.Zero)try{
                IntPtr memory=CreateCompatibleDC(dc),bits=frame.GetHbitmap(),old=SelectObject(memory,bits);
                BitBlt(dc,0,0,size.Width,size.Height,memory,0,0,0x00CC0020);   // SRCCOPY: one copy
                SelectObject(memory,old);DeleteObject(bits);DeleteDC(memory);
            }finally{ReleaseDC(Handle,dc);}
        }
        RedrawWindow(Handle,IntPtr.Zero,IntPtr.Zero,0x0001|0x0080);   // RDW_INVALIDATE | RDW_ALLCHILDREN
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetDCEx(IntPtr h,IntPtr clip,uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h,int n);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h,int n,IntPtr v);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr o);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d,int x,int y,int w,int h,IntPtr s,int sx,int sy,uint rop);
    public MainForm(string[] args)
    {
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        timer=new UiPulse(this,2);
        Text = "Live damage meter"; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Font(9.5f);
        AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true; // sizes are scaled by hand, per monitor
        ClientSize = new Size(1440, 1000); UpdateMinimumSize();
        Load += (_, _) => { UpdateGuiFit(); MinimumSize = Size.Empty; UpdateMinimumSize(); if (customSize) return; float k = GuiScale.Dpi(DeviceDpi) / 96f; var wa = Screen.FromControl(this).WorkingArea; ClientSize = new Size(Math.Min((int)(1440 * k), wa.Width), Math.Min((int)(1000 * k), wa.Height)); UpdateMinimumSize(); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        FormClosed += (_, _) => Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        ResizeEnd += (_, _) => ApplyGuiFit(); // dragged to a monitor of another size

        damage = new Table(new Col("CHARACTER", 0, true), new Col("DAMAGE", 96, priority: 6), new Col("SHARE", 64, priority: 5),
            new Col("DPS", 84, priority: 9, emphasis: true), new Col("DPS 10 S", 84, priority: 8), new Col("CRIT", 62, priority: 4),
            new Col("HITS", 62, priority: 3), new Col("DAZE", 70, priority: 2), new Col("ANOMALY", 78, priority: 1)) { Empty = "Waiting for the first hit" };
        buffs = new Table(new Col("BUFF", 0, true), new Col("HOLDER", 120, true, priority: 1), new Col("UPTIME", 80, priority: 9, emphasis: true),
            new Col("ACTIVE", 62, priority: 5), new Col("APPLIED", 74, priority: 4), new Col("SECONDS", 78, priority: 3)) { Empty = "No buffs yet", BoldFirst = false };
        skills = new Table(new Col("SKILL", 0, true), new Col("CHARACTER", 120, true, priority: 4), new Col("DAMAGE", 96, priority: 9, emphasis: true),
            new Col("TEAM SHARE", 64, priority: 5), new Col("HITS", 62, priority: 3)) { Empty = "No skills yet", BoldFirst = false };
        battles = new Table(new Col("BATTLE", 0, true), new Col("STARTED", 124, true, priority: 4), new Col("TEAM", 230, true, priority: 8),
            new Col("ENEMY", 200, true, priority: 7), new Col("LENGTH", 62, priority: 3), new Col("DAMAGE", 88, priority: 5), new Col("SCORE", 80, priority: 6), new Col("TEAM DPS", 92, priority: 9, emphasis: true))
            { Empty = "No earlier battles found yet", BoldFirst = true, Clickable = true };
        views = new[] { damage, buffs, skills, battles };

        foreach (Control c in new Control[] { hero, tabs, reset, folder, pin, overlayBtn, overlayV2Btn, backToLive, filter, allBuffs, damage, buffs, skills, battles, report, ctl, footer }) { c.BackColor = Theme.Bg; Controls.Add(c); }
        InitializeGui();
        footer.Content = PaintFooter;
        tabs.SelectedChanged += (_, _) => {
            // Each control used to repaint on its own while the page was swapped, so one frame showed the new
            // title over half of the old page. Hold drawing until the new page is laid out, then paint it once.
            FreezePaint(true);
            try{
                if(previousView==AppView.Report && View!=AppView.Report)ClearHistoricalView();
                previousView=View;navigation.Selected=Array.IndexOf(NavigationViews,View);OpenLatestReport();LayoutAll();Refresh2();
            }finally{FreezePaint(false);}
        };
        reset.Click += (_, _) => { engine.Reset();Refresh2(); };
        folder.Click += (_, _) => PickFolder();
        pin.Click += (_, _) => {TopMost = !TopMost;pin.Checked=View!=AppView.Report&&TopMost;pin.Invalidate();}; // no lit state: it could fall out of step with the window
        overlayBtn.Click += (_, _) => ToggleOverlay();
        overlayV2Btn.Click += (_, _) => ToggleOverlayV2();
        FormClosed += (_, _) => { timer.Dispose(); overlay?.Close(); overlayV2?.Dispose(); };
        backToLive.Click += (_, _) => { ClearHistoricalView(); if (View == AppView.Report) tabs.Selected = 0; LayoutAll(); Refresh2(); };
        allBuffs.Click += (_, _) => Refresh2();
        filter.Box.TextChanged += (_, _) => Refresh2();
        battles.RowClicked += i => { if (battles.TagAt(i) is BattleInfo b) { selectedBattle=b;OpenBattle(b); } };
        battles.RowDragData = tag => {
            if(tag is not BattleInfo b || !Directory.Exists(b.Folder))return null;
            selectedBattle=b;
            var data=new DataObject();
            // A real directory FileDrop lets browsers enumerate the battle's files like Explorer.
            // Copy-only: dropping onto another app must never move or remove the source logs.
            data.SetFileDropList(new System.Collections.Specialized.StringCollection { Path.GetFullPath(b.Folder) });
            return data;
        };

        logsRoot = Find();
        Resize += (_, _) => { Rebuild(); LayoutAll(); };
        HandleCreated += (_, _) => Theme.Chrome(Handle);
        Shown += (_, _) => ActiveControl = null; // nothing should look focused on launch
        Rebuild();
        LayoutAll();
        timer.Tick += (_, _) => Tick(); timer.Start();
        Screenshot(args);
    }

    // Developer aid: LiveMeter.exe --tab 4 --shot out.png [--size 980x600] [--open 0] renders the window to a file and exits.
    void Screenshot(string[] args)
    {
        int Arg(string name) => Array.IndexOf(args, name);
        if(Arg("--damage-details")>=0)showDamageDetails=true;
        if(Arg("--empty")>=0){logsRoot="";feedPath="";engine.Reset();}
        int t = Arg("--tab"); if (t >= 0 && t + 1 < args.Length && int.TryParse(args[t + 1], out var tab)) tabs.Selected = Math.Clamp(tab, 0, NavigationViews.Length - 1);
        int gf = Arg("--gui-fit"); if (gf >= 0 && gf + 1 < args.Length) GuiScale.Override = float.Parse(args[gf + 1], System.Globalization.CultureInfo.InvariantCulture);
        int sz = Arg("--size"); if (sz >= 0 && sz + 1 < args.Length) { customSize = true; var p = args[sz + 1].Split('x'); ClientSize = new Size(int.Parse(p[0]), int.Parse(p[1])); }
        int op = Arg("--open"); if (op >= 0 && op + 1 < args.Length && int.TryParse(args[op + 1], out var which)) autoOpen = which;
        int cs = Arg("--ctl"); if (cs >= 0 && cs + 1 < args.Length) { var pp = args[cs + 1].Split(','); tabs.Selected = (int)AppView.Ctl; Shown += (_, _) => { ctl.ShowPage(int.Parse(pp[0])); if (pp.Length > 1) ctl.DevMode(int.Parse(pp[1])); }; }
        int ck = Arg("--clicktest"); if (ck >= 0 && ck + 1 < args.Length)
        {
            var outp = args[ck + 1]; int count = 0; reset.Click += (_, _) => count++;
            Shown += (_, _) =>
            {
                var t = new System.Windows.Forms.Timer { Interval = 1500 };
                t.Tick += (_, _) =>
                {
                    t.Stop(); var en = typeof(Control).GetMethod("OnMouseEnter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!; en.Invoke(reset, new object[] { EventArgs.Empty });
                    SendMessage(reset.Handle, 0x0201, IntPtr.Zero, (IntPtr)((5 << 16) | 5)); SendMessage(reset.Handle, 0x0202, IntPtr.Zero, (IntPtr)((5 << 16) | 5));
                    File.WriteAllText(outp, $"one click raised Click {count} time(s)"); Close();
                };
                t.Start();
            };
        }
        int cn = Arg("--ctlscan"); if (cn >= 0 && cn + 1 < args.Length) { tabs.Selected = (int)AppView.Ctl; var img = args[cn + 1]; Shown += (_, _) => ctl.DevScan(img); }
        int cp = Arg("--ctlpopup"); if (cp >= 0 && cp + 1 < args.Length) { tabs.Selected = (int)AppView.Ctl; var pth = args[cp + 1]; Shown += (_, _) => ctl.DevPopup(pth); return; }
        int sc = Arg("--scroll"); if (sc >= 0 && sc + 1 < args.Length && float.TryParse(args[sc + 1], out var scrollTo)) report.InitialScroll = scrollTo;
        int hv = Arg("--hover"); PointF? hoverAt = null; if (hv >= 0 && hv + 1 < args.Length) { var hp = args[hv + 1].Split(','); hoverAt = new PointF(float.Parse(hp[0]), float.Parse(hp[1])); }
        int ov = Arg("--overlay");
        if (ov >= 0 && ov + 1 < args.Length)
        {
            var opath = args[ov + 1]; ToggleOverlay();
            var t2 = new System.Windows.Forms.Timer { Interval = autoOpen >= 0 ? 9000 : 4000 };
            t2.Tick += (_, _) => { t2.Stop(); var preview=overlay.Preview;using var b = new Bitmap(preview.Width, preview.Height); preview.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); b.Save(opath); Close(); };
            t2.Start();
            return;
        }
        int sh = Arg("--shot"); if (sh < 0 || sh + 1 >= args.Length) return;
        var path = args[sh + 1];
        int dl = Arg("--delay"); var once = new System.Windows.Forms.Timer { Interval = dl >= 0 && dl + 1 < args.Length ? int.Parse(args[dl + 1]) : autoOpen >= 0 ? 7500 : 3500 };
        once.Tick += (_, _) =>
        {
            once.Stop();
            if (hoverAt is PointF at) report.DevHover(at.X, at.Y);
            using var bmp = new Bitmap(Width, Height);
            DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
            bmp.Save(path); Close();
        };
        once.Start();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        var oldSize = Size; float oldFit = GuiScale.Fit;
        base.OnDpiChanged(e);
        UpdateGuiFit(Screen.FromRectangle(e.SuggestedRectangle).WorkingArea); UpdateMinimumSize();
        // Windows Forms keeps the same pixel size when sizes are scaled by hand, so scale it by the DPI (and fit) ratio here
        double ratio = (double)e.DeviceDpiNew / e.DeviceDpiOld * GuiScale.Fit / oldFit;
        Bounds = new Rectangle(e.SuggestedRectangle.Location, new Size((int)(oldSize.Width * ratio), (int)(oldSize.Height * ratio)));
        Rebuild(); LayoutAll(); Invalidate(true);
    }

    bool UpdateGuiFit(Rectangle? area = null) => GuiScale.Update(DeviceDpi, area ?? Screen.FromControl(this).WorkingArea, GuiMinimumClient);
    void OnDisplaySettingsChanged(object sender, EventArgs e) { if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(ApplyGuiFit)); }
    /// <summary>The screen this window is on changed size: shrink or grow the whole app to match.</summary>
    void ApplyGuiFit()
    {
        float oldFit = GuiScale.Fit;
        if (!UpdateGuiFit()) return;
        var wa = Screen.FromControl(this).WorkingArea; double ratio = GuiScale.Fit / oldFit;
        MinimumSize = Size.Empty;
        if (WindowState == FormWindowState.Normal)
        {
            var size = new Size(Math.Min(wa.Width, (int)(Width * ratio)), Math.Min(wa.Height, (int)(Height * ratio)));
            Bounds = new Rectangle(Math.Clamp(Left, wa.Left, Math.Max(wa.Left, wa.Right - size.Width)), Math.Clamp(Top, wa.Top, Math.Max(wa.Top, wa.Bottom - size.Height)), size.Width, size.Height);
        }
        else MaximizedBounds = wa;
        UpdateMinimumSize(); Rebuild(); LayoutAll(); foreach (Control c in Controls) c.PerformLayout(); Invalidate(true);
    }

    readonly OverlayPreferences overlayPreferences=OverlayPreferences.Load();
    BuffOverlay overlay;
    OverlayV2 overlayV2;
    void ToggleOverlayV2()
    {
        if (overlayV2 != null) { overlayV2.Dispose(); return; }
        // Always follows live combat, even when the main app is browsing an older report.
        overlayV2 = new OverlayV2(() => feedPath==latestCapturePath ? engine : earlyHud, Screen.FromControl(this).Bounds,overlayPreferences);
        overlayV2.Closed += () => { overlayV2 = null; overlayV2Btn.Checked = false; overlayV2Btn.Invalidate(); RefreshOverlaySwitches(); };
        overlayV2Btn.Checked = true; overlayV2Btn.Invalidate(); overlayV2.Show();
    }
    // Closing an overlay from its own × leaves the sidebar switch stale until the next layout.
    void RefreshOverlaySwitches(){if(IsHandleCreated&&!IsDisposed&&!Disposing)BeginInvoke(new Action(LayoutAll));}
    void ToggleOverlay()
    {
        if (overlay != null) { overlay.Close(); return; }
        var wa = Screen.FromControl(this).WorkingArea;
        overlay = new BuffOverlay(() => engine,wa,overlayPreferences);
        overlay.Closed2 += () => { overlay = null; RefreshOverlaySwitches(); };
        overlay.Show();
    }

    void Rebuild()
    {
        if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
        if (backdrop != null && backdrop.Width == Math.Max(2, ClientSize.Width / 2) && backdrop.Height == Math.Max(2, ClientSize.Height / 2)) return;
        var old = backdrop; backdrop = Theme.MakeBackdrop(ClientSize.Width, ClientSize.Height); old?.Dispose();
        Invalidate(true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        GuiRaster.WithSurface(e.Graphics,this,GuiTheme.Bg,PaintGuiBackground);
    }

    void LayoutReport()
    {
        float s = GuiScale.Dpi(DeviceDpi) / 96f; int pad = (int)(20 * s), w = ClientSize.Width - pad * 2, y = pad;
        bool onCtl = View == AppView.Ctl; // the CTL tab is not about a fight, so it gets the room the headline would take
        hero.Visible = !onCtl;
        if (!onCtl) { hero.SetBounds(pad, y, w, (int)(104 * s)); y += hero.Height + (int)(14 * s); }
        tabs.SetBounds(pad, y, tabs.TotalWidth, (int)(36 * s));
        int x = ClientSize.Width - pad, h = (int)(30 * s), top = y + (int)(3 * s);
        var buttons = viewing != null || loadingView ? new[] { overlayV2Btn, overlayBtn, pin, folder, reset, backToLive } : new[] { overlayV2Btn, overlayBtn, pin, folder, reset };
        foreach (var b in buttons) { var sz = b.GetPreferredSize(Size.Empty); x -= sz.Width; b.SetBounds(x, top, sz.Width, h); x -= (int)(8 * s); }
        // keep the toolbar buttons clear of the tabs on a narrow window
        int legacyTabsWidth=(int)(new[]{"Damage","Buff uptime","Skills","Damage taken","Battles","Report","CTL"}.Sum(t=>TextRenderer.MeasureText(t,Theme.Font(10,FontStyle.Regular,GuiScale.Dpi(DeviceDpi)),new Size(int.MaxValue,1000),TextFormatFlags.NoPadding).Width+32*s)+8*s);
        bool room = x > pad+legacyTabsWidth;
        overlayV2Btn.Visible = overlayBtn.Visible = pin.Visible = folder.Visible = reset.Visible = true;
        backToLive.Visible = viewing != null || loadingView;
        y += tabs.Height + (int)(10 * s);
        if (!room)
        {
            x = pad;
            foreach (var b in buttons)
            {
                var sz = b.GetPreferredSize(Size.Empty);
                if (x > pad && x + sz.Width > ClientSize.Width - pad) { x = pad; y += h + (int)(8 * s); }
                b.SetBounds(x, y, sz.Width, h); x += sz.Width + (int)(8 * s);
            }
            y += h + (int)(10 * s);
        }
        bool onBuffs = View == AppView.Buffs;
        filter.Visible = allBuffs.Visible = onBuffs;
        if (onBuffs)
        {
            int ah = (int)(30 * s), aw = allBuffs.GetPreferredSize(Size.Empty).Width;
            allBuffs.SetBounds(pad + w - aw, y, aw, ah);
            filter.SetBounds(pad, y, Math.Max(120, w - aw - (int)(8 * s)), (int)(32 * s));
            y += (int)(42 * s);
        }
        int fh = (int)(28 * s);
        footer.SetBounds(pad, ClientSize.Height - pad / 2 - fh, w, fh);
        for (int i = 0; i < views.Length; i++)
        {
            views[i].Visible = i == tabs.Selected;
            views[i].SetBounds(pad, y, w, Math.Max(40, footer.Top - y - (int)(6 * s)));
        }
        report.Visible = View == AppView.Report;
        report.SetBounds(pad, y, w, Math.Max(40, footer.Top - y - (int)(6 * s)));
        ctl.Visible = onCtl;
        ctl.SetBounds(pad, y, w, Math.Max(40, footer.Top - y - (int)(6 * s)));
        footer.Invalidate();
    }

    void PaintFooter(Graphics g)
    {
        {float s=GuiScale.Dpi(DeviceDpi)/96f;using var pen=new Pen(GuiTheme.Border,s);GuiLines.Draw(g,new[]{(0d,0d),((double)footer.Width/s,0d)},GuiTheme.Border);GuiTheme.PointText(g,"●  "+(feedPath.Length>0?"Connected":"Waiting for logs")+"    ·    "+footerText,11,GuiTheme.Dim,new(0,16*s),GuiScale.Dpi(DeviceDpi));GuiTheme.PointText(g,updateReady?(updateStatus==BackgroundUpdate.ReadyText?"Update downloaded":"Installer failed"):updateStatus.Length>0?updateStatus:viewing!=null?"Historical attempt":feedPath.Length>0?"":"Choose a log folder",11,GuiTheme.Dim,new(Math.Max(0,footer.Width-340*s),16*s),GuiScale.Dpi(DeviceDpi));return;}

    }

    string Find()
    {
        foreach (var file in new[] { settingsFile, Path.Combine(AppContext.BaseDirectory, "livemeter-folder.txt") })
        {
            try
            {
                if (!File.Exists(file)) continue;
                var p = File.ReadAllText(file).Trim();
                if (!Directory.Exists(p)) continue;
                SaveFolder(p); // migrate the previous per-EXE setting when needed
                return p;
            }
            catch { }
        }
        var dir = AppContext.BaseDirectory;
        for (int i = 0; i < 4 && dir != null; i++, dir = Path.GetDirectoryName(dir))
            if (Directory.Exists(Path.Combine(dir, "Combat Logs"))) { var p = Path.Combine(dir, "Combat Logs"); SaveFolder(p); return p; }
        return "";
    }

    void SaveFolder(string path)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(settingsFile)!); File.WriteAllText(settingsFile, path); } catch { }
    }

    void PickFolder()
    {
        using var d = new FolderBrowserDialog { Description = "Select the \"Combat Logs\" folder (next to kaysan.exe)" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        var p = Path.GetFileName(d.SelectedPath) == "Combat Logs" ? d.SelectedPath : Directory.Exists(Path.Combine(d.SelectedPath, "Combat Logs")) ? Path.Combine(d.SelectedPath, "Combat Logs") : d.SelectedPath;
        logsRoot = p; feedPath = ""; feeds.Clear(); summaries.Clear(); queued.Clear(); battleItems = new(); SaveFolder(p);
    }

    /// <summary>Every live feed under Combat Logs, including the hidden .diagnostics folder where a battle sits until the server settles it.</summary>
    List<(string path, DateTime created, long length)> Scan()
    {
        var list = new List<(string, DateTime, long)>();
        latestCapturePath = "";
        if (logsRoot.Length == 0 || !Directory.Exists(logsRoot)) return list;
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true, AttributesToSkip = 0 /* .diagnostics is a hidden folder */ };
            var legacy = Directory.EnumerateFiles(logsRoot, "damage-live-*.tsv", options).ToList();
            var legacyFolders = legacy.Select(Path.GetDirectoryName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // Prefer the compact legacy feed when both exist; counting both would duplicate hits.
            var allResults = Directory.EnumerateFiles(logsRoot, "damage-result-*.tsv", options).ToList();
            // HUD boundaries must see the new header-only capture, even while main stats
            // retain the preceding completed fight until a new damaging hit arrives.
            latestCapturePath = BattleFiles.LatestCapture(legacy.Concat(allResults));
            var result = allResults.Where(f => !legacyFolders.Contains(Path.GetDirectoryName(f)) && !IsLobby(f) && HasResultRows(f));
            foreach (var f in legacy.Concat(result))
            {
                var info = new FileInfo(f);
                list.Add((f, info.CreationTime, info.Length));
            }
        }
        catch { }
        return list;
    }

    static bool HasResultRows(string path)
    {
        // The logger creates header-only files for the next battle immediately after a return.
        // Keep showing the last battle until the new file actually contains a hit.
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            for (int i = 0; i < 8 && reader.ReadLine() is string line; i++)
                if (line.Length > 0 && line[0] != '#' && !line.StartsWith("sequence\t")) return true;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return false;
    }

    /// <summary>Every settled battle's combat-log.json: older battles have no live feed, but the report only needs this file.</summary>
    List<(string folder, DateTime created, long length)> ScanLogs()
    {
        var list = new List<(string, DateTime, long)>();
        if (logsRoot.Length == 0 || !Directory.Exists(logsRoot)) return list;
        try
        {
            foreach (var f in Directory.EnumerateFiles(logsRoot, "combat-log.json", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true, AttributesToSkip = 0 }))
            { var info = new FileInfo(f); list.Add((Path.GetDirectoryName(f)!, info.CreationTime, info.Length)); }
        }
        catch { }
        return list;
    }
    List<(string folder, DateTime created, long length)> logs = new();

    bool IsLobby(string path) => path.Contains(Path.DirectorySeparatorChar + "lobby" + Path.DirectorySeparatorChar);

    void Tick()
    {
        long ms = Environment.TickCount64;
        if (ms - lastScan > 500)
        {
            lastScan = ms;
            feeds = Scan(); logs = ScanLogs();
            var n = feeds.Count == 0 ? "" : feeds.OrderByDescending(f => f.created).First().path;
            if (n.Length > 0 && n != feedPath && (feedPath.Length == 0 || !File.Exists(feedPath) || File.GetCreationTimeUtc(n) > File.GetCreationTimeUtc(feedPath)))
            {
                feedPath = n; engine.Reset(newCapture: true); feed = new Tail(n);
                state = new Tail(Path.Combine(Path.GetDirectoryName(n)!, "state.tsv"));
                clock = new Tail(Path.Combine(Path.GetDirectoryName(n)!, "timescale.tsv"));
                animationEvents = new Tail(Path.Combine(Path.GetDirectoryName(n)!, "events.tsv"));
                hitConfig = new Tail(Path.Combine(Path.GetDirectoryName(n)!, "hits.tsv"));
                liveInput = new Tail(Path.Combine(Path.GetDirectoryName(n)!, "input-live.tsv"));
            }
            UpdateBattles();
        }
        if(latestCapturePath!=earlyCapturePath)
        {
            earlyCapturePath=latestCapturePath;earlyHud.Reset(newCapture:true);
            string dir=Path.GetDirectoryName(latestCapturePath) ?? "";
            earlyEvents=new Tail(Path.Combine(dir,"events.tsv"));earlyClock=new Tail(Path.Combine(dir,"timescale.tsv"));earlyConfig=new Tail(Path.Combine(dir,"hits.tsv"));earlyState=new Tail(Path.Combine(dir,"state.tsv"));earlyLiveInput=new Tail(Path.Combine(dir,"input-live.tsv"));
        }
        earlyHud.SetHudCaptureActive(BattleFiles.HudMatchesCapture(earlyCapturePath,latestCapturePath));
        if(feedPath!=latestCapturePath && earlyEvents!=null)
        {
            foreach(var line in earlyClock.Read())earlyHud.Clock(line);
            foreach(var line in earlyConfig.Read())earlyHud.HitConfig(line);
            foreach(var line in earlyEvents.Read())earlyHud.AnimationEvent(line);
            foreach(var line in earlyLiveInput.Read())earlyHud.State(line);
            foreach(var line in earlyState.Read())earlyHud.State(line);
        }
        engine.SetHudCaptureActive(BattleFiles.HudMatchesCapture(feedPath,latestCapturePath));
        if (feed != null)
        {
            foreach (var l in clock.Read()) engine.Clock(l);
            foreach (var l in hitConfig.Read()) engine.HitConfig(l);
            foreach (var l in animationEvents.Read()) engine.AnimationEvent(l);
            foreach (var l in liveInput.Read()) engine.State(l);
            foreach (var l in state.Read()) engine.State(l);
            foreach (var l in feed.Read()) engine.Feed(l);
        }
        if (engine.FeedRows != lastRows) { lastRows = engine.FeedRows; lastRowAt = ms; }
        if(ms-lastPaint>=100) { lastPaint=ms; Refresh2(); }
    }

    // ---- earlier battles ----

    void UpdateBattles()
    {
        // one entry per battle folder: its live feed when it has one, and its combat-log.json when it has been summarised
        var folders = new Dictionary<string, (string feed, DateTime created, long length)>();
        foreach (var (path, created, length) in feeds)
        {
            if (!BattleFiles.ListInHistory(path, feedPath) || IsLobby(path) || length < 400) continue; // A generated report makes even the latest feed a completed battle.
            folders[Path.GetDirectoryName(path)!] = (path, created, length);
        }
        foreach (var (folder, created, length) in logs)
        {
            folders[folder] = folders.TryGetValue(folder, out var have) ? (have.feed, have.created, length + have.length) : (null, created, length);
        }
        var items = new List<BattleInfo>();
        foreach (var (folder, (feedFile, created, length)) in folders)
        {
            var key = folder + "|" + length;
            if (summaries.TryGetValue(key, out var info)) { items.Add(info); continue; }
            if (!queued.Add(key)) continue;
            var fo = folder; var fe = feedFile; var c = created;
            Task.Run(() => { var s = Summarize(fo, fe, c); if (s != null) summaries[key] = s; });
        }
        battleItems = items.OrderByDescending(i => i.Started).ToList();
        if (autoOpen >= 0 && battleItems.Count > autoOpen) { var b = battleItems[autoOpen]; autoOpen = -1; OpenBattle(b); }
        OpenLatestReport();
    }

    void OpenLatestReport()
    {
        if (View != AppView.Report || loadingView || currentReport != null || viewingPath.Length > 0) return;
        var latest = battleItems.FirstOrDefault();
        if (latest != null) OpenBattle(latest);
        else report.Message = "No battle captures yet. Choose a logs folder or record a fight.";
    }

    /// <summary>Summarise one battle folder for the list: from its combat-log.json when it has one (so the numbers agree with its report), else from its live feed.</summary>
    static BattleInfo Summarize(string folder, string feedFile, DateTime created)
    {
        try
        {
            var leaf = Path.GetFileName(folder); leaf = char.ToUpper(leaf[0]) + leaf[1..];
            bool settled = !folder.Contains(".diagnostics");
            var info = new BattleInfo { Path = feedFile ?? folder, Folder = folder, Feed = feedFile, Settled = settled, Name = settled ? leaf : leaf + " (not settled)", Started = ReportData.ReadStart(folder) ?? created, Score = ReportData.ReadScore(folder) };
            ReportData rd = null;
            if (File.Exists(Path.Combine(folder, "combat-log.json"))) try { rd = ReportData.Load(folder, info.Name); } catch { }
            if (rd != null && rd.TotalDamage > 0)
            {
                info.Length = rd.Duration; info.Damage = rd.TotalDamage; info.Dps = rd.Dps; info.Score = rd.Score ?? info.Score;
                info.Team = string.Join(", ", rd.Members.Where(m => !m.Bangboo).Select(m => m.Name));
                info.Top = rd.Members.OrderByDescending(m => m.Damage).Select(m => m.Name).FirstOrDefault() ?? "";
                info.Enemy = EnemyNames.Resolve(folder,rd.Enemy); // older logs carry the raw code name
                return info;
            }
            if (feedFile == null) return null;
            var e = new Engine { Frozen = true };
            e.LoadClock(folder);
            e.LoadHealth(folder);
            var t = new Tail(feedFile);
            for (List<string> g; (g = t.Read()).Count > 0;) foreach (var l in g) e.Feed(l);
            if (e.FeedRows == 0) return null;
            var (_, fight, rows) = e.Damage();
            var team = rows.FirstOrDefault(r => r.Name == "Team");
            if (team == null || team.Damage <= 0) return null;
            var chars = rows.Where(r => r.Name != "Team" && !r.Name.StartsWith("Counter") && !r.Name.StartsWith("#") && !r.Name.StartsWith("Anomalies") && !r.Name.EndsWith("(Bangboo)")).OrderByDescending(r => r.Damage).Select(r => r.Name).ToList();
            info.Length = fight; info.Damage = team.Damage; info.Dps = team.Dps; info.Team = string.Join(", ", chars); info.Top = chars.FirstOrDefault() ?? "";
            var foe = e.Enemies.Values.Select(a => a.Name).FirstOrDefault(); if (foe != null) info.Enemy = EnemyNames.Resolve(folder,foe);
            return info;
        }
        catch { return null; }
    }

    static string When(DateTime t) => (t.Date == DateTime.Today ? "Today " : t.ToString("MMM d") + " ") + t.ToString("h:mm tt");

    int historyRequest;
    AppView previousView=AppView.Damage;
    void ClearHistoricalView()
    {
        historyRequest++;loadingView=false;viewing=null;viewingName=viewingPath="";
        report.SetData(null);currentReport=null;
    }
    void OpenBattle(BattleInfo info)
    {
        int request=++historyRequest;
        loadingView = true; viewingPath = info.Folder; viewingName = info.Name + " (" + When(info.Started) + ")";
        LayoutAll(); Refresh2();
        var folder = info.Folder; var feedFile = info.Feed;
        Task.Run(() =>
        {
            var e = new Engine { Frozen = true };
            e.LoadClock(folder);
            if (feedFile != null) { var t = new Tail(feedFile); for (List<string> g; (g = t.Read()).Count > 0;) foreach (var l in g) e.Feed(l); }
            var s = new Tail(Path.Combine(folder, "state.tsv")); for (List<string> g; (g = s.Read()).Count > 0;) foreach (var l in g) e.State(l);
            ReportData rd = null; try { rd = ReportData.Load(folder, info.Name); } catch { }
            BeginInvoke(() => { if (historyRequest!=request || viewingPath != folder) return; viewing = e; loadingView = false; currentReport = rd; report.SetData(rd); tabs.Selected = (int)(rd != null ? AppView.Report : AppView.Damage); LayoutAll(); Refresh2(); });
        });
    }

    static string N(double v) => v >= 1e6 ? (v / 1e6).ToString("0.00") + "M" : v >= 1e4 ? (v / 1e3).ToString("0.0") + "k" : v.ToString("N0");
    static string Clock(double s) => $"{(int)s / 60}:{(int)s % 60:00}";

    void Refresh2()
    {
        var eng = viewing ?? engine;
        var (now, fight, rows) = eng.Damage(recordedClockOnly:true);
        var team = rows.FirstOrDefault(r => r.Name == "Team");
        hero.Label = viewing != null ? "TEAM DPS  ·  " + viewingName.ToUpper() : loadingView ? "LOADING " + viewingName.ToUpper() : "TEAM DPS";
        hero.Big = fight > 0 ? N(team?.Dps ?? 0) : "—";
        hero.Stats = new[]
        {
            ("DAMAGE", N(team?.Damage ?? 0)), ("FIGHT", fight > 0 ? Clock(fight) : "0:00"),
            ("LAST 10 S", N(team?.RollDps ?? 0)), ("CRIT", $"{team?.CritPct ?? 0:0}%"),
        };
        // a settled battle with a report: use the report's own damage, length and DPS so every tab tells the same story
        var rep = viewing != null ? currentReport : null;
        if (rep != null)
        {
            hero.Big = N(rep.Dps);
            hero.Stats = new[] { ("DAMAGE", N(rep.TotalDamage)), ("FIGHT", Clock(rep.Duration)), ("SCORE", rep.Score is long sc ? sc.ToString("N0") : "-"), ("CRIT", $"{rep.CritPct:0}%") };
        }
        var stats = string.Join('|', hero.Stats.Select(s => s.value)) + hero.Label;
        if (stats != lastHero || hero.Big != lastBig) { lastHero = stats; lastBig = hero.Big; hero.Invalidate(); }

        footerText = loadingView ? "Loading " + viewingName + "…" :
            viewing != null ? $"Viewing {viewingName}  ·  {(currentReport?.Hits.Count ?? (int)eng.FeedRows):N0} hits  ·  {(currentReport?.Buffs.Count ?? (int)eng.StateRows):N0} buffs" :
            logsRoot.Length == 0 ? "Pick the Combat Logs folder next to kaysan.exe with “Logs folder…”" :
            feedPath.Length == 0 ? "Watching for a battle. Start one with the new zzzanalpromax.dll." :
            $"{Path.GetFileName(Path.GetDirectoryName(feedPath))}  ·  {engine.FeedRows:N0} hits  ·  {engine.StateRows:N0} buff events";
        var footerState=$"{feedPath.Length>0}|{viewing!=null}|{footerText}";
        if(lastGuiFooter!=footerState){lastGuiFooter=footerState;footer.Invalidate();}
        var summaryValues=new[]{("TOTAL DAMAGE",GuiNumber(rep?.TotalDamage ?? team?.Damage ?? 0)),("TEAM DPS",(rep?.Dps??team?.Dps??0).ToString("N0")),("BATTLE TIME",GuiClock(rep?.Duration ?? fight,true)),("TOTAL HITS",(rep?.Hits.Count ?? team?.Hits ?? 0).ToString("N0"))};if(!guiSummary.Values.SequenceEqual(summaryValues)){guiSummary.Values=summaryValues;guiSummary.Invalidate();}
        if(View==AppView.Damage){bool wasEmpty=guiDamage.Empty;guiDamage.Duration=rep?.Duration??fight;guiDamage.Update(rows,rep?.DamageTimeline()??eng.DamageTimeline(),rep?.StunWindows??eng.StunTimeline());if(wasEmpty!=guiDamage.Empty)LayoutAll();}

        double top = rows.Where(r => r.Name != "Team").Select(r => r.Damage).DefaultIfEmpty(1).Max();
        if (View == AppView.Damage)
            damage.SetRows(rows.OrderBy(r => r.Name == "Team" ? 0 : 1).Select(r => new Row
            {
                Cells = new[] { r.Name, GuiNumber(r.Damage), r.Share.ToString("0.0") + "%", r.Dps.ToString("N0"), r.RollDps.ToString("N0"), r.CritPct.ToString("0.0") + "%", r.Hits.ToString("N0"), r.Daze.ToString("N0"), r.Buildup.ToString("N0") },
                Bar = r.Name == "Team" ? -1 : top > 0 ? r.Damage / top : 0, Color = Theme.For(r.Name), Dot = r.Name != "Team", Strong = r.Name == "Team",
            }).ToList());
        else if (View == AppView.Buffs)
        {
            var list = eng.Buffs(allBuffs.Checked, filter.Box.Text.Trim()).Take(400).ToList();
            buffs.SetRows(list.Select(b => new Row
            {
                Cells = new[] { b.Buff, b.Holder, b.UptimePct.ToString("0.0") + "%", b.Active ? "Yes" : "No", b.Applications.ToString("N0"), b.Seconds.ToString("0.0") + " s" },
                Bar = b.UptimePct / 100, Color = Theme.Accent,
            }).ToList());
        }
        else if (View is AppView.Clone or AppView.Loadout) { }
        else if (View == AppView.Report) { }
        else
            battles.SetRows(battleItems.Where(b=>battleSearch.Box.Text.Trim().Length==0||(b.Team+" "+b.Enemy+" "+b.Name).Contains(battleSearch.Box.Text.Trim(),StringComparison.OrdinalIgnoreCase)).Select(b => new Row
            {
                Cells = new[] { b.Name, When(b.Started), b.Team, b.Enemy.Length > 0 ? b.Enemy : "-", GuiClock(b.Length), GuiNumber(b.Damage), b.Score is long sc ? sc.ToString("N0") : "-", b.Dps.ToString("N0") },
                GuiTooltip=b.Enemy, Bar = -1, Color = Theme.Accent, Dot = viewing != null && viewingPath == b.Folder, Tag = b,
                Icons = b.Team.Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(Portraits.For).Where(p => p != null).Take(3).ToArray(),
            }).ToList());
    }
}
