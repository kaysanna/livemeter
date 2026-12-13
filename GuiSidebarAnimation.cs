namespace LiveMeter;

sealed class GuiSidebarAnimation : PictureBox
{
    readonly Stream source;
    readonly Image animation;
    readonly Button toggle = new() { FlatStyle = FlatStyle.Flat, TabStop = true };
    readonly string preference = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LiveMeter", "sidebar-animation-hidden.txt");
    public bool AnimationHidden { get; private set; }
    bool dismissedUntilLeave;
    public GuiSidebarAnimation()
    {
        source = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("sidebar.kayoko.gif")
            ?? throw new InvalidOperationException("Missing sidebar animation.");
        animation = System.Drawing.Image.FromStream(source);
        SizeMode = PictureBoxSizeMode.Zoom;
        BackColor = GuiTheme.Sidebar;
        TabStop = false;
        AccessibleRole = AccessibleRole.Graphic;
        AccessibleName = "Kayoko animation; hover to hide or show";
        toggle.BackColor = GuiTheme.Sidebar;
        toggle.ForeColor = GuiTheme.Text;
        toggle.FlatAppearance.BorderColor = GuiTheme.Border;
        toggle.Cursor = Cursors.Hand;
        toggle.Visible = false;
        Controls.Add(toggle);
        toggle.Click += (_, _) => ToggleAnimation(true);
        toggle.MouseLeave += (_, _) => HideToggleOutside();
        toggle.LostFocus += (_, _) => HideToggleOutside();
        try { SetHidden(File.Exists(preference) && File.ReadAllText(preference).Trim() == "true", false); }
        catch { SetHidden(false, false); }
    }
    void ToggleAnimation(bool save)
    {
        SetHidden(!AnimationHidden, save);
        dismissedUntilLeave = true;
        toggle.Visible = false;
    }
    void SetHidden(bool hidden, bool save = true)
    {
        AnimationHidden = hidden;
        Image = hidden ? null : animation;
        toggle.Text = hidden ? "Show GIF" : "Hide GIF";
        toggle.AccessibleName = hidden ? "Show sidebar GIF" : "Hide sidebar GIF";
        if (save) try { Directory.CreateDirectory(Path.GetDirectoryName(preference)!); File.WriteAllText(preference, hidden ? "true" : "false"); } catch { }
        Invalidate();
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (!GuiGlass.PaintControlBackground(e.Graphics, this, GuiTheme.Sidebar)) base.OnPaintBackground(e);
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (toggle != null) { int height = Math.Min(Height, (int)Math.Round(24 * GuiScale.Dpi(DeviceDpi) / 96f)); toggle.SetBounds(0, Height - height, Width, height); }
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); if (!dismissedUntilLeave) toggle.Visible = true; }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); HideToggleOutside(); }
    void HideToggleOutside()
    {
        if (IsDisposed || !IsHandleCreated) return;
        BeginInvoke((Action)(() => {
            if (!IsDisposed && !ClientRectangle.Contains(PointToClient(Cursor.Position))) {
                dismissedUntilLeave = false;
                toggle.Visible = false;
            }
        }));
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { Image = null; animation.Dispose(); source.Dispose(); }
        base.Dispose(disposing);
    }
}
