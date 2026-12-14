using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace LiveMeter;

/// <summary>The window that owns the aurora backdrop every glass surface samples from.</summary>
interface IBackdrop { Bitmap Image { get; } }

/// <summary>Colours, fonts and the glass drawing helpers shared by every control.</summary>
static class Theme
{
    public static readonly Color Bg = Color.FromArgb(30, 30, 30), Field = Color.FromArgb(28, 28, 30),
        Text = Color.FromArgb(235, 235, 240), Dim = Color.FromArgb(152, 152, 159), Faint = Color.FromArgb(108, 108, 112),
        Accent = Color.FromArgb(10, 132, 255), Good = Color.FromArgb(48, 209, 88), Warn = Color.FromArgb(255, 159, 10);

    // ordered so the first colours handed out are the most different from each other
    static readonly Color[] palette =
    {
        Color.FromArgb(255, 159, 10), Color.FromArgb(10, 132, 255), Color.FromArgb(255, 69, 120), Color.FromArgb(48, 209, 88),
        Color.FromArgb(191, 90, 242), Color.FromArgb(255, 224, 20), Color.FromArgb(70, 205, 235), Color.FromArgb(180, 140, 95),
        Color.FromArgb(170, 235, 60), Color.FromArgb(120, 110, 255), Color.FromArgb(255, 110, 70), Color.FromArgb(200, 200, 210),
    };

    /// <summary>The nth colour of the palette, wrapping round.</summary>
    public static Color Pal(int i) => palette[((i % palette.Length) + palette.Length) % palette.Length];

    static readonly Dictionary<string, Color> assigned = new();
    static readonly HashSet<int> used = new();
    /// <summary>
    /// A colour per name: the same name keeps its colour for the session, and two names never share one until the palette runs out
    /// (a plain hash gave Remielle and Velina near-identical blues).
    /// </summary>
    public static Color For(string name)
    {
        if (name == "Team") return Text;
        lock (assigned)
        {
            if (assigned.TryGetValue(name, out var have)) return have;
            if (used.Count >= palette.Length) { assigned.Clear(); used.Clear(); }
            int h = 17; foreach (var c in name) h = h * 31 + c;
            int idx = (h & 0x7fffffff) % palette.Length;
            while (used.Contains(idx)) idx = (idx + 1) % palette.Length;
            used.Add(idx); return assigned[name] = palette[idx];
        }
    }

    static string family, display;
    static string Pick(params string[] names)
    {
        using var fc = new System.Drawing.Text.InstalledFontCollection();
        var have = fc.Families.Select(f => f.Name).ToHashSet();
        return names.First(have.Contains);
    }
    public static string Family => family ??= Pick("Segoe UI Variable Text", "Segoe UI");
    public static string DisplayFamily => display ??= Pick("Segoe UI Variable Display", "Segoe UI");

    static readonly Dictionary<(float, FontStyle, int, bool), Font> fonts = new();
    /// <summary>
    /// A font sized in pixels for the monitor it will be drawn on (pt at that monitor's DPI). Windows Forms keeps a font at the size
    /// it was first realised, so fonts are made per DPI instead of relying on point sizes following the window between monitors.
    /// </summary>
    public static Font Font(float pt, FontStyle style = FontStyle.Regular, int dpi = 96, bool display = false)
    {
        var key = (pt, style, dpi, display);
        if (!fonts.TryGetValue(key, out var f)) fonts[key] = f = new Font(display ? DisplayFamily : Family, pt * dpi / 72f, style, GraphicsUnit.Pixel);
        return f;
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath(); float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }

    public static Color A(Color c, int alpha) => Color.FromArgb(alpha, c);
    public static Color White(int alpha) => Color.FromArgb(alpha, 255, 255, 255);

    public static void Fill(Graphics g, RectangleF r, float radius, Color c)
    {
        using var p = Round(r, radius); using var b = new SolidBrush(c); g.FillPath(b, p);
    }

    // ---- the backdrop: a deep base with a few soft colour fields, so frosted surfaces have something to sit on ----
    public static Bitmap MakeBackdrop(int w, int h)
    {
        int bw = Math.Max(2, w / 2), bh = Math.Max(2, h / 2); // half resolution: it is all soft gradients
        var bmp = new Bitmap(bw, bh);
        using var g = Graphics.FromImage(bmp); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new LinearGradientBrush(new Rectangle(0, 0, bw, bh), Color.FromArgb(32, 32, 34), Color.FromArgb(27, 27, 29), 90f)) g.FillRectangle(b, 0, 0, bw, bh);
        return bmp;
    }

    public static void PaintBackdrop(Control c, Graphics g)
    {
        var form = c.FindForm();
        if (GuiGlass.PaintControlBackground(g, c, GuiTheme.Bg)) return;
        var img = (form as IBackdrop)?.Image;
        if (img == null) { g.Clear(Bg); return; }
        var p = form.PointToClient(c.PointToScreen(Point.Empty));
        g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(img, new Rectangle(0, 0, c.Width, c.Height), p.X / 2f, p.Y / 2f, c.Width / 2f, c.Height / 2f, GraphicsUnit.Pixel);
        g.PixelOffsetMode = PixelOffsetMode.Default;
    }

    /// <summary>
    /// A frosted surface: a pale fill, light falling from the top edge, and a rim that is bright where the light hits
    /// (top left, bottom right) and faint between. This is how it reads as a thick, polished slab of glass.
    /// </summary>
    public static void Glass(Graphics g, RectangleF r, float radius, int fill = 16, int lift = 40, int rim = 1)
    {
        if (r.Width < 2 || r.Height < 2) return;
        using var path = Round(r, radius);
        using (var b = new SolidBrush(White(fill))) g.FillPath(b, path);
        if (lift > 0)
        {
            var state = g.Save(); g.SetClip(path, CombineMode.Intersect);
            // one gradient over the whole card, fading to nothing by about 55% of its height: no strip edge to show
            using (var lg = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), White(lift), White(0), 90f)
            {
                InterpolationColors = new ColorBlend
                {
                    Colors = new[] { White(lift), White(lift * 4 / 10), White(lift / 8), White(0), White(0) },
                    Positions = new[] { 0f, 0.22f, 0.4f, 0.55f, 1f },
                },
            }) g.FillRectangle(lg, r.X, r.Y - 1, r.Width, r.Height + 2);
            g.Restore(state);
        }
        if (rim > 0)
        {
            using var rb = new LinearGradientBrush(r, White(34), White(14), 90f)
            {
                InterpolationColors = new ColorBlend { Colors = new[] { White(34), White(20), White(14), White(14) }, Positions = new[] { 0f, 0.12f, 0.5f, 1f } },
            };
            using var pen = new Pen(rb, 1f); g.DrawPath(pen, path);
        }
    }

    public const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;

    public static void Draw(Graphics g, string text, Font f, Color c, Rectangle r, bool right = false) =>
        TextRenderer.DrawText(g, text, f, r, c, Flags | (right ? TextFormatFlags.Right : TextFormatFlags.Left));

    /// <summary>Animation is skipped when Windows asks for fewer effects.</summary>
    public static bool Motion => SystemInformation.UIEffectsEnabled;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    static int Ref(Color c) => c.R | c.G << 8 | c.B << 16;
    /// <summary>Dark title bar in the backdrop's own colour, so the window reads as one piece (Windows 11).</summary>
    public static void Chrome(IntPtr handle)
    {
        int on = 1, cap = Ref(Color.FromArgb(40, 40, 42)), txt = Ref(Color.FromArgb(210, 210, 214));
        DwmSetWindowAttribute(handle, 20, ref on, 4);
        DwmSetWindowAttribute(handle, 35, ref cap, 4); DwmSetWindowAttribute(handle, 34, ref cap, 4); DwmSetWindowAttribute(handle, 36, ref txt, 4);
        // DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_ROUND, so the borderless window gets the system's round corners,
        // and a border close to the glass rim instead of a gray line
        int round = 2, edge = Ref(Color.FromArgb(52, 58, 84));
        DwmSetWindowAttribute(handle, 33, ref round, 4); DwmSetWindowAttribute(handle, 34, ref edge, 4);
    }
}

/// <summary>A control that paints the backdrop slice behind it first, so glass drawn on top has something to frost.</summary>
class GlassControl : Control
{
    public Action<Graphics> Content;
    bool modern;
    public bool Modern { get => modern; set { if(modern==value)return; modern=value;bool focus=value&&(this is Pill or Segment or Choice or GuiSwitch or Table);SetStyle(ControlStyles.Selectable,focus);TabStop=focus;back?.Dispose();back=null;Invalidate(); } }
    public bool Primary;
    public Color GuiBackColor=GuiTheme.Bg;
    protected Color UiText => Modern ? GuiTheme.Text : Theme.Text;
    protected Color UiDim => Modern ? GuiTheme.Dim : Theme.Dim;
    protected Color UiAccent => Modern ? GuiTheme.Accent : Theme.Accent;
    protected Color UiField => Modern ? GuiTheme.Field : Theme.Field;
    protected Color UiFaint => Modern ? GuiTheme.Dim : Theme.Faint;
    /// <summary>Pixels per design pixel on the monitor this control is on right now.</summary>
    protected float S => GuiScale.Dpi(DeviceDpi) / 96f;
    protected Font F(float pt, FontStyle style = FontStyle.Regular, bool display = false) => Theme.Font(pt, style, GuiScale.Dpi(DeviceDpi), display);
    protected virtual void OnScale() { }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); OnScale(); Invalidate(); }
    /// <summary>Text width measured on this control's own monitor, not the primary one.</summary>
    protected int Measure(string text, Font font)
    {
        using var g = CreateGraphics();
        return TextRenderer.MeasureText(g, text, font, new Size(int.MaxValue, 1000), TextFormatFlags.NoPadding).Width;
    }
    public GlassControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, false);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
    }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(Modern){GuiRaster.WithSurface(e.Graphics,this,GuiBackColor,g=>{g.SmoothingMode=SmoothingMode.AntiAlias;PaintBack(g);Paint2(g);});return;}
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        PaintBack(e.Graphics);
        Paint2(e.Graphics);
    }
    protected virtual void Paint2(Graphics g) => Content?.Invoke(g);
    /// <summary>Drawn once on top of the backdrop and cached with it: only for parts that do not change while the window is open.</summary>
    protected virtual void PaintStatic(Graphics g) { }

    // The backdrop behind this control is rendered once and copied on every repaint. It is redone only when the control moves,
    // resizes, or the window's backdrop changes, because scaling it afresh ten times a second was the meter's main CPU cost.
    Bitmap back; Point backAt; Size backSize; Bitmap backSrc; int backDpi;
    void PaintBack(Graphics g)
    {
        if(Modern) { GuiRaster.ClearSurface(g,GuiBackColor); PaintStatic(g); return; }
        var form = FindForm(); var img = (form as IBackdrop)?.Image;
        if (img == null || Width < 1 || Height < 1) { g.Clear(Theme.Bg); return; }
        var at = form.PointToClient(PointToScreen(Point.Empty));
        if (back == null || backSrc != img || backAt != at || backSize != Size || backDpi != GuiScale.Dpi(DeviceDpi))
        {
            back?.Dispose(); back = new Bitmap(Width, Height);
            using (var bg = Graphics.FromImage(back)) { bg.Clear(Theme.Bg); bg.SmoothingMode = SmoothingMode.AntiAlias; Theme.PaintBackdrop(this, bg); PaintStatic(bg); }
            backSrc = img; backAt = at; backSize = Size; backDpi = GuiScale.Dpi(DeviceDpi);
        }
        // a straight pixel copy: interpolating here would blend the border pixels with nothing and draw a dark edge
        var mode = g.CompositingMode; var interp = g.InterpolationMode; var po = g.PixelOffsetMode;
        g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(back, new Rectangle(0, 0, Width, Height), 0, 0, Width, Height, GraphicsUnit.Pixel);
        g.CompositingMode = mode; g.InterpolationMode = interp; g.PixelOffsetMode = po;
    }
    protected override void Dispose(bool disposing) { if (disposing) back?.Dispose(); base.Dispose(disposing); }
}

/// <summary>A capsule button with hover, press and checked states.</summary>
sealed class Pill : GlassControl
{
    bool hot, down;
    public bool ShowCommandState;
    public bool Toggle, Checked,GuiPlain;public float GuiPointY=float.NaN;public bool GuiPlainBold;public float GuiPlainSize=12;public Color GuiPlainColor=GuiTheme.Dim;
    public void InvokeClick()=>OnClick(EventArgs.Empty);
    protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(Modern&&e.KeyCode is Keys.Enter or Keys.Space){if(Toggle)Checked=!Checked;InvokeClick();Invalidate();e.Handled=true;}}
    public Pill(string text) { Text = text; Cursor = Cursors.Hand; Height = 30; }
    public override Size GetPreferredSize(Size _) => new(Measure(Text, F(9.5f)) + (int)(32 * S), (int)(30 * S));
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool click = down && hot; down = false;
        if (click && Toggle) Checked = !Checked;
        Invalidate(); base.OnMouseUp(e);
        // the base control raises Click itself when the button is released over it: raising it here too made every click count twice
    }
    protected override void Paint2(Graphics g)
    {
        if(Modern) {
            if(GuiPlain){if(float.IsNaN(GuiPointY))GuiTheme.Label(g,Text,GuiPlainSize,GuiPlainColor,ClientRectangle,GuiScale.Dpi(DeviceDpi),GuiPlainBold);else GuiTheme.PointText(g,Text,GuiPlainSize,GuiPlainColor,new(0,GuiPointY*S),GuiScale.Dpi(DeviceDpi),GuiPlainBold);return;}
            var box=new RectangleF(1,1,Width-2,Height-2);
            if(Primary||Checked)GuiGlass.Branded(g,new RectangleF(0,0,Width,Height),8*S,hot);else GuiTheme.Card(g,new RectangleF(0,0,Width,Height),hot ? GuiTheme.Hover : GuiTheme.Control,8*S,true);
            if(ShowCommandState && Focused && ShowFocusCues) GuiGlass.Focus(g,box,8*S);
            GuiTheme.Label(g,Text,14,ShowCommandState&&!Enabled?UiDim:Primary||Checked?GuiTheme.Bg:UiText,box,GuiScale.Dpi(DeviceDpi),true,true);return;
        }
        // pressed buttons shrink a touch, so the press is felt before the release
        var r = new RectangleF(1, 1, Width - 2, Height - 2); if (down) r.Inflate(-1.5f * S, -1f * S);
        if (Checked)
        {
            Theme.Fill(g, r, 8 * S, Theme.A(UiAccent, down ? 70 : hot ? 56 : 44));
            Theme.Glass(g, r, 8 * S, fill: 0, lift: 0);
        }
        else Theme.Glass(g, r, 8 * S, fill: down ? 5 : hot ? 13 : 8, lift: 5);
        TextRenderer.DrawText(g, Text, F(9.5f), Rectangle.Round(r), Checked ? Color.FromArgb(120, 190, 255) : hot ? UiText : UiDim,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

/// <summary>Tabs in a glass capsule with a lit selection that eases to the chosen tab.</summary>
sealed class Segment : GlassControl
{
    readonly List<string> items = new();
    int selected, hover = -1;
    float slideX, slideW;
    readonly System.Windows.Forms.Timer anim = new() { Interval = 15 };
    public event EventHandler SelectedChanged;
    public int Selected { get => selected; set { if (value == selected) return; selected = value; Retarget(false); Invalidate(); SelectedChanged?.Invoke(this, EventArgs.Empty); } }

    public Segment(params string[] names)
    {
        items.AddRange(names); Cursor = Cursors.Hand; Height = 36;
        anim.Tick += (_, _) => Step();
        HandleCreated += (_, _) => Retarget(true);
    }

    float[] widths; int widthsDpi;
    public float GuiItemWidth; public float GuiGap=12,GuiTextSize=14;public bool GuiPrimary,GuiAllBold,GuiSelectedBold=true;public Color? GuiUnselectedFill;public float GuiRadius=8;public bool GuiInactiveBorder;
    float TabW(int i)
    {
        if(Modern&&GuiItemWidth>0)return GuiItemWidth*S;
        if (widths == null || widthsDpi != GuiScale.Dpi(DeviceDpi)) { widths = items.Select(t => Measure(t, F(10f)) + 32 * S).ToArray(); widthsDpi = GuiScale.Dpi(DeviceDpi); }
        return widths[i];
    }
    RectangleF TabRect(int i) { if(Modern&&GuiItemWidth>0)return new RectangleF(i*GuiItemWidth*S,0,GuiItemWidth*S-GuiGap*S,Height);float x = 4 * S; for (int k = 0; k < i; k++) x += TabW(k); return new RectangleF(x, 4 * S, TabW(i), Height - 8 * S); }
    public int TotalWidth => (int)(Enumerable.Range(0, items.Count).Sum(TabW) + 8 * S);
    protected override void OnScale() { widths = null; Retarget(true); }

    void Retarget(bool snap)
    {
        var t = TabRect(selected);
        if (snap || !Theme.Motion) { slideX = t.X; slideW = t.Width; return; }
        anim.Start();
    }

    void Step()
    {
        var t = TabRect(selected);
        // ease-out: a fixed fraction of the remaining distance each frame, about 180 ms to settle
        slideX += (t.X - slideX) * 0.28f; slideW += (t.Width - slideW) * 0.28f;
        if (Math.Abs(t.X - slideX) < 0.4f && Math.Abs(t.Width - slideW) < 0.4f) { slideX = t.X; slideW = t.Width; anim.Stop(); }
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData)=>Modern&&((keyData&Keys.KeyCode) is Keys.Left or Keys.Right)||base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(Modern&&(e.KeyCode is Keys.Left or Keys.Right)){Selected=Math.Clamp(Selected+(e.KeyCode==Keys.Right?1:-1),0,items.Count-1);e.Handled=true;}}
    int At(Point p) { for (int i = 0; i < items.Count; i++) if (TabRect(i).Contains(p)) return i; return -1; }
    protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != hover) { hover = h; Invalidate(); } base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if(Modern&&e.Button!=MouseButtons.Left)return;int i = At(e.Location); if (i >= 0) Selected = i; base.OnMouseDown(e); }

    protected override void Paint2(Graphics g)
    {
        if(Modern) {
            if(!anim.Enabled){var at=TabRect(selected);slideX=at.X;slideW=at.Width;}float pad=3*S;var first=TabRect(0);var last=TabRect(items.Count-1);
            var glassTrack=RectangleF.FromLTRB(first.X,first.Y,last.Right,first.Bottom);
            GuiGlass.Panel(g,glassTrack,GuiTheme.Control,GuiRadius*S+pad);
            if(hover>=0&&hover!=selected){var h=TabRect(hover);h.Inflate(-pad,-pad);GuiTheme.Card(g,h,GuiTheme.Hover,GuiRadius*S,false);}
            var glassPill=new RectangleF(slideX+pad,first.Y+pad,slideW-2*pad,first.Height-2*pad);
            if(GuiPrimary)GuiGlass.Branded(g,glassPill,GuiRadius*S);else GuiGlass.Raised(g,glassPill,GuiRadius*S);
            for(int i=0;i<items.Count;i++) {
                var r=TabRect(i);
                GuiTheme.Label(g,items[i],GuiTextSize,i==selected?(GuiPrimary?GuiTheme.Bg:UiAccent):GuiPrimary?GuiTheme.Text:UiDim,r,GuiScale.Dpi(DeviceDpi),(GuiSelectedBold&&i==selected)||GuiAllBold,true);
            } return;
        }
        var track = new RectangleF(1, 1, TotalWidth - 2, Height - 2);
        Theme.Fill(g, track, 9 * S, Color.FromArgb(22, 22, 24));
        Theme.Glass(g, track, 9 * S, fill: 4, lift: 0);
        var pill = new RectangleF(slideX, 4 * S, slideW, Height - 8 * S);
        Theme.Fill(g, pill, 6 * S, Color.FromArgb(99, 99, 102));
        Theme.Glass(g, pill, 6 * S, fill: 6, lift: 10);
        for (int i = 0; i < items.Count; i++)
            TextRenderer.DrawText(g, items[i], F(10f), Rectangle.Round(TabRect(i)), i == selected || i == hover ? UiText : UiDim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

/// <summary>A capsule text box, set into the glass.</summary>
sealed class GuiTextBox : TextBox
{
    public Color FocusColor=Color.Empty;Color restColor=Color.Empty;
    protected override void OnGotFocus(EventArgs e){if(Parent is Field f&&f.Modern&&!f.GuiPlain)FocusColor=GuiGlass.SolidAt(f,f.GuiBackColor,GuiTheme.Field);if(FocusColor!=Color.Empty){restColor=BackColor;BackColor=FocusColor;}base.OnGotFocus(e);}
    protected override void OnLostFocus(EventArgs e){if(restColor!=Color.Empty){BackColor=restColor;restColor=Color.Empty;}base.OnLostFocus(e);}
    public bool ModernCue;public float GuiVerticalOffset,GuiPointY=float.NaN;
    protected override void WndProc(ref Message m){base.WndProc(ref m);if(m.Msg is not (0xF or 0x317 or 0x318))return;if(!ModernCue||Focused)return;
        using var g=m.Msg==0xF?Graphics.FromHwnd(Handle):m.WParam!=IntPtr.Zero?Graphics.FromHdc(m.WParam):null;if(g==null)return;g.SetClip(ClientRectangle,CombineMode.Intersect);string shown=TextLength==0?PlaceholderText:UseSystemPasswordChar?new string('•',TextLength):Text;GuiRaster.WithSurface(g,this,BackColor,canvas=>{if(float.IsNaN(GuiPointY))GuiTheme.Label(canvas,shown,Font.Size*96/GuiScale.Dpi(DeviceDpi),ForeColor,new(0,GuiVerticalOffset,ClientSize.Width,ClientSize.Height),GuiScale.Dpi(DeviceDpi));else GuiTheme.PointText(canvas,shown,Font.Size*96/GuiScale.Dpi(DeviceDpi),ForeColor,new(0,GuiPointY),GuiScale.Dpi(DeviceDpi));});
    }
}
sealed class Field : GlassControl
{
    public readonly GuiTextBox Box = new();public bool GuiPlain;public float GuiPointY=float.NaN,GuiRadius=8;
    public Field(string placeholder)
    {
        Height = 32;
        Box.BorderStyle = BorderStyle.None; Box.BackColor = UiField; Box.ForeColor = UiText; Box.Font = Theme.Font(10f); Box.PlaceholderText = placeholder;
        Controls.Add(Box);Box.GotFocus += (_, _) => Invalidate(); Box.LostFocus += (_, _) => Invalidate();
    }
    void UpdateCue(){Box.ModernCue=Modern;}
    // the native text box is given a pixel font for this monitor by hand
    void FitFont() { Box.Font = Modern?GuiTheme.Font(14,GuiScale.Dpi(DeviceDpi)):F(10f); PerformLayout(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); FitFont(); }
    protected override void OnScale() => FitFont();
    protected override void OnLayout(LayoutEventArgs e) { int pad = GuiPlain?0:(int)(12 * S); Box.BackColor=Modern?(GuiPlain?GuiTheme.Bg:GuiTheme.Field):Theme.Field;Box.Font=Modern?GuiTheme.Font(GuiPlain?12:14,GuiScale.Dpi(DeviceDpi)):F(10f);Box.SetBounds(pad, (Height - Box.PreferredHeight) / 2, Math.Max(10, Width - pad * 2), Box.PreferredHeight);Box.GuiVerticalOffset=Height/2f-Box.Top-Box.Height/2f;Box.GuiPointY=float.IsNaN(GuiPointY)?float.NaN:GuiPointY*S-Box.Top;UpdateCue(); base.OnLayout(e); }
    protected override void Paint2(Graphics g)
    {
        var r = new RectangleF(1, 1, Width - 2, Height - 2);
        if(Modern){if(!GuiPlain){var box=new RectangleF(0,0,Width,Height);GuiGlass.Panel(g,box,GuiTheme.Field,GuiRadius*S);if(Box.Focused)GuiGlass.Focus(g,box,GuiRadius*S);}UpdateCue();return;}
        Theme.Fill(g, r, 8 * S, UiField);
        if (Box.Focused) { using var p = Theme.Round(r, 8 * S); using var pen = new Pen(Theme.A(UiAccent, 190), 1.5f); g.DrawPath(pen, p); }
        else Theme.Glass(g, r, 8 * S, fill: 0, lift: 0);
    }
}

sealed class Row
{
    public string[] Cells = Array.Empty<string>();public string GuiTooltip;
    public double Bar;             // 0..1 under the row; negative for none
    public Color Color = Theme.Dim;
    public bool Strong, Dot;
    public object Tag;             // what a click on this row refers to
    public Bitmap[] Icons;         // portraits drawn in the blank space of the first column
    public Bitmap Lead;            // a portrait drawn before the first column's text
}

sealed class Col
{
    public string Title; public int Width; public bool Left; public int Priority; // higher priority columns stay when the window is narrow
    public bool Emphasis;
    public Col(string title, int width, bool left = false, int priority = 0, bool emphasis = false) { Title = title; Width = width; Left = left; Priority = priority; Emphasis = emphasis; }
}

/// <summary>A glass card holding a scrolling table: quiet headers, hover rows, glowing bars that ease to their value.</summary>
sealed class Table : GlassControl
{
    readonly Col[] cols;
    List<Row> rows = new();
    double[] shown = Array.Empty<double>();
    int hover = -1; float scroll;readonly ToolTip guiTip=new(){InitialDelay=400,ReshowDelay=100,AutoPopDelay=10000};
    Font head => F(8f, FontStyle.Bold); Font body => F(10f); Font strong => F(10f, FontStyle.Bold);
    readonly System.Windows.Forms.Timer anim = new() { Interval = 33 };
    public string Empty = "Nothing yet";
    public bool BoldFirst = true;
    public int[] GuiColumns,GuiCellColumns;public string[] GuiHeaders;public bool GuiHorizontalScroll,GuiAutoHideScrollbars;float guiScrollX;bool guiDragging,guiVerticalDragging,guiSuppressClick,guiMouseInside;float guiDragAnchor;
    public int GuiRowHeight=64; public bool GuiIcons=true;
    public bool GuiLinePairs;
    public bool GuiSelection;public bool GuiExpandColumns;public int GuiTeamColumn=-1;public int GuiWrapColumn=-1;public int GuiAgentColumn=-1;public int GuiWeaponColumn=-1;
    int RowH => (int)((Modern?GuiRowHeight:40) * S); int HeadH => (int)((Modern?44:34) * S);

    public Table(params Col[] columns) { cols = columns; anim.Tick += (_, _) => Ease(); }

    public bool Clickable;
    public event Action<int> RowClicked;
    public Func<object, DataObject> RowDragData;
    object dragRowTag;
    Point dragRowStart;
    public void RevealRow(int index)
    {
        float h = GuiRowHeight * S, visible = Math.Max(1, Height - HeadH);
        if (index * h < scroll) scroll = index * h;
        else if ((index + 1) * h > scroll + visible) scroll = (index + 1) * h - visible;
        Invalidate();
    }
    public object TagAt(int i) => i >= 0 && i < rows.Count ? rows[i].Tag : null;
    int RowAtPoint(Point p) { int h = p.Y < HeadH ? -1 : (int)((p.Y - HeadH + scroll) / (Modern?GuiRowHeight*S:RowH)); return h >= rows.Count ? -1 : h; }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if(guiSuppressClick){guiSuppressClick=false;return;}
        if(Modern&&e.X>=Width-16*S&&MaxScroll()>0)return;
        if(Modern&&GuiHorizontalScroll&&e.Y>Height-12*S)return;
        if(Modern&&e.Button!=MouseButtons.Left)return;
        int h = RowAtPoint(e.Location);
        if (Clickable && h >= 0) RowClicked?.Invoke(h);
    }

    string lastSig = "";
    public void SetRows(List<Row> next)
    {
        // nothing to redraw when no value changed (this is called ten times a second)
        var sig = string.Join("||", next.Select(r => string.Join("|", r.Cells) + "|" + r.Bar.ToString("F3") + (r.Dot ? "d" : "n")));
        if (sig == lastSig) return;
        lastSig = sig;
        rows = next;
        var s = new double[next.Count];
        for (int i = 0; i < s.Length; i++) s[i] = Theme.Motion && i < shown.Length ? shown[i] : next[i].Bar;
        shown = s;
        if(Modern)anim.Stop();else if (Theme.Motion && !anim.Enabled) anim.Start();
        scroll = Math.Clamp(scroll, 0, MaxScroll());
        Invalidate();
    }

    void Ease()
    {
        bool moving = false;
        for (int i = 0; i < rows.Count && i < shown.Length; i++)
        {
            double d = rows[i].Bar - shown[i];
            if (Math.Abs(d) > 0.002) { shown[i] += d * 0.42; moving = true; } else shown[i] = rows[i].Bar;
        }
        Invalidate();
        if (!moving) anim.Stop();
    }

    public bool CanScrollGui => Modern&&MaxScroll()>0;
    float MaxScroll() {float extent=Math.Max(0, rows.Count * (Modern?GuiRowHeight*S:RowH) - (Height - HeadH - (Modern?0:8 * S)));return Modern&&extent<S?0:extent;}

    List<(Col col, int x, int w)> BuildColumnLayout()
    {
        int pad = (int)(24 * S), gap = (int)(8 * S);
        int avail = Width - pad * 2, minFlex = (int)(150 * S);
        var use = cols.ToList();
        int Scaled(Col c) => (int)(c.Width * S);
        while (use.Count > 1 && avail - use.Skip(1).Sum(c => Scaled(c) + gap) < minFlex)
            use.Remove(use.Where(c => c != cols[0]).OrderBy(c => c.Priority).First());
        var res = new List<(Col, int, int)>(); int x = pad;
        int flex = avail - use.Skip(1).Sum(c => Scaled(c) + gap);
        foreach (var c in use) { int w = c == cols[0] ? flex : Scaled(c); res.Add((c, x, w)); x += w + gap; }
        return res;
    }

    (float Top,float Track,float Thumb) GuiVerticalTrack(){float track=Math.Max(1,Height-HeadH-20*S),thumb=Math.Min(track,Math.Max(24*S,track*(Height-HeadH)/Math.Max(1,rows.Count*GuiRowHeight*S)));return(HeadH+10*S,track,thumb);}
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);dragRowTag=null;if(!Modern||e.Button!=MouseButtons.Left)return;guiSuppressClick=false;
        if(e.X>=Width-16*S&&e.Y>=HeadH&&MaxScroll()>0){
            var t=GuiVerticalTrack();float top=t.Top+(t.Track-t.Thumb)*scroll/MaxScroll();
            guiDragAnchor=e.Y>=top&&e.Y<=top+t.Thumb?e.Y-top:t.Thumb/2;
            guiVerticalDragging=true;guiSuppressClick=true;Capture=true;GuiVerticalTo(e.Y);return;
        }
        if(GuiHorizontalScroll&&e.Y>Height-12*S){float total=(GuiColumns?.Sum()??0)*S;if(total<=Width)return;float thumb=Width*Width/total,top=guiScrollX/total*Width;guiDragAnchor=e.X>=top&&e.X<=top+thumb?e.X-top:thumb/2;guiDragging=true;guiSuppressClick=true;Capture=true;GuiScrollTo(e.X);return;}
        if(RowDragData!=null){dragRowTag=TagAt(RowAtPoint(e.Location));dragRowStart=e.Location;}
    }
    void GuiVerticalTo(int y){var t=GuiVerticalTrack();scroll=Math.Clamp((y-t.Top-guiDragAnchor)/Math.Max(1,t.Track-t.Thumb)*MaxScroll(),0,MaxScroll());Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){dragRowTag=null;guiDragging=guiVerticalDragging=false;Capture=false;base.OnMouseUp(e);}
    protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture){dragRowTag=null;guiDragging=guiVerticalDragging=false;}base.OnMouseCaptureChanged(e);}
    protected override void OnMouseEnter(EventArgs e){guiMouseInside=true;if(Modern&&GuiAutoHideScrollbars)Invalidate();base.OnMouseEnter(e);}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);if(Modern&&GuiAutoHideScrollbars)Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);if(Modern&&GuiAutoHideScrollbars)Invalidate();}
    void GuiScrollTo(int x){float total=(GuiColumns?.Sum()??0)*S;float thumb=total>Width?Width*Width/total:Width;guiScrollX=Math.Clamp((x-guiDragAnchor)/Math.Max(1,Width-thumb)*Math.Max(0,total-Width),0,Math.Max(0,total-Width));Invalidate();}
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(guiVerticalDragging){GuiVerticalTo(e.Y);return;}
        if(guiDragging){GuiScrollTo(e.X);return;}
        if(dragRowTag!=null && e.Button==MouseButtons.Left){
            var size=SystemInformation.DragSize;
            if(!new Rectangle(dragRowStart.X-size.Width/2,dragRowStart.Y-size.Height/2,size.Width,size.Height).Contains(e.Location)){
                // Keep the pressed row's tag even if live list refreshes reorder the rows.
                var tag=dragRowTag;dragRowTag=null;guiSuppressClick=true;
                var data=RowDragData?.Invoke(tag);
                if(data!=null){guiTip.Hide(this);DoDragDrop(data,DragDropEffects.Copy);}
                return;
            }
        }
        int h = RowAtPoint(e.Location);
        if (h != hover) { hover = h;if(Modern)guiTip.SetToolTip(this,h>=0&&h<rows.Count?rows[h].GuiTooltip:null);Invalidate(); }
        Cursor = Clickable && h >= 0 ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { guiMouseInside=false;hover = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseWheel(MouseEventArgs e) { if(Modern&&GuiHorizontalScroll&&(ModifierKeys&Keys.Shift)!=0){guiScrollX=Math.Clamp(guiScrollX-e.Delta,0,Math.Max(0,(GuiColumns?.Sum()??0)*S-Width));Invalidate();return;}scroll = Math.Clamp(scroll - e.Delta * 0.5f, 0, MaxScroll()); Invalidate(); base.OnMouseWheel(e); }

    static Color Lift(Color c, float k) => Color.FromArgb(c.A, (int)(c.R + (255 - c.R) * k), (int)(c.G + (255 - c.G) * k), (int)(c.B + (255 - c.B) * k));

    protected override void PaintStatic(Graphics g)
    {
        var card = new RectangleF(1, 1, Width - 2, Height - 2); float radius = 12 * S;
        if(Modern){GuiTheme.Card(g,new(0,0,Width,Height),GuiTheme.Surface,radius);return;}
        Theme.Fill(g, card, radius, Color.FromArgb(44, 44, 46));
        Theme.Glass(g, card, radius, fill: 0, lift: 0);
    }

    internal static string[] WrapGuiCell(string text,float width,float px)
    {
        var lines=new List<string>();string line="";
        foreach(var word in text.Split(' ',StringSplitOptions.RemoveEmptyEntries)){
            string candidate=line.Length==0?word:line+word;
            if(line.Length>0&&GuiRaster.InkSize(candidate,px).Width>width){lines.Add(line);line="";}
            foreach(char ch in word){
                string next=line+ch;
                if(line.Length>0&&GuiRaster.InkSize(next,px).Width>width){lines.Add(line);line="";}
                line+=ch;
            }
            line+=" ";
        }
        if(line.TrimEnd().Length>0)lines.Add(line.TrimEnd());
        return lines.Select(l=>l.TrimEnd()).ToArray();
    }
    void PaintGuiTable(Graphics g)
    {
        scroll=Math.Clamp(scroll,0,MaxScroll());
        float s=S,rowH=GuiRowHeight*S;var widths=GuiColumns??cols.Select((c,i)=>i==0?Math.Max(100,(int)(Width/s)-cols.Skip(1).Sum(x=>x.Width)):c.Width).ToArray();
        float total=widths.Sum(),scale=GuiHorizontalScroll?1:(GuiExpandColumns?Math.Max(1,Width/s-36)/Math.Max(1,total):Math.Min(1,(Width/s)/Math.Max(1,total)));guiScrollX=GuiHorizontalScroll?Math.Clamp(guiScrollX,0,Math.Max(0,total*s-Width)):0;
        using var pen=new Pen(GuiTheme.Border,s);
        float x=18*s-guiScrollX;var headerText=g.Save();if(GuiHorizontalScroll)g.SetClip(new RectangleF(16*s,0,Math.Max(0,Width-32*s),Height),CombineMode.Intersect);
        for(int c=0;c<cols.Length;c++){float w=widths[c]*s*scale;GuiTheme.Label(g,GuiHeaders?[c]??cols[c].Title,11,GuiTheme.Dim,new(x,0,Math.Max(1,w-18*s),HeadH),GuiScale.Dpi(DeviceDpi),true);x+=w;}g.Restore(headerText);
        var state=g.Save();g.SetClip(new Rectangle(0,HeadH,Width,Math.Max(0,Height-HeadH)),CombineMode.Intersect);
        for(int i=Math.Max(0,(int)(scroll/rowH));i<rows.Count;i++){
            float y=HeadH+i*rowH-scroll;if(y>Height)break;GuiLines.Draw(g,new[]{(16d,(double)y/s),((double)Width/s-16,(double)y/s)},GuiTheme.Border);
            if(GuiSelection&&rows[i].Dot){
                GuiTheme.Fill(g,new(1,y,Width-2,rowH),0,GuiTheme.Selected);
                GuiTheme.Fill(g,new(2*s,y+8*s,3*s,Math.Max(1,rowH-16*s)),1.5f*s,GuiTheme.Accent);
            }else if(i==hover&&Clickable)GuiTheme.Fill(g,new(1,y,Width-2,rowH),0,GuiTheme.Hover);
            var rowText=g.Save();if(GuiHorizontalScroll)g.SetClip(new RectangleF(16*s,0,Math.Max(0,Width-32*s),Height),CombineMode.Intersect);x=18*s-guiScrollX;var row=rows[i];for(int c=0;c<cols.Length&&c<row.Cells.Length;c++){int ci=GuiCellColumns?[c]??c;
                float w=widths[c]*s*scale,off=0;
                if(ci==GuiAgentColumn){GuiPortraits.Agent(g,row.Cells[ci],30,new PointF(x,y+(rowH-30*s)/2),GuiScale.Dpi(DeviceDpi));off=40*s;}
                else if(ci==GuiWeaponColumn&&row.Cells.Length>1&&int.TryParse(row.Cells[1],out int weaponId)){var box=new RectangleF(x,y+(rowH-30*s)/2,30*s,30*s);if(!GuiPortraits.Draw(g,"w"+weaponId,30,box.Location,GuiScale.Dpi(DeviceDpi))){GuiTheme.Card(g,box,GuiTheme.Field,7*s);GuiTheme.Label(g,"W",14,GuiTheme.Dim,box,GuiScale.Dpi(DeviceDpi),true,true);}off=40*s;}
                else if(c==0&&GuiIcons&&row.Lead!=null){g.DrawImage(row.Lead,new RectangleF(x,y+(rowH-28*s)/2,28*s,28*s));off=38*s;}
                if(ci==GuiTeamColumn){
                    var clip=g.Save();g.SetClip(new RectangleF(x,y,Math.Max(1,w-12*s),rowH),CombineMode.Intersect);
                    var names=row.Cells[ci].Split(", ",StringSplitOptions.RemoveEmptyEntries).Take(3).ToArray();
                    for(int n=0;n<names.Length;n++)GuiPortraits.Agent(g,names[n],30,new PointF(x+n*36*s,y+6*s),GuiScale.Dpi(DeviceDpi));
                    GuiTheme.Label(g,row.Cells[ci],12,GuiTheme.Dim,new(x,y+39*s,Math.Max(1,w-12*s),20*s),GuiScale.Dpi(DeviceDpi));
                    g.Restore(clip);
                }else if(ci==GuiWrapColumn){
                    float px=13,available=Math.Max(1,w/s-22);
                    string[] Lines() => GuiLinePairs ? row.Cells[ci].Split('\n').SelectMany(part=>WrapGuiCell(part,available,px)).ToArray() : WrapGuiCell(row.Cells[ci],available,px);
                    var lines=Lines();
                    int lineLimit=GuiLinePairs?2:3;
                    while(lines.Length>lineLimit&&px>8){px--;lines=Lines();}
                    float lineHeight=(px+4)*s,top=y+(rowH-lines.Length*lineHeight)/2;
                    for(int n=0;n<lines.Length;n++)GuiTheme.Label(g,lines[n],px,GuiTheme.Dim,new(x,top+n*lineHeight,Math.Max(1,w-18*s),lineHeight),GuiScale.Dpi(DeviceDpi));
                }else GuiTheme.Label(g,row.Cells[ci],14,c==0?(GuiSelection&&row.Dot?GuiTheme.Accent:GuiTheme.Text):GuiTheme.Dim,new(x+off,y,Math.Max(1,w-18*s-off),rowH),GuiScale.Dpi(DeviceDpi),c==0&&BoldFirst);
                x+=w;
            }g.Restore(rowText);
        }
        if(rows.Count==0)GuiTheme.Label(g,Empty,14,GuiTheme.Dim,new(18*s,HeadH,Width-36*s,Math.Min(120*s,Height-HeadH)),GuiScale.Dpi(DeviceDpi),false,true);
        g.Restore(state);
        if((!GuiAutoHideScrollbars||guiMouseInside||Focused||guiDragging)&&GuiHorizontalScroll&&total*s>Width)GuiTheme.Fill(g,new(guiScrollX/(total*s)*Width,Height-4*s,Width*Width/(total*s),3*s),1*s,GuiTheme.Accent);
        if((!GuiAutoHideScrollbars||guiMouseInside||Focused||guiDragging)&&MaxScroll()>0){float track=Height-HeadH-20*s,thumb=Math.Max(24*s,track*(Height-HeadH)/(rows.Count*rowH)),top=HeadH+10*s+(track-thumb)*scroll/MaxScroll();GuiTheme.Fill(g,new(Width-9*s,top,3*s,thumb),2*s,GuiTheme.Dim);}
    }
    protected override void Paint2(Graphics g)
    {
        if(Modern){PaintGuiTable(g);return;}
        float radius = 12 * S;
        var layout = BuildColumnLayout();
        int pad = (int)(12 * S);
        if (rows.Count == 0)
            TextRenderer.DrawText(g, Empty, body, new Rectangle(0, HeadH, Width, (int)(120 * S)), UiFaint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

        // rows live below the header and inside the card's rounded corners
        var state = g.Save();
        using (var clip = Theme.Round(new RectangleF(2, HeadH, Width - 4, Height - HeadH - 2), radius - 2)) g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
        g.SetClip(new RectangleF(0, HeadH, Width, Height - HeadH), System.Drawing.Drawing2D.CombineMode.Intersect);
        int first = Math.Max(0, (int)(scroll / RowH));
        for (int i = first; i < rows.Count; i++)
        {
            int y = HeadH + i * RowH - (int)scroll; if (y > Height) break;
            var row = rows[i]; var rr = new RectangleF(pad, y + 1, Width - pad * 2 - 4, RowH - 2);
            if (i == hover) Theme.Fill(g, rr, 8 * S, Theme.White(11));
            double fraction = i < shown.Length ? shown[i] : row.Bar;
            if (row.Bar >= 0)
            {
                float bx = rr.X + 14 * S, bw = rr.Width - 28 * S, by = rr.Bottom - 9 * S, bh = 3.5f * S;
                Theme.Fill(g, new RectangleF(bx, by, bw, bh), bh / 2, Theme.White(18));
                if (fraction > 0.001)
                {
                    float fw = Math.Max(bh, (float)(bw * Math.Min(1, fraction)));
                                        using var lg = new LinearGradientBrush(new RectangleF(bx, by, fw, bh), Lift(row.Color, 0.35f), row.Color, 0f);
                    using var path = Theme.Round(new RectangleF(bx, by, fw, bh), bh / 2); g.FillPath(lg, path);
                }
            }
            if (i < rows.Count - 1) { using var sep = new Pen(Theme.White(14)); g.DrawLine(sep, pad + 14 * S, y + RowH - 1, Width - pad - 14 * S, y + RowH - 1); }
            int dotW = (int)(18 * S), lift = Modern?0:(int)(4 * S);
            if (row.Dot) { using var b = new SolidBrush(row.Color); g.FillEllipse(b, rr.X + 14 * S, rr.Y + rr.Height / 2 - 3.5f * S - lift, 7 * S, 7 * S); }
            if (row.Icons is { Length: > 0 })
                foreach (var (col0, x0, w0) in layout)
                {
                    if (Array.IndexOf(cols, col0) != 0) continue;
                    int size = (int)(28 * S), gap = (int)(6 * S), total = row.Icons.Length * size + (row.Icons.Length - 1) * gap;
                    if (w0 < total + (int)(150 * S)) break; // too narrow: the name matters more
                    int ix = x0 + w0 - total - (int)(10 * S), iy = y - lift + (RowH - size) / 2;
                    foreach (var icon in row.Icons)
                    {
                        if (icon != null)
                        {
                            var box = new RectangleF(ix, iy, size, size); var st = g.Save();
                            using (var clip = Theme.Round(box, size * 0.3f)) g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(icon, box);
                            g.Restore(st);
                            using var rim = new Pen(Theme.White(40), 1f); using var rp = Theme.Round(box, size * 0.3f); g.DrawPath(rim, rp);
                        }
                        ix += size + gap;
                    }
                    break;
                }
            for (int c = 0; c < layout.Count; c++)
            {
                var (col, x, w) = layout[c]; int ci = Array.IndexOf(cols, col); if (ci >= row.Cells.Length) continue;
                bool first0 = ci == 0;
                int leadW = first0 && row.Lead != null ? (int)(38 * S) : 0, off = (first0 && row.Dot ? dotW : 0) + leadW;
                if (leadW > 0)
                {
                    var lb = new RectangleF(x + (row.Dot ? dotW : 0), y - lift + (RowH - 28 * S) / 2, 28 * S, 28 * S); var st2 = g.Save();
                    using (var lc = Theme.Round(lb, 8 * S)) g.SetClip(lc, System.Drawing.Drawing2D.CombineMode.Intersect);
                    float kf = Math.Min(lb.Width / row.Lead.Width, lb.Height / row.Lead.Height), fw2 = row.Lead.Width * kf, fh2 = row.Lead.Height * kf;
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(row.Lead, new RectangleF(lb.X + (lb.Width - fw2) / 2, lb.Y + (lb.Height - fh2) / 2, fw2, fh2)); g.Restore(st2);
                }
                var r = new Rectangle(x + off, y - lift, w - off, RowH);
                var color = first0 || col.Emphasis ? UiText : UiDim;
                Theme.Draw(g, row.Cells[ci], (first0 && BoldFirst) || row.Strong || col.Emphasis ? strong : body, color, r, !col.Left);
            }
        }
        g.Restore(state);

        foreach (var (col, x, w) in layout) Theme.Draw(g, col.Title, head, UiFaint, new Rectangle(x, 0, w, HeadH), !col.Left);
        using (var pen = new Pen(Theme.White(30))) g.DrawLine(pen, 12 * S, HeadH - 1, Width - 12 * S, HeadH - 1);
        if (MaxScroll() > 0)
        {
            float track = Height - HeadH - 20 * S, thumb = Math.Max(30, track * (Height - HeadH) / (rows.Count * RowH)), top = HeadH + 10 * S + (track - thumb) * scroll / MaxScroll();
            Theme.Fill(g, new RectangleF(Width - 11 * S, top, 3 * S, thumb), 2, Theme.White(70));
        }
    }
    protected override void Dispose(bool disposing){if(disposing){guiTip.Dispose();anim.Dispose();}base.Dispose(disposing);}
}

/// <summary>The headline card: team DPS large, supporting numbers quiet beside it.</summary>
sealed class Hero : GlassControl
{
    public string Big = "0", Label = "TEAM DPS";
    public (string label, string value)[] Stats = Array.Empty<(string, string)>();
    Font big => F(34f, FontStyle.Bold, display: true); Font cap => F(8f, FontStyle.Bold); Font val => F(15f, FontStyle.Bold);
    public Hero() { Height = 104; }
    protected override void PaintStatic(Graphics g)
    {
        float s = GuiScale.Dpi(DeviceDpi) / 96f;
        var card = new RectangleF(1, 1, Width - 2, Height - 2);
        Theme.Fill(g, card, 14 * s, GuiGlass.ReportCard);
        Theme.Glass(g, card, 14 * s, fill: 0, lift: 0);
    }

    protected override void Paint2(Graphics g)
    {
        float s = GuiScale.Dpi(DeviceDpi) / 96f; int pad = (int)(26 * s);
        Theme.Draw(g, Label, cap, UiDim, new Rectangle(pad, (int)(16 * s), (int)(200 * s), (int)(14 * s)));
        Theme.Draw(g, Big, big, UiText, new Rectangle(pad, (int)(32 * s), (int)(250 * s), (int)(60 * s)));
        int left = (int)(270 * s) + pad, n = Stats.Length;
        if (n == 0) return;
        float cell = (Width - pad - left) / (float)n;
        const TextFormatFlags centered = TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
        for (int i = 0; i < n; i++)
        {
            var (label, value) = Stats[i]; int x = (int)(left + i * cell), w = (int)cell;
            using (var pen = new Pen(Theme.White(30))) g.DrawLine(pen, x, 26 * s, x, Height - 26 * s);
            TextRenderer.DrawText(g, label, cap, new Rectangle(x, (int)(28 * s), w, (int)(16 * s)), UiDim, centered);
            TextRenderer.DrawText(g, value, val, new Rectangle(x, (int)(46 * s), w, (int)(32 * s)), UiText, centered);
        }
    }
}
