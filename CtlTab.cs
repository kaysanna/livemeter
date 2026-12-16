using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text.Json;

namespace LiveMeter;

/// <summary>The lists the CTL tab picks from (ctl.json, built in): agents, W-Engines, disc sets, stats, agent presets and Hadal entrances.</summary>
static class CtlData
{
    public sealed record Stat(string Name, int Id, int[] Slots, int? Main, int? Sub);
    public sealed record Spread(string Name, string Set4, string Set2, string Slot4, string Slot5, string Slot6, Dictionary<string, int> Weights);

    public static readonly SortedDictionary<string, int> Avatars = new(StringComparer.OrdinalIgnoreCase), Weapons = new(StringComparer.OrdinalIgnoreCase), Disks = new(StringComparer.OrdinalIgnoreCase);
    public static readonly List<(string name, string type)> Hadal = new();
    public static readonly List<Stat> Stats = new();
    public static readonly List<Spread> Spreads = new();

    static CtlData()
    {
        try
        {
            using var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("ctl.json");
            using var doc = JsonDocument.Parse(s!);
            var r = doc.RootElement;
            foreach (var p in r.GetProperty("avatars").EnumerateObject()) Avatars[p.Name] = p.Value.GetInt32();
            foreach (var p in r.GetProperty("weapons").EnumerateObject()) Weapons[p.Name] = p.Value.GetInt32();
            foreach (var p in r.GetProperty("disks").EnumerateObject()) Disks[p.Name] = p.Value.GetInt32();
            foreach (var h in r.GetProperty("hadal").EnumerateArray()) Hadal.Add((h.GetProperty("name").GetString()!, h.GetProperty("type").GetString()!));
            foreach (var t in r.GetProperty("stats").EnumerateArray())
                Stats.Add(new Stat(t.GetProperty("name").GetString()!, t.GetProperty("id").GetInt32(), t.GetProperty("slots").EnumerateArray().Select(x => x.GetInt32()).ToArray(),
                    t.GetProperty("main").ValueKind == JsonValueKind.Null ? null : t.GetProperty("main").GetInt32(), t.GetProperty("sub").ValueKind == JsonValueKind.Null ? null : t.GetProperty("sub").GetInt32()));
            foreach (var p in r.GetProperty("spreads").EnumerateArray())
                Spreads.Add(new Spread(p.GetProperty("name").GetString()!, p.GetProperty("set4").GetString()!, p.GetProperty("set2").GetString()!, p.GetProperty("slot4").GetString()!,
                    p.GetProperty("slot5").GetString()!, p.GetProperty("slot6").GetString()!, p.GetProperty("weights").EnumerateObject().ToDictionary(w => w.Name, w => w.Value.GetInt32())));
        }
        catch { }
    }
    public static Stat Find(string name) => Stats.FirstOrDefault(s => s.Name == name);
    public static IEnumerable<string> MainsFor(int slot) => Stats.Where(s => s.Main.HasValue && s.Slots.Contains(slot)).Select(s => s.Name);
    public static IEnumerable<string> Subs() => Stats.Where(s => s.Sub.HasValue).Select(s => s.Name);
}

/// <summary>Plain text on the window's backdrop: a heading or a quiet caption.</summary>
sealed class Caption : GlassControl
{
    public bool Strong, Accent, Wrap;public float GuiPointY=float.NaN,GuiSize=12;public Color? GuiColor; public float TextSize = 9.5f;
    public Caption(string text, bool strong = false) { Text = text; Strong = strong; Height = 22; }
    public override string Text { get => base.Text; set { base.Text = value; Invalidate(); } }
    protected override void Paint2(Graphics g)
    {
        if(Modern){var color=GuiColor??(Accent?UiAccent:Strong?UiText:UiDim);if(float.IsNaN(GuiPointY))GuiTheme.Label(g,Text,Strong?16:GuiSize,color,ClientRectangle,GuiScale.Dpi(DeviceDpi),Strong);else GuiTheme.PointText(g,Text,GuiSize,color,new(0,GuiPointY*S),GuiScale.Dpi(DeviceDpi),Strong);return;}
        TextRenderer.DrawText(g, Text, F(Strong ? 11f : TextSize, Strong ? FontStyle.Bold : FontStyle.Regular), new Rectangle(0, 0, Width, Height),
            Accent ? UiAccent : Strong ? UiText : UiDim, Wrap ? TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix : TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>A glass drop-down: shows the current choice and opens a dark menu of the others.</summary>
sealed class Choice : GlassControl
{
    public readonly List<string> Items = new();
    string selected = ""; bool hot;
    public string Placeholder = "Choose…", Prefix = ""; public bool AllowCustom,GuiPlain;public float GuiPointY=float.NaN;
    public event Action Changed;
    public string Selected { get => selected; set { if (value == selected) return; selected = value ?? ""; Invalidate(); Changed?.Invoke(); } }
    public Choice() { Height = 32; Cursor = Cursors.Hand; }
    protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(Modern&&(e.KeyCode is Keys.Enter or Keys.Space or Keys.Down)){PickPopup.Open(this,Items,selected,v=>Selected=v);e.Handled=true;}}
    public void SetItems(IEnumerable<string> items, string keep = null)
    {
        Items.Clear(); Items.AddRange(items);
        var want = keep ?? selected;
        selected = Items.Contains(want) ? want : (Items.Count > 0 ? Items[0] : "");
        Invalidate();
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || Items.Count == 0) return;
        PickPopup.Open(this, Items, selected, v => Selected = v);
    }
    protected override void Paint2(Graphics g)
    {
        if(Modern&&GuiPlain){if(float.IsNaN(GuiPointY))GuiTheme.Label(g,selected.Length>0?selected:Placeholder,12,GuiTheme.Dim,ClientRectangle,GuiScale.Dpi(DeviceDpi));else GuiTheme.PointText(g,selected.Length>0?selected:Placeholder,12,GuiTheme.Dim,new(0,GuiPointY*S),GuiScale.Dpi(DeviceDpi));return;}
        var r = new RectangleF(1, 1, Width - 2, Height - 2);
        if(Modern)GuiTheme.Card(g,new RectangleF(0,0,Width,Height),UiField,8*S);else{Theme.Fill(g, r, 8 * S, UiField); Theme.Glass(g, r, 8 * S, fill: hot ? 10 : 4, lift: 0);}
        int px = (int)(12 * S);
        if(Modern){GuiTheme.Label(g,selected.Length>0?selected:Placeholder,14,GuiTheme.Text,new(px,0,Width-px-12*S,Height),GuiScale.Dpi(DeviceDpi));return;}
        if (Prefix.Length > 0 && selected.Length > 0) { int pw = Measure(Prefix + "  ", F(9f)); TextRenderer.DrawText(g, Prefix, F(9f), new Rectangle(px, 0, pw, Height), UiFaint, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix); px += pw; }
        TextRenderer.DrawText(g, selected.Length > 0 ? selected : Placeholder, Modern?GuiTheme.Font(14,GuiScale.Dpi(DeviceDpi)):F(10f), new Rectangle(px, 0, Width - px - (int)(30 * S), Height), selected.Length > 0 ? UiText : UiFaint,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        if(Modern)return;
        float cx = Width - 18 * S, cy = Height / 2f;
        using var pen = new Pen(UiDim, 1.6f * S) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        g.DrawLines(pen, new[] { new PointF(cx - 4 * S, cy - 2 * S), new PointF(cx, cy + 2 * S), new PointF(cx + 4 * S, cy - 2 * S) });
    }
}

/// <summary>The list that opens under a Choice: large rows, a search box for long lists, closes on a pick, Esc or a click elsewhere.</summary>
sealed class PickPopup : Form
{
    readonly ListBox list = new(); readonly GuiTextBox filter = new(); readonly List<string> all; readonly Action<string> chosen; readonly int rowH; readonly Font font;
    static PickPopup open;
    int hover = -1;
    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string list);

    public static void Open(GlassControl owner, List<string> items, string selected, Action<string> chosen)
    {
        open?.Close();
        float s = GuiScale.Dpi(owner.DeviceDpi) / 96f;
        var p = new PickPopup(items, selected, chosen, s, Math.Max(owner.Width, (int)(340 * s)), GuiScale.Dpi(owner.DeviceDpi),owner.Modern,owner is Choice ch&&ch.AllowCustom);
        var at = owner.PointToScreen(new Point(0, owner.Height + 2)); var wa = Screen.FromControl(owner).WorkingArea;
        if (at.Y + p.Height > wa.Bottom) at.Y = Math.Max(wa.Top, owner.PointToScreen(Point.Empty).Y - p.Height - 2);
        p.Location = new Point(Math.Min(at.X, wa.Right - p.Width), at.Y);
        open = p; p.Show(owner.FindForm());
    }

    PickPopup(List<string> items, string selected, Action<string> chosen, float s, int width, int dpi, bool modern,bool allowCustom)
    {
        all = items; this.chosen = chosen; filter.ModernCue=modern; font = modern?GuiTheme.Font(14,dpi):Theme.Font(11.5f, FontStyle.Regular, dpi); rowH = (int)(40 * s);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = (modern?GuiTheme.Surface:Color.FromArgb(40, 40, 43)); TopMost = true;
        int fh = items.Count > 12 || allowCustom ? (int)(44 * s) : 0, rows = Math.Min(items.Count, 11);
        ClientSize = new Size(width, fh + rows * rowH + (int)(8 * s));
        if (fh > 0)
        {
            filter.BorderStyle = BorderStyle.None; filter.BackColor = modern?GuiTheme.Field:Color.FromArgb(54, 54, 58); filter.ForeColor = modern?GuiTheme.Text:Theme.Text; filter.Font = font; filter.PlaceholderText = "Search";
            filter.SetBounds((int)(10 * s), (int)(8 * s), width - (int)(20 * s), (int)(28 * s)); Controls.Add(filter);
            filter.TextChanged += (_, _) => Fill(filter.Text);
            filter.KeyDown += (_, e) => { if (e.KeyCode == Keys.Down && list.Items.Count > 0) { list.Focus(); if (list.SelectedIndex < 0) list.SelectedIndex = 0; e.Handled = true; } else if(e.KeyCode==Keys.Enter&&allowCustom&&int.TryParse(filter.Text.Trim(),out var customId)){if(customId>0)Pick(filter.Text.Trim());e.Handled=e.SuppressKeyPress=true;} else if (e.KeyCode == Keys.Enter && list.Items.Count > 0) { Pick(list.SelectedIndex >= 0 ? (string)list.SelectedItem : (string)list.Items[0]); e.Handled = e.SuppressKeyPress = true; } };
        }
        list.BorderStyle = BorderStyle.None; list.BackColor = BackColor; list.ForeColor = Theme.Text; list.Font = font; list.DrawMode = DrawMode.OwnerDrawFixed; list.ItemHeight = rowH; list.IntegralHeight = false;
        list.SetBounds(0, fh + (int)(4 * s), width, rows * rowH + (int)(4 * s)); Controls.Add(list);
        list.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return; var text = (string)list.Items[e.Index]; bool sel = e.Index == hover || (hover < 0 && (e.State & DrawItemState.Selected) != 0), cur = text == selected;
            using (var b = new SolidBrush(sel ? Color.FromArgb(72, 72, 78) : BackColor)) e.Graphics.FillRectangle(b, e.Bounds);
            if(modern){GuiRaster.WithSurface(e.Graphics,list,e.Bounds,sel?Color.FromArgb(72,72,78):BackColor,g=>GuiTheme.Label(g,text,14,cur?GuiTheme.Accent:GuiTheme.Text,new(14*s,0,e.Bounds.Width-28*s,e.Bounds.Height),dpi));return;}
            TextRenderer.DrawText(e.Graphics, text, font, new Rectangle(e.Bounds.X + (int)(14 * s), e.Bounds.Y, e.Bounds.Width - (int)(28 * s), e.Bounds.Height), cur ? (modern?GuiTheme.Accent:Theme.Accent) : (modern?GuiTheme.Text:Theme.Text), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        };
        list.MouseMove += (_, e) => { int i = list.IndexFromPoint(e.Location); if (i != hover) { hover = i; list.Invalidate(); } };
        list.MouseLeave += (_, _) => { if (hover != -1) { hover = -1; list.Invalidate(); } };
        list.MouseClick += (_, e) => { int i = list.IndexFromPoint(e.Location); if (i >= 0) Pick((string)list.Items[i]); };
        list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && list.SelectedItem != null) { Pick((string)list.SelectedItem); e.Handled = true; } };
        Fill(""); if (selected.Length > 0 && list.Items.Contains(selected)) list.SelectedItem = selected;
        Deactivate += (_, _) => Close(); FormClosed += (_, _) => { if (open == this) open = null; };
        KeyPreview = true; KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        Shown += (_, _) => { try { SetWindowTheme(list.Handle, "DarkMode_Explorer", null); } catch { } if (fh > 0) filter.Focus(); else list.Focus(); };
    }
    void Fill(string q)
    {
        q = (q ?? "").Trim(); list.BeginUpdate(); list.Items.Clear();
        foreach (var it in all) if (q.Length == 0 || it.Contains(q, StringComparison.OrdinalIgnoreCase)) list.Items.Add(it);
        list.EndUpdate(); if (list.Items.Count > 0 && q.Length > 0) list.SelectedIndex = 0;
    }
    void Pick(string v) { Close(); chosen(v); }
    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); using var pen = new Pen(Color.FromArgb(80, 80, 86)); e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); }
    protected override bool ShowWithoutActivation => false;
}

/// <summary>The newest messages from the commands, at the bottom of the tab.</summary>
sealed class LogBox : GlassControl
{
    readonly List<(string text, Color color)> lines = new();
    public void Add(string text, Color color)
    {
        foreach (var l in text.Replace("\r", "").Split('\n')) if (l.Length > 0) lines.Add((l, color));
        if (lines.Count > 200) lines.RemoveRange(0, lines.Count - 200);
        Invalidate();
    }
    protected override void Paint2(Graphics g)
    {
        if(Modern){GuiTheme.Card(g,new(0,0,Width,Height),GuiTheme.Surface,10*S);GuiTheme.PointText(g,"COMMAND ACTIVITY",11,GuiTheme.Dim,new(20*S,16*S),GuiScale.Dpi(DeviceDpi),true);GuiTheme.PointText(g,lines.Count>0?lines[^1].text:"Ready for your next command.",13,lines.Count>0?lines[^1].color:GuiTheme.Good,new(20*S,48*S),GuiScale.Dpi(DeviceDpi));return;}
        var r = new RectangleF(1, 1, Width - 2, Height - 2);
        Theme.Fill(g, r, 10 * S, Color.FromArgb(22, 22, 24)); Theme.Glass(g, r, 10 * S, fill: 3, lift: 0);
        int lh = (int)(19 * S), room = Math.Max(1, (Height - (int)(16 * S)) / lh), first = Math.Max(0, lines.Count - room), y = (int)(8 * S);
        if (lines.Count == 0) TextRenderer.DrawText(g, "Commands you run show up here.", F(9.5f), new Rectangle((int)(14 * S), y, Width, lh), UiFaint, TextFormatFlags.Left | TextFormatFlags.NoPadding);
        for (int i = first; i < lines.Count; i++, y += lh)
            TextRenderer.DrawText(g, lines[i].text, F(9.5f), new Rectangle((int)(14 * S), y, Width - (int)(28 * S), lh), lines[i].color, TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>A portrait with the picked name and a line under it.</summary>
sealed class Badge : GlassControl
{
    public Bitmap Image; public string Title = "", Sub = "", GuiPortraitKey = "";
    protected override void Paint2(Graphics g)
    {
        if(Modern){if(Image!=null&&!GuiPortraits.Draw(g,GuiPortraitKey,86,PointF.Empty,GuiScale.Dpi(DeviceDpi)))g.DrawImage(Image,new RectangleF(0,0,86*S,86*S));GuiTheme.PointText(g,Title,26,GuiTheme.Text,new(108*S,12*S),GuiScale.Dpi(DeviceDpi),true);GuiTheme.PointText(g,Sub,13,GuiTheme.Dim,new(108*S,51*S),GuiScale.Dpi(DeviceDpi));return;}
        float size = Math.Min(Height, 84 * S);
        var box = new RectangleF(1, (Height - size) / 2, size, size);
        Theme.Fill(g, box, 14 * S, UiField);
        if (Image != null)
        {
            var st = g.Save(); using (var clip = Theme.Round(box, 14 * S)) g.SetClip(clip, CombineMode.Intersect);
            float k = Math.Min((box.Width - 8 * S) / Image.Width, (box.Height - 8 * S) / Image.Height), iw = Image.Width * k, ih = Image.Height * k;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(Image, new RectangleF(box.X + (box.Width - iw) / 2, box.Y + (box.Height - ih) / 2, iw, ih)); g.Restore(st);
        }
        using (var rim = new Pen(Theme.White(40), 1f)) using (var rp = Theme.Round(box, 14 * S)) g.DrawPath(rim, rp);
        float tx = box.Right + 16 * S;
        TextRenderer.DrawText(g, Title, F(14f, FontStyle.Bold), new Rectangle((int)tx, (int)(Height / 2f - 26 * S), Width - (int)tx, (int)(28 * S)), UiText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, Sub, F(9.5f), new Rectangle((int)tx, (int)(Height / 2f + 4 * S), Width - (int)tx, (int)(22 * S)), UiDim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>The picture being read, fitted into a rounded box; empty, it says what to do.</summary>
sealed class PictureBox2 : GlassControl
{
    public Bitmap Image; public string Hint = "";
    protected override void Paint2(Graphics g)
    {
        var box = new RectangleF(1, 1, Width - 2, Height - 2);
        if(Modern)GuiTheme.Card(g,new RectangleF(0,0,Width,Height),Color.FromArgb(23,26,35),12*S);else{Theme.Fill(g, box, 12 * S, UiField); Theme.Glass(g, box, 12 * S, fill: 3, lift: 0);}
        if (Image == null)
        {
            if(Modern){GuiTheme.PointText(g,"Drop a disc screenshot here",19,GuiTheme.Text,new(66*S,144*S),GuiScale.Dpi(DeviceDpi),true);GuiTheme.PointText(g,"Or import your discs from HoYoLAB",13,GuiTheme.Dim,new(62*S,183*S),GuiScale.Dpi(DeviceDpi));return;}
            TextRenderer.DrawText(g, Hint, F(10f), new Rectangle((int)(16 * S), 0, Width - (int)(32 * S), Height), UiFaint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }
        var st = g.Save(); using (var clip = Theme.Round(box, 12 * S)) g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
        float k = Math.Min((box.Width - 12 * S) / Image.Width, (box.Height - 12 * S) / Image.Height), iw = Image.Width * k, ih = Image.Height * k;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(Image, new RectangleF(box.X + (box.Width - iw) / 2, box.Y + (box.Height - ih) / 2, iw, ih)); g.Restore(st);
    }
}

/// <summary>A light and a line: whether the game server is running, and whether rmctl was found.</summary>
sealed class ServerChip : GlassControl
{
    public bool Running,CompactLabel; string text = "";
    public void Set(bool running, string t) { if (running == Running && t == text) return; Running = running; text = t; Invalidate(); }
    protected override void Paint2(Graphics g)
    {
        if(Modern&&CompactLabel){GuiTheme.PointText(g,Running?"● Server ready":"● Server offline",12,Running?GuiTheme.Good:GuiTheme.Dim,new(0,6*S),GuiScale.Dpi(DeviceDpi));return;}
        if(Modern){var c=Running?GuiTheme.Good:GuiTheme.Dim;GuiTheme.Fill(g,new(0,Height/2f-3*S,6*S,6*S),3*S,c);GuiTheme.Label(g,CompactLabel?(Running?"Server ready":"Server offline"):text.ToUpperInvariant(),12,c,new(16*S,0,Width-16*S,Height),GuiScale.Dpi(DeviceDpi),!CompactLabel);return;}
        var color = Running ? Theme.Good : UiFaint;
        using (var glow = new SolidBrush(Theme.A(color, Running ? 70 : 30))) g.FillEllipse(glow, 0, Height / 2f - 7 * S, 14 * S, 14 * S);
        using (var b = new SolidBrush(color)) g.FillEllipse(b, 3.5f * S, Height / 2f - 3.5f * S, 7 * S, 7 * S);
        TextRenderer.DrawText(g, text, F(9.5f), new Rectangle((int)(24 * S), 0, Math.Max(0, Width - (int)(24 * S)), Height), Running ? UiText : UiDim,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>
/// The CTL tab: change an agent's mindscape (level is always 60), give W-Engines and drive discs (one disc, or a whole set from an agent's preset),
/// and open Hadal entrances, by sending commands to the running game server through rmctl.exe. Every id can also be typed in by hand,
/// so things the built-in lists don't know about yet still work.
/// </summary>
sealed partial class CtlTab : GlassControl
{
    readonly string settingsFile = Path.Combine(AppContext.BaseDirectory, "livemeter-ctl.txt");
    string rmctl = "", uid = "666", serverFolder = "";
    internal string ControlPath => rmctl;
    internal string PlayerUid { get => uid; set => uidBox.Box.Text = value; }
    internal event Action TargetChanged;
    internal bool IsServerRunning => ServerRunning();
    internal string ChooseControlFolder() => Browse();
    int P(float v) => (int)(v * S);

    readonly Segment pages = new("Mindscape", "W-Engine", "Disc", "Hadal", "Potential", "Unlock");
    readonly ServerChip status = new(); readonly Caption uidCap = new("Player UID") { TextSize = 9f };
    readonly Pill browse = new("Server folder…"), kick = new("Kick player");
    readonly Field uidBox = new("666");
    readonly LogBox log = new();
    readonly List<Control>[] pageControls = { new(), new(), new(), new(), new(), new() };
    int page;

    static Field IdField(string hint) => new(hint);

    // mindscape
    readonly Field agentSearch = new("Search agents"); readonly Table agentTable = new(new Col("AGENT", 0, true), new Col("ID", 70)) { Empty = "No agent matches", BoldFirst = true, Clickable = true };
    readonly Badge agentBadge = new(); readonly Caption mindCap = new("Mindscape"), agentIdCap = new("Agent id  (type any id, even one that isn't in the list)");
    readonly Segment mind = new("M0", "M1", "M2", "M3", "M4", "M5", "M6") { Selected = 6 };
    readonly Field agentId = IdField("agent id");
    readonly Pill applyMind = new("Apply  (level 60)");
    string agentName = "";
    // weapon
    readonly Field weaponSearch = new("Search W-Engines"); readonly Table weaponTable = new(new Col("W-ENGINE", 0, true), new Col("ID", 80)) { Empty = "No W-Engine matches", BoldFirst = true, Clickable = true };
    readonly Badge weaponBadge = new(); readonly Caption weaponLvlCap = new("Level"), phaseCap = new("Overclock"), modInfo = new("") { TextSize = 9f }, weaponIdCap = new("W-Engine id  (type any id, even one that isn't in the list)");
    readonly Segment weaponLevel = new("0", "10", "20", "30", "40", "50", "60") { Selected = 6 }, phase = new("1", "2", "3", "4", "5");
    readonly Field weaponId = IdField("item id");
    readonly Pill giveWeapon = new("Give W-Engine");
    string weaponName = "";
    // disc
    readonly Segment discMode = new("One disc", "Full set", "Copy set");
    readonly Field setSearch = new("Search disc sets"); readonly Table setTable = new(new Col("DISC SET", 0, true), new Col("ID", 70)) { Empty = "No set matches", BoldFirst = true, Clickable = true };
    readonly Badge setBadge = new();
    readonly Caption slotCap = new("Slot"), dLevelCap = new("Level"), mainCap = new("Main stat"), subCap = new("Substats   (rolls: 1 is just the starting roll, 2 is +1 in game)"), setIdCap = new("Disc set id  (type any id)");
    readonly Segment slot = new("1", "2", "3", "4", "5", "6"), discLevel = new("5", "10", "15") { Selected = 2 };
    readonly Choice mainStat = new();
    readonly Field setId = IdField("set id");
    readonly Choice[] subStat = new Choice[4]; readonly Segment[] subRolls = new Segment[4];
    readonly Pill makeDisc = new("Make disc");
    string discSet = "";
    // full set
    readonly Choice preset = new() { Placeholder = "Pick an agent's preset", Prefix = "Preset" }, set4 = new() { Placeholder = "4-piece set", Prefix = "4-piece" }, set2 = new() { Placeholder = "2-piece set", Prefix = "2-piece" };
    readonly Field set4Id = IdField("or set id"), set2Id = IdField("or set id");
    readonly Choice[] mains = { new() { Prefix = "Slot 4" }, new() { Prefix = "Slot 5" }, new() { Prefix = "Slot 6" } };
    readonly Caption presetCap = new("Preset fills the sets, main stats and substats"), mainsCap = new("Main stats"), fLevelCap = new("Level"), totalA = new("", true) { TextSize = 10f }, totalB = new("") { TextSize = 9.5f, Wrap = true };
    readonly Segment fullLevel = new("5", "10", "15") { Selected = 2 };
    readonly Table planTable = new(new Col("DISC AND SUBSTATS", 0, true)) { Empty = "Pick a preset to see the six discs", BoldFirst = false };
    readonly Pill makeSet = new("Make all 6 discs");
    readonly List<(string main, List<(string stat, int rolls)> subs)> plan = new();
    // copy set (read a picture of six discs)
    readonly Pill scanOpen = new("Open picture"), scanPaste = new("Paste picture"), scanMake = new("Make these discs"), scanHoyo = new("From HoYoLAB");
    readonly PictureBox2 scanPic = new() { Hint = "Open a picture of the six discs, paste one, or drag it here" };
    readonly Caption scanState = new("Pick or drop a screenshot of the six discs", true) { TextSize = 10f };
    readonly Caption scanNote = new("") { TextSize = 9.5f, Wrap = true };
    readonly Table scanTable = new(new Col("DISCS READ  (click one to correct it)", 0, true)) { Empty = "Nothing read yet", BoldFirst = false, Clickable = true };
    readonly Caption edTitle = new("", true) { TextSize = 10f, Wrap = true }, edSubCap = new("Substats  (rolls: 1 is just the starting roll, shown as no + in game; 2 is +1)");
    readonly Choice edSet = new() { Prefix = "Set" }, edMain = new() { Prefix = "Main stat" }; readonly Choice[] edSub = new Choice[4]; readonly Segment[] edRolls = new Segment[4]; readonly Segment edLevel = new("5", "10", "15");
    readonly List<ScannedDisc> scanned = new(); int scanSel = -1; bool loadingEd;
    // hadal
    readonly Table hadalTable = new(new Col("ENTRANCE", 0, true), new Col("TYPE", 200, true, priority: 5)) { Empty = "", BoldFirst = true, Clickable = true };
    readonly Caption hadalPick = new("Pick an entrance", true), zoneCap = new("Zone id");
    readonly Field zoneBox = new("e.g. 1");
    readonly Pill setHadal = new("Set entrance");
    readonly Caption hadalHint = new("Other zone ids can be found at https://endgame.moe/") { Accent = true, Cursor = Cursors.Hand };
    int hadalIndex = -1;

    public CtlTab()
    {
        BackColor = Theme.Bg; Visible = false;
        LoadSettings();
        foreach (Control c in new Control[] { pages, status, uidCap, browse, kick, uidBox, log }) Controls.Add(c);
        Reg(0, agentSearch, agentTable, agentBadge, mindCap, mind, agentIdCap, agentId, applyMind);
        Reg(1, weaponSearch, weaponTable, weaponBadge, weaponLvlCap, weaponLevel, phaseCap, phase, modInfo, weaponIdCap, weaponId, giveWeapon);
        Reg(2, discMode, setSearch, setTable, setBadge, slotCap, slot, dLevelCap, discLevel, mainCap, mainStat, subCap, makeDisc, setIdCap, setId,
            presetCap, preset, set4, set4Id, set2, set2Id, mainsCap, mains[0], mains[1], mains[2], fLevelCap, fullLevel, totalA, totalB, planTable, makeSet,
            scanOpen, scanPaste, scanHoyo, scanMake, scanPic, scanState, scanNote, scanTable, edTitle, edSubCap, edSet, edMain, edLevel);
        for (int i = 0; i < 4; i++)
        {
            subStat[i] = new Choice { Placeholder = "(none)" }; subRolls[i] = new Segment("0", "1", "2", "3", "4", "5", "6");
            Reg(2, subStat[i], subRolls[i]);
        }
        for (int i = 0; i < 4; i++) { edSub[i] = new Choice { Placeholder = "(none)" }; edRolls[i] = new Segment("0", "1", "2", "3", "4", "5", "6"); Reg(2, edSub[i], edRolls[i]); }
        Reg(3, hadalTable, hadalPick, zoneCap, zoneBox, setHadal, hadalHint);
        InitializeAgentAdmin();
        InitializeLoadoutImport();
        foreach (var c in Controls.Cast<Control>().ToList()) c.BackColor = Theme.Bg;

        uidBox.Box.Text = uid; uidBox.Box.TextChanged += (_, _) => { uid = uidBox.Box.Text.Trim(); SaveSettings(); TargetChanged?.Invoke(); };
        pages.SelectedChanged += (_, _) => ShowPage(pages.Selected);
        browse.Click += (_, _) => Browse();
        kick.Click += (_, _) => { if (Uid(out var u)) Run("kick-player", u); };

        // mindscape
        FillAgents(""); agentSearch.Box.TextChanged += (_, _) => FillAgents(agentSearch.Box.Text);
        agentTable.RowClicked += i => { if (agentTable.TagAt(i) is string n) { agentName = n; agentId.Box.Text = CtlData.Avatars[n].ToString(); FillAgents(agentSearch.Box.Text); } };
        agentId.Box.TextChanged += (_, _) => ShowAgent();
        applyMind.Click += (_, _) =>
        {
            if (!Uid(out var u)) return; if (!int.TryParse(agentId.Box.Text.Trim(), out var id) || id <= 0) { Err("pick an agent, or type an agent id"); return; }
            // mindscape, level 60 at promotion 6, then every skill to its max (core 7, the rest 12)
            var a = id.ToString();
            var cmds = new List<string[]> {
                new[] { "mod-avatar-meta", "talents", u, a, mind.Selected.ToString() },
                new[] { "mod-avatar-meta", "rank", u, a, "6" },
                new[] { "mod-avatar-meta", "level", u, a, "60" } };
            for (var s = 0; s < 7; s++) cmds.Add(new[] { "mod-avatar-meta", "skill_level", u, a, s.ToString(), s == 5 ? "7" : "12" });
            RunAll(cmds);
        };
        ShowAgent();
        // weapon
        FillWeapons(""); weaponSearch.Box.TextChanged += (_, _) => FillWeapons(weaponSearch.Box.Text);
        weaponTable.RowClicked += i => { if (weaponTable.TagAt(i) is string n) { weaponName = n; weaponId.Box.Text = CtlData.Weapons[n].ToString(); FillWeapons(weaponSearch.Box.Text); } };
        weaponId.Box.TextChanged += (_, _) => ShowWeapon();
        weaponLevel.SelectedChanged += (_, _) => ShowWeapon();
        giveWeapon.Click += (_, _) =>
        {
            if (!Uid(out var u)) return; if (!int.TryParse(weaponId.Box.Text.Trim(), out var id) || id <= 0) { Err("pick a W-Engine, or type an item id"); return; }
            Run("create-weapon", u, id.ToString(), WeaponLevel().ToString(), ModLevel().ToString(), (phase.Selected + 1).ToString());
        };
        ShowWeapon();
        // disc
        discMode.SelectedChanged += (_, _) => {LayoutAll();LayoutExtentChanged?.Invoke();};
        FillSets(""); setSearch.Box.TextChanged += (_, _) => FillSets(setSearch.Box.Text);
        setTable.RowClicked += i => { if (setTable.TagAt(i) is string n) { discSet = n; setId.Box.Text = CtlData.Disks[n].ToString(); FillSets(setSearch.Box.Text); } };
        setId.Box.TextChanged += (_, _) => ShowSet();
        slot.SelectedChanged += (_, _) => mainStat.SetItems(CtlData.MainsFor(slot.Selected + 1));
        mainStat.SetItems(CtlData.MainsFor(1));
        for (int i = 0; i < 4; i++) { subStat[i].SetItems(new[] { "(none)" }.Concat(CtlData.Subs())); subStat[i].Selected = "(none)"; }
        makeDisc.Click += (_, _) => MakeDisc();
        ShowSet();
        // copy set
        edSet.SetItems(CtlData.Disks.Keys); edLevel.Selected = 2;
        scanOpen.Click += (_, _) => OpenPicture();
        scanPaste.Click += (_, _) => PastePicture();
        scanMake.Click += (_, _) => MakeScanned();
        scanHoyo.Click += (_, _) => FromHoyo();
        scanTable.RowClicked += i => SelectScanned(i);
        edSet.Changed += EditChanged; edMain.Changed += EditChanged; edLevel.SelectedChanged += (_, _) => EditChanged();
        for (int i = 0; i < 4; i++) { edSub[i].SetItems(new[] { "(none)" }.Concat(CtlData.Subs())); edSub[i].Selected = "(none)"; edSub[i].Changed += EditChanged; edRolls[i].SelectedChanged += (_, _) => EditChanged(); }
        foreach (var c in new Control[] { this, scanPic, scanTable }) { c.AllowDrop = true; c.DragEnter += PictureDragEnter; c.DragDrop += PictureDrop; }
        // full set
        preset.SetItems(CtlData.Spreads.Select(s => s.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase)); preset.Selected = "";
        set4.SetItems(CtlData.Disks.Keys); set2.SetItems(CtlData.Disks.Keys);
        for (int i = 0; i < 3; i++) mains[i].SetItems(CtlData.MainsFor(4 + i));
        preset.Changed += ApplyPreset; set4.Changed += () => { set4Id.Box.Text = ""; RebuildPlan(); }; set2.Changed += () => { set2Id.Box.Text = ""; RebuildPlan(); }; foreach (var m in mains) m.Changed += RebuildPlan;
        makeSet.Click += (_, _) => MakeSet();
        RebuildPlan();
        // hadal
        FillHadal(-1);
        hadalTable.RowClicked += i => { hadalIndex = i; hadalPick.Text = CtlData.Hadal[i].name; FillHadal(i); Invalidate(); };
        hadalHint.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("https://endgame.moe/") { UseShellExecute = true }); } catch { } };
        setHadal.Click += (_, _) =>
        {
            if (hadalIndex < 0) { Err("pick an entrance from the list"); return; }
            if (!uint.TryParse(zoneBox.Box.Text.Trim(), out _)) { Err("zone id must be a number"); return; }
            Run("mod-hadal-entrance", CtlData.Hadal[hadalIndex].type, zoneBox.Box.Text.Trim());
        };
        foreach(var button in new[]{applyMind,giveWeapon,makeDisc,makeSet,scanMake,setHadal})button.Primary=true;
        InitializeConceptControls();ShowPage(0); UpdateStatus();
        var poll = new System.Windows.Forms.Timer { Interval = 2000 };
        poll.Tick += (_, _) => { if (Visible) UpdateStatus(); };
        poll.Start();
        VisibleChanged += (_, _) => { if (Visible) UpdateStatus(); };
    }

    public string GuiTitle => page switch{0=>"Agent mindscapes",1=>"W-Engine library",2=>correcting?"Disc workshop / correct a disc":"Disc workshop",4=>"Agent Potential",5=>"Unlock agents",_=>"Hadal entrance"};
    public event Action LayoutExtentChanged;
    public int MinimumLayoutWidth => CompactGui?0:1146;
    public int MinimumLayoutHeight => CompactGui?(page==2?(discMode.Selected==0?620:correcting?950:discMode.Selected==1?930:840):page is 3 or 4?340:234):788;
    Rectangle editorFrame;
    protected override void Paint2(Graphics g)
    {
        if(!Modern)return;
        PaintConcept(g);
    }
    void Reg(int pg, params Control[] cs) { foreach (var c in cs) { pageControls[pg].Add(c); Controls.Add(c); } }
    void FillHadal(int sel) => hadalTable.SetRows(CtlData.Hadal.Select((h, i) => new Row { Bar = -1, Cells = new[] { h.name, h.type }, Tag = i, Dot = i == sel, Color = UiAccent }).ToList());

    protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutAll(); }
    protected override void OnScale() => LayoutAll();
    public void ShowPage(int i) { page = Math.Clamp(i, 0, 5); if (pages.Selected != page) { pages.Selected = page; return; } if(page is 0 or 4 or 5)FillAgents(agentSearch.Box.Text); LayoutAll(); LayoutExtentChanged?.Invoke(); }

    // ---------- layout ----------
    void LayoutAll()
    {
        if (Width < 50 || Height < 50) return;
        if(Modern){LayoutConcept();return;}
        int gap = P(10), w = Width, y, h = P(36), fh = P(36);
        pages.SetBounds(0, 0, pages.TotalWidth, h);
        int x = w-P(16), row=P(60);
        kick.Width=kick.GetPreferredSize(Size.Empty).Width;kick.SetBounds(x-=kick.Width,row,kick.Width,P(36));x-=gap;
        browse.Width=browse.GetPreferredSize(Size.Empty).Width;browse.SetBounds(x-=browse.Width,row,browse.Width,P(36));x-=gap;
        importLoadout.Width=importLoadout.GetPreferredSize(Size.Empty).Width;importLoadout.SetBounds(x-=importLoadout.Width,row,importLoadout.Width,P(36));
        status.SetBounds(P(18),row,P(190),P(36));status.Visible=true;
        uidCap.SetBounds(P(230),row,P(76),P(36));uidBox.SetBounds(P(314),row,P(130),P(36));
        int logH = Math.Clamp(Height / 6, P(60), P(92)); log.SetBounds(0, Height - logH, w, logH);
        y = h + P(86); int bottom = Height - logH - gap, bodyH = Math.Max(P(120), bottom - y);

        foreach (var list in pageControls) foreach (var c in list) c.Visible = false;
        int left = Math.Min(P(360), (int)(w * 0.34)), rx = left + P(24), rw = Math.Max(P(200), w - rx);
        switch (page)
        {
            case 4:
            case 5:
                LayoutLegacyAgentAdmin(y, w);
                Show(page); break;
            case 0:
                agentSearch.SetBounds(0, y, left, P(34)); agentTable.SetBounds(0, y + P(42), left, bodyH - P(42));
                agentBadge.SetBounds(rx, y, rw, P(96));
                mindCap.SetBounds(rx, y + P(114), rw, P(22)); mind.SetBounds(rx, y + P(138), mind.TotalWidth, h);
                agentIdCap.SetBounds(rx, y + P(192), rw, P(22)); agentId.SetBounds(rx, y + P(216), Math.Min(P(220), rw), P(36));
                Place(applyMind, rx, y + P(274)); Show(0); break;
            case 1:
                weaponSearch.SetBounds(0, y, left, P(34)); weaponTable.SetBounds(0, y + P(42), left, bodyH - P(42));
                weaponBadge.SetBounds(rx, y, rw, P(96));
                weaponLvlCap.SetBounds(rx, y + P(114), rw, P(22)); weaponLevel.SetBounds(rx, y + P(138), weaponLevel.TotalWidth, h);
                modInfo.SetBounds(weaponLevel.Right + gap * 2, y + P(144), Math.Max(0, w - weaponLevel.Right - gap * 2), P(22));
                phaseCap.SetBounds(rx, y + P(192), rw, P(22)); phase.SetBounds(rx, y + P(216), phase.TotalWidth, h);
                weaponIdCap.SetBounds(rx, y + P(268), rw, P(22)); weaponId.SetBounds(rx, y + P(292), Math.Min(P(220), rw), P(36));
                Place(giveWeapon, rx, y + P(348)); Show(1); break;
            case 2:
                discMode.SetBounds(0, y, discMode.TotalWidth, h); int top = y + P(46);
                if (discMode.Selected == 0)
                {
                    setSearch.SetBounds(0, top, left, P(34)); setTable.SetBounds(0, top + P(42), left, bottom - top - P(42));
                    setBadge.SetBounds(rx, top - P(2), rw, P(56));
                    int r1 = top + P(62);
                    slotCap.SetBounds(rx, r1, P(120), P(22)); slot.SetBounds(rx, r1 + P(22), slot.TotalWidth, h);
                    int lx = rx + slot.TotalWidth + P(24);
                    dLevelCap.SetBounds(lx, r1, P(80), P(22)); discLevel.SetBounds(lx, r1 + P(22), discLevel.TotalWidth, h);
                    int ix = lx + discLevel.TotalWidth + P(24);
                    setIdCap.SetBounds(ix, r1, P(200), P(22)); setId.SetBounds(ix, r1 + P(22), Math.Min(P(130), Math.Max(P(80), w - ix)), P(36));
                    int r2 = r1 + P(66); int cw = Math.Max(P(200), Math.Min(P(340), rw - P(170)));
                    mainCap.SetBounds(rx, r2, rw, P(22)); mainStat.SetBounds(rx, r2 + P(24), cw, P(36));
                    Place(makeDisc, rx + cw + P(14), r2 + P(24)); makeDisc.Height = P(36);
                    int r3 = r2 + P(66);
                    subCap.SetBounds(rx, r3, rw, P(22));
                    for (int i = 0; i < 4; i++)
                    {
                        int sy = r3 + P(26) + i * P(44);
                        subStat[i].SetBounds(rx, sy, cw, P(36)); subRolls[i].SetBounds(rx + cw + P(12), sy, subRolls[i].TotalWidth, h);
                    }
                    foreach (var c in new Control[] { setSearch, setTable, setBadge, slotCap, slot, dLevelCap, discLevel, mainCap, mainStat, subCap, makeDisc, setIdCap, setId }) c.Visible = true;
                    for (int i = 0; i < 4; i++) subStat[i].Visible = subRolls[i].Visible = true;
                }
                else if (discMode.Selected == 1)
                {
                    int cw = Math.Min(P(330), (int)(w * 0.36)), idw = P(110);
                    presetCap.SetBounds(0, top, cw + idw + gap, P(22)); preset.SetBounds(0, top + P(24), cw, P(34));
                    set4.SetBounds(0, top + P(66), cw, P(34)); set4Id.SetBounds(cw + gap, top + P(66), idw, P(34));
                    set2.SetBounds(0, top + P(106), cw, P(34)); set2Id.SetBounds(cw + gap, top + P(106), idw, P(34));
                    mainsCap.SetBounds(0, top + P(152), cw, P(22));
                    for (int i = 0; i < 3; i++) mains[i].SetBounds(0, top + P(176) + i * P(42), cw, P(34));
                    int px = cw + idw + P(40);
                    totalA.SetBounds(px, top, w - px, P(26)); totalB.SetBounds(px, top + P(26), w - px, P(66));
                    planTable.SetBounds(px, top + P(98), w - px, bottom - top - P(98) - P(46));
                    Place(makeSet, px, bottom - P(38)); fLevelCap.SetBounds(makeSet.Right + P(28), bottom - P(31), P(50), P(22)); fullLevel.SetBounds(fLevelCap.Right + P(4), bottom - P(38), fullLevel.TotalWidth, h);
                    foreach (var c in new Control[] { presetCap, preset, set4, set4Id, set2, set2Id, mainsCap, mains[0], mains[1], mains[2], fLevelCap, fullLevel, totalA, totalB, planTable, makeSet }) c.Visible = true;
                }
                else
                {
                    int pw = Math.Min(P(300), (int)(w * 0.24));
                    Place(scanOpen, 0, top); Place(scanPaste, scanOpen.Right + gap, top); Place(scanHoyo, scanPaste.Right + gap, top);
                    scanPic.SetBounds(0, top + P(44), scanHoyo.Right, bottom - top - P(44));
                    int mx = scanHoyo.Right + P(24), tw = Math.Max(P(340), (int)((w - mx) * 0.5));
                    scanState.SetBounds(mx, top, w - mx, P(26)); scanNote.SetBounds(mx, top + P(28), w - mx, P(40));
                    int ty = top + P(74), th = Math.Min(bottom - ty - P(46), P(34) + 6 * P(40) + P(10));
                    scanTable.SetBounds(mx, ty, tw, th);
                    Place(scanMake, mx, bottom - P(38));
                    int ex = mx + tw + P(24), ew = Math.Max(P(240), w - ex), side = Math.Max(edLevel.TotalWidth, edRolls[0].TotalWidth) + P(12), ecw = Math.Clamp(ew - side, P(150), P(300));
                    edTitle.SetBounds(ex, ty, ew, P(44));
                    edSet.SetBounds(ex, ty + P(50), ecw, P(34)); edLevel.SetBounds(ex + ecw + P(12), ty + P(48), edLevel.TotalWidth, h);
                    edMain.SetBounds(ex, ty + P(92), ecw, P(34));
                    edSubCap.SetBounds(ex, ty + P(136), ew, P(22));
                    for (int i = 0; i < 4; i++) { int sy = ty + P(160) + i * P(40); edSub[i].SetBounds(ex, sy, ecw, P(34)); edRolls[i].SetBounds(ex + ecw + P(12), sy - P(2), edRolls[i].TotalWidth, h); }
                    foreach (var c in new Control[] { scanOpen, scanPaste, scanHoyo, scanMake, scanPic, scanState, scanNote, scanTable }) c.Visible = true;
                    bool picked = scanSel >= 0; foreach (var c in new Control[] { edTitle, edSubCap, edSet, edMain, edLevel }) c.Visible = picked;
                    for (int i = 0; i < 4; i++) edSub[i].Visible = edRolls[i].Visible = picked;
                }
                discMode.Visible = true; break;
            case 3:
                hadalTable.SetBounds(0, y, Math.Min(P(560), (int)(w * 0.6)), bodyH);
                int hx = hadalTable.Right + P(24), hw = Math.Max(P(160), w - hx);
                hadalPick.SetBounds(hx, y, hw, P(26)); zoneCap.SetBounds(hx, y + P(46), hw, P(22)); zoneBox.SetBounds(hx, y + P(70), Math.Min(P(180), hw), P(36));
                Place(setHadal, hx, y + P(130)); hadalHint.SetBounds(hx, y + P(182), hw, P(22)); Show(3); break;
        }
        editorFrame=page is 0 or 1 ? new Rectangle(rx-P(16),y-P(8),rw+P(16),bodyH+P(8)) : page==2&&discMode.Selected==0 ? new Rectangle(rx-P(16),y+P(40),rw+P(16),Math.Max(P(100),bodyH-P(40))) : Rectangle.Empty;
        foreach(Control control in Controls)if(control is GlassControl gc) {
            bool inEditor=editorFrame.Contains(new Point(control.Left+control.Width/2,control.Top+control.Height/2));
            bool inStatus=control.Top>=P(48)&&control.Bottom<=P(108);
            gc.GuiBackColor=inEditor||inStatus?GuiTheme.Surface:GuiTheme.Bg;gc.Invalidate();
        }
        Invalidate(true);
    }
    void Place(Pill p, int x, int y) { var sz = p.GetPreferredSize(Size.Empty); p.SetBounds(x, y, sz.Width, P(34)); }
    void Show(int pg) { foreach (var c in pageControls[pg]) c.Visible = true; }

    // ---------- pickers ----------
    static bool Match(string name, string q) => q.Length == 0 || name.Contains(q, StringComparison.OrdinalIgnoreCase);
    static string NameOf(IDictionary<string, int> map, int id) => map.FirstOrDefault(kv => kv.Value == id).Key;

    void FillAgents(string q)
    {
        q = (q ?? "").Trim();
        var agents = CtlData.Avatars.Where(a => page != 4 || CtlAgentCommands.PotentialMax.ContainsKey(a.Value));
        agentSearch.Box.PlaceholderText = $"Search {agents.Count()} agents";
        agentTable.SetRows(agents.Where(a => Match(a.Key, q)||Match(a.Value.ToString(),q)).Select(a => new Row { Bar = -1, Cells = new[] { a.Key, a.Value.ToString() }, Tag = a.Key, Lead = Portraits.For(a.Key), Dot = a.Key == agentName, Color = UiAccent }).ToList());
    }
    void ShowAgent()
    {
        string typed = agentId.Box.Text.Trim(); int id = int.TryParse(typed, out var v) ? v : 0;
        string known = id > 0 ? NameOf(CtlData.Avatars, id) : null;
        agentName = known ?? "";
        agentBadge.Image = known != null ? Portraits.For(known) : null; agentBadge.GuiPortraitKey = id > 0 ? id.ToString() : "";
        agentBadge.Title = known ?? (id > 0 ? "Agent " + id : "Pick an agent");
        agentBadge.Sub = known != null ? (Modern?"Agent ":"id ") + id : id > 0 ? "not in the list: sent as typed" : "from the list, or type an id below";
        if(conceptReady){syncConcept=true;compactAgent.Selected=known!=null?$"{known} · {id}":typed;syncConcept=false;}
        agentBadge.Invalidate();FillAgents(agentSearch.Box.Text);
    }

    void FillWeapons(string q)
    {
        q = (q ?? "").Trim();
        weaponTable.SetRows(CtlData.Weapons.Where(a => Match(a.Key, q)||Match(a.Value.ToString(),q)).Select(a => new Row { Bar = -1, Cells = new[] { a.Key, a.Value.ToString() }, Tag = a.Key, GuiTooltip=Portraits.Engine(a.Value)==null?a.Key+" — artwork unavailable":a.Key, Lead = Portraits.Engine(a.Value), Dot = a.Key == weaponName, Color = UiAccent }).ToList());
    }
    int WeaponLevel() => int.Parse(new[] { "0", "10", "20", "30", "40", "50", "60" }[weaponLevel.Selected]);
    int ModLevel() { int lv = WeaponLevel(); return lv <= 10 ? 0 : Math.Min((lv - 1) / 10, 5); }
    void ShowWeapon()
    {
        string typed = weaponId.Box.Text.Trim(); int id = int.TryParse(typed, out var v) ? v : 0;
        string known = id > 0 ? NameOf(CtlData.Weapons, id) : null;
        weaponName = known ?? "";
        weaponBadge.Image = id > 0 ? Portraits.Engine(id) : null; weaponBadge.GuiPortraitKey = id > 0 ? "w" + id : "";
        weaponBadge.Title = known ?? (id > 0 ? "W-Engine " + id : "Pick a W-Engine");
        weaponBadge.Sub = known != null ? "item id " + id : id > 0 ? "not in the list: sent as typed" : "from the list, or type an id below";
        if(conceptReady){syncConcept=true;compactWeapon.Selected=known!=null?$"{known} · {id}":typed;syncConcept=false;}
        weaponBadge.Invalidate(); modInfo.Text = $"modification level {ModLevel()}";FillWeapons(weaponSearch.Box.Text);
    }

    void FillSets(string q)
    {
        q = (q ?? "").Trim();
        setTable.SetRows(CtlData.Disks.Where(a => Match(a.Key, q)).Select(a => new Row { Bar = -1, Cells = new[] { a.Key, a.Value.ToString() }, Tag = a.Key, Lead = Portraits.Disc(a.Value), Dot = a.Key == discSet, Color = UiAccent }).ToList());
    }
    void ShowSet()
    {
        string typed = setId.Box.Text.Trim(); int id = int.TryParse(typed, out var v) ? v : 0;
        string known = id > 0 ? NameOf(CtlData.Disks, id) : null;
        if (known != null) discSet = known; else if (id > 0) discSet = "";
        setBadge.Image = id > 0 ? Portraits.Disc(id) : null; setBadge.GuiPortraitKey = id > 0 ? "d" + id : "";
        setBadge.Title = known ?? (id > 0 ? "Disc set " + id : "Pick a disc set");
        setBadge.Sub = known != null ? "set id " + id : id > 0 ? "not in the list: sent as typed" : "from the list, or type an id";
        if(conceptReady){syncConcept=true;setValue.Selected=known??typed;syncConcept=false;}
        setBadge.Invalidate();
    }

    // ---------- discs ----------
    /// <summary>The stat id and value for a drop-down choice; false and an error when the stat has no value there.</summary>
    bool Stat(Choice pick, bool main, out int id, out int value, out string error)
    {
        id = value = 0; error = null;
        var st = CtlData.Find(pick.Selected); if (st == null) return false;
        var v = main ? st.Main : st.Sub; if (v == null) { error = st.Name + " has no value as " + (main ? "a main stat" : "a substat"); return false; }
        id = st.Id; value = v.Value; return true;
    }
    List<string> Args(long diskId, int level, int mainIdV, int mainValV, IEnumerable<(int id, int value, int rolls)> subs)
    {
        var a = new List<string> { "create-equip", uid, diskId.ToString(), level.ToString(), "5", mainIdV.ToString(), mainValV.ToString(), "0" };
        foreach (var (sid, sval, rolls) in subs) { a.Add(sid.ToString()); a.Add(sval.ToString()); a.Add(rolls.ToString()); }
        return a;
    }
    void MakeDisc()
    {
        if (!Uid(out _)) return;
        if (!int.TryParse(setId.Box.Text.Trim(), out var set) || set <= 0) { Err("pick a disc set, or type a set id"); return; }
        if (!Stat(mainStat, true, out var mid, out var mval, out var err)) { Err(err ?? "pick a main stat"); return; }
        var subs = new List<(int, int, int)>();
        for (int i = 0; i < 4; i++)
        {
            if (subStat[i].Selected.Length == 0 || subStat[i].Selected == "(none)") continue;
            if (!Stat(subStat[i], false, out var sid, out var sval, out var e2)) { if (e2 != null) { Err(e2); return; } continue; }
            subs.Add((sid, sval, subRolls[i].Selected));
        }
        Run(Args(set * 100L + 40 + slot.Selected + 1, new[] { 5, 10, 15 }[discLevel.Selected], mid, mval, subs).ToArray());
    }

    void ApplyPreset()
    {
        var sp = CtlData.Spreads.FirstOrDefault(s => s.Name == preset.Selected); if (sp == null) return;
        if (CtlData.Disks.ContainsKey(sp.Set4)) set4.Selected = sp.Set4; if (CtlData.Disks.ContainsKey(sp.Set2)) set2.Selected = sp.Set2;
        set4Id.Box.Text = set2Id.Box.Text = "";
        foreach (var (c, name) in new[] { (mains[0], sp.Slot4), (mains[1], sp.Slot5), (mains[2], sp.Slot6) }) if (c.Items.Contains(name)) c.Selected = name;
        RebuildPlan();
    }

    CtlData.Stat MainForSlot(int slotNo)
    {
        if (slotNo <= 3) return CtlData.Stats.FirstOrDefault(s => s.Main.HasValue && s.Slots.Contains(slotNo));
        var n = mains[slotNo - 4].Selected; return n.Length == 0 ? null : CtlData.Find(n);
    }

    static readonly HashSet<string> flats = new() { "Flat HP", "Flat ATK", "Flat DEF", "Flat PEN" };
    static bool Counted(string stat) => !flats.Contains(stat);
    static string DiscLine(List<(string stat, int rolls)> subs)
    {
        var real = subs.Where(s => Counted(s.stat)).ToList(); var flat = subs.Where(s => !Counted(s.stat)).ToList();
        string a = real.Count == 0 ? "" : $"({real.Sum(s => s.rolls)} rolls)   " + string.Join("   ", real.Select(s => $"{s.stat} x{s.rolls}"));
        string b = flat.Count == 0 ? "" : "flats: " + string.Join("   ", flat.Select(s => $"{s.stat} x{s.rolls}"));
        return a + (a.Length > 0 && b.Length > 0 ? "      " : "") + b;
    }

    /// <summary>Spreads the preset's rolls over the six discs: the biggest stats first, a stat at most once per disc, never the disc's own main stat, five rolls at most in one slot.</summary>
    void RebuildPlan()
    {
        plan.Clear();
        for (int d = 0; d < 6; d++) plan.Add((MainForSlot(d + 1)?.Name ?? "?", new()));
        var sp = CtlData.Spreads.FirstOrDefault(s => s.Name == preset.Selected);
        if (sp != null)
        {
            string[] order = { "Crit Rate", "Crit DMG", "ATK%", "Flat ATK", "HP%", "Flat HP", "DEF%", "Flat DEF", "Flat PEN", "Anomaly Proficiency" };
            foreach (var stat in order.Where(n => sp.Weights.TryGetValue(n, out var w) && w > 0).OrderByDescending(n => sp.Weights[n]).ThenBy(n => Array.IndexOf(order, n)))
            {
                int remaining = sp.Weights[stat];
                while (remaining > 0)
                {
                    int disc = Enumerable.Range(0, 6).FirstOrDefault(d => plan[d].subs.Count < 4 && plan[d].subs.All(s => s.stat != stat) && plan[d].main != stat, -1);
                    if (disc < 0) { Err($"couldn't place {stat}: {remaining} roll(s) left over"); break; }
                    int amount = Math.Min(remaining, 5); plan[disc].subs.Add((stat, amount)); remaining -= amount;
                }
            }
        }
        RefreshConceptPlan();
        planTable.SetRows(plan.Select((p, d) => new Row { Bar = -1, Cells = new[] { $"Disc {d + 1}  ·  {p.main}   " + (p.subs.Count == 0 ? "(no substats)" : DiscLine(p.subs)) } }).ToList());
        // what the whole set adds up to
        var every = plan.SelectMany(p => p.subs).GroupBy(x => x.stat).Select(g => (stat: g.Key, rolls: g.Sum(x => x.rolls))).OrderByDescending(t => t.rolls).ToList();
        var real = every.Where(t => Counted(t.stat)).ToList(); var flat = every.Where(t => !Counted(t.stat)).ToList();
        int all = real.Sum(t => t.rolls), discs = plan.Count(p => p.subs.Any(x => Counted(x.stat)));
        totalA.Text = sp == null ? "Pick a preset to see the substats" : $"{all} substat rolls in total, on {discs} of the 6 discs";
        totalB.Text = sp == null ? "" : "Substats:   " + string.Join("     ", real.Select(t => $"{t.stat} x{t.rolls}")) + (flat.Count > 0 ? "\nFlats:   " + string.Join("     ", flat.Select(t => $"{t.stat} x{t.rolls}")) : "");
    }
    void MakeSet()
    {
        if (!Uid(out _)) return; if (plan.Count == 0) RebuildPlan();
        int level = new[] { 5, 10, 15 }[fullLevel.Selected];
        int four = int.TryParse(set4Id.Box.Text.Trim(), out var f4) ? f4 : CtlData.Disks.TryGetValue(set4.Selected, out var f) ? f : 0;
        int two = int.TryParse(set2Id.Box.Text.Trim(), out var f2) ? f2 : CtlData.Disks.TryGetValue(set2.Selected, out var t) ? t : 0;
        if (four == 0 || two == 0) { Err("pick the 4-piece and 2-piece sets (or type their ids)"); return; }
        for (int d = 0; d < 6; d++)
        {
            var main = MainForSlot(d + 1); if (main?.Main == null) { Err("no main stat for disc " + (d + 1)); return; }
            var subs = new List<(int, int, int)>();
            foreach (var (stat, rolls) in plan[d].subs) { var st = CtlData.Find(stat); if (st?.Sub == null) { Err(stat + " can't be a substat"); return; } subs.Add((st.Id, st.Sub.Value, rolls)); }
            Run(Args((d < 4 ? four : two) * 100L + 40 + d + 1, level, main.Id, main.Main.Value, subs).ToArray());
        }
    }

    // ---------- copy set: read a picture of six discs ----------
    static byte[] BitmapBytes(Image img) { using var ms = new MemoryStream(); img.Save(ms, System.Drawing.Imaging.ImageFormat.Png); return ms.ToArray(); }

    void OpenPicture()
    {
        using var d = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.webp;*.bmp|All files|*.*", Title = "Pick a picture of the six discs" };
        if (d.ShowDialog() != DialogResult.OK) return;
        try { Scan(File.ReadAllBytes(d.FileName)); } catch (Exception ex) { Err("couldn't open that picture: " + ex.Message); }
    }
    void PastePicture()
    {
        try
        {
            if (Clipboard.ContainsFileDropList()) { var f = Clipboard.GetFileDropList().Cast<string>().FirstOrDefault(); if (f != null) { Scan(File.ReadAllBytes(f)); return; } }
            if (Clipboard.ContainsImage()) { using var img = Clipboard.GetImage(); Scan(BitmapBytes(img)); return; }
            Err("there's no picture on the clipboard");
        }
        catch (Exception ex) { Err("couldn't paste that: " + ex.Message); }
    }
    void PictureDragEnter(object sender, DragEventArgs e) { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.Bitmap) ? DragDropEffects.Copy : DragDropEffects.None; }
    void PictureDrop(object sender, DragEventArgs e)
    {
        try
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0) Scan(File.ReadAllBytes(files[0]));
            else if (e.Data.GetData(DataFormats.Bitmap) is Image img) Scan(BitmapBytes(img));
        }
        catch (Exception ex) { Err("couldn't open that: " + ex.Message); }
    }

    bool scanning;
    public async void Scan(byte[] bytes)
    {
        if (scanning) return; scanning = true;
        discMode.Selected = 2; ShowPage(2);
        scanState.Text = "Reading the picture…"; scanNote.Text = "This takes a few seconds."; scanned.Clear(); scanSel = -1; scanTable.SetRows(new List<Row>()); LayoutAll();
        try
        {
            var r = await Task.Run(() => DiscScan.ScanAsync(bytes));
            scanPic.Image = r.Preview; scanPic.Invalidate();
            scanned.AddRange(r.Discs);
            foreach (var w in r.Warnings) Err(w);
            int bad = scanned.Count(d => !d.Ok || d.Notes.Count > 0);
            scanState.Text = scanned.Count == 0 ? "No discs found in that picture" : $"Read {scanned.Count} disc(s)" + (bad > 0 ? $"  -  {bad} to check" : "  -  all look right");
            scanNote.Text = r.Warnings.Count > 0 ? string.Join("   ", r.Warnings) : "Click a disc to see what was read and fix anything. The picture is only a guess at the text, so check the substats before making them.";
            RefreshScanTable(); if (scanned.Count > 0) SelectScanned(scanned.FindIndex(d => !d.Ok || d.Notes.Count > 0) is var f && f >= 0 ? f : 0);
        }
        catch (Exception ex) { scanState.Text = "Couldn't read that picture"; Err("scan failed: " + ex.Message); }
        finally { scanning = false; LayoutAll(); }
    }

    static string DiscText(ScannedDisc d) => $"{(d.Notes.Count > 0 || !d.Ok ? "(check)  " : "")}[{d.Slot}]  {d.SetName}{(d.Level != 15 ? $"  Lv {d.Level}" : "")}  ·  {d.Main}   " + string.Join("   ", d.Subs.Select(s => $"{s.stat} x{s.rolls}"));
    void RefreshScanTable() { scanTable.SetRows(scanned.Select((d, i) => new Row { Bar = -1, Cells = new[] { DiscText(d) }, Tag = i, Dot = i == scanSel, Color = UiAccent }).ToList());RefreshConceptScan(); }

    void SelectScanned(int i)
    {
        if (i < 0 || i >= scanned.Count) return;
        scanSel = i; var d = scanned[i]; loadingEd = true;
        edTitle.Text = $"Disc [{d.Slot}]" + (d.Notes.Count > 0 ? "  -  " + string.Join("; ", d.Notes) : "");
        edSet.Selected = CtlData.Disks.ContainsKey(d.SetName) ? d.SetName : ""; edLevel.Selected = d.Level >= 15 ? 2 : d.Level >= 10 ? 1 : 0;
        edMain.SetItems(CtlData.MainsFor(d.Slot)); edMain.Selected = edMain.Items.Contains(d.Main) ? d.Main : "";
        for (int k = 0; k < 4; k++)
        {
            if (k < d.Subs.Count) { edSub[k].Selected = d.Subs[k].stat; edRolls[k].Selected = Math.Clamp(d.Subs[k].rolls, 0, 6); }
            else { edSub[k].Selected = "(none)"; edRolls[k].Selected = 0; }
        }
        loadingEd = false; if(Modern)BeginCorrection();RefreshScanTable(); LayoutAll();
    }

    void EditChanged()
    {
        if (loadingEd || scanSel < 0 || scanSel >= scanned.Count) return;
        var d = scanned[scanSel];
        if (CtlData.Disks.TryGetValue(edSet.Selected, out var id)) { d.SetName = edSet.Selected; d.SetId = id; }
        d.Level = new[] { 5, 10, 15 }[edLevel.Selected]; d.Main = edMain.Selected;
        d.Subs = Enumerable.Range(0, 4).Where(k => edSub[k].Selected.Length > 0 && edSub[k].Selected != "(none)").Select(k => (edSub[k].Selected, edRolls[k].Selected)).ToList();
        d.Notes.Clear(); RefreshScanTable();
    }

    void MakeScanned()
    {
        if (!Uid(out _)) return;
        if (scanned.Count == 0) { Err("read a picture first"); return; }
        foreach (var d in scanned) if (!d.Ok) { Err($"disc [{d.Slot}] has no set or main stat: click it and fill them in"); return; }
        if (scanned.Count < 6) Info($"only {scanned.Count} of the 6 discs were read; making those");
        var all = new List<string[]>();
        foreach (var d in scanned)
        {
            var main = CtlData.Find(d.Main); if (main?.Main == null) { Err($"disc [{d.Slot}]: {d.Main} can't be a main stat"); return; }
            var subs = new List<(int, int, int)>();
            foreach (var (stat, rolls) in d.Subs) { var st = CtlData.Find(stat); if (st?.Sub == null) { Err($"disc [{d.Slot}]: {stat} can't be a substat"); return; } subs.Add((st.Id, st.Sub.Value, rolls)); }
            all.Add(Args(d.SetId * 100L + 40 + d.Slot, d.Level, main.Id, main.Main.Value, subs).ToArray());
        }
        foreach (var a in all) Run(a);
    }

    // ---------- copy set: discs straight from a HoYoLAB account (cookie values pasted once) ----------
    /// <summary>Asks for the two cookie values; true when some are saved afterwards.</summary>
    bool HoyoCookie(string problem = null)
    {
        using var f = new HoyoSetupForm(S, GuiScale.Dpi(DeviceDpi), problem); f.ShowDialog(FindForm());
        if (f.Changed) Info(HoyoApi.Saved ? "HoYoLAB cookie saved" : "HoYoLAB cookie removed");
        return HoyoApi.Saved;
    }

    bool hoyoBusy;
    async void FromHoyo()
    {
        if (hoyoBusy) return;
        if (!HoyoApi.Saved && !HoyoCookie()) return;
        hoyoBusy = true; discMode.Selected = 2; ShowPage(2);
        try
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var login = HoyoApi.Load(); if (login == null) { Err("couldn't read the saved cookie: paste it again"); if (!HoyoCookie()) return; continue; }
                scanState.Text = "Asking HoYoLAB for your agents…"; scanNote.Text = ""; LayoutAll();
                try
                {
                    var role = await HoyoApi.FindRole(login.Value);
                    var agents = await HoyoApi.Agents(login.Value, role);
                    scanState.Text = $"Your account (uid {role.uid}) has {agents.Count} agents"; scanNote.Text = "Pick one and its six discs are read.";
                    var names = agents.Select(a => a.Level > 0 ? $"{a.Name}   Lv {a.Level}" : a.Name).ToList();
                    hoyoBusy = false;
                    PickPopup.Open(scanHoyo, names, "", v => _ = LoadHoyoAgent(login.Value, role, agents[names.IndexOf(v)]));
                    return;
                }
                catch (HoyoApi.CookieRejected ex)
                {
                    scanState.Text = "HoYoLAB didn't accept the cookie"; Err(ex.Message);
                    if (attempt == 0 && HoyoCookie(ex.Message)) continue; return;
                }
                catch (Exception ex) { scanState.Text = "Couldn't reach your HoYoLAB account"; Err(ex.Message); SaveRaw(); return; }
            }
        }
        finally { hoyoBusy = false; LayoutAll(); }
    }

    async Task LoadHoyoAgent((string uid, string token) login, (string uid, string server) role, HoyoApi.Agent agent)
    {
        hoyoBusy = true; scanState.Text = $"Reading {agent.Name}'s discs…";
        try
        {
            var discs = await HoyoApi.Discs(login, role, agent.Id);
            scanned.Clear(); scanned.AddRange(discs); scanSel = -1; scanPic.Image = null; scanPic.Hint = $"From HoYoLAB: {agent.Name}"; scanPic.Invalidate();
            int bad = scanned.Count(d => !d.Ok || d.Notes.Count > 0);
            scanState.Text = scanned.Count == 0 ? $"{agent.Name} has no discs equipped" : $"{agent.Name}: {scanned.Count} disc(s)" + (bad > 0 ? $"  -  {bad} to check" : "");
            scanNote.Text = "These come straight from your account. Click a disc to look at it or change anything, then make them.";
            RefreshScanTable(); if (scanned.Count > 0) SelectScanned(0);
        }
        catch (Exception ex) { scanState.Text = "Couldn't read those discs"; Err(ex.Message); SaveRaw(); }
        finally { hoyoBusy = false; LayoutAll(); }
    }

    /// <summary>The last answer from HoYoLAB, kept for troubleshooting. It holds game data only, never the cookie.</summary>
    static void SaveRaw() { try { if (HoyoApi.LastRaw.Length > 0) File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "livemeter-hoyolab-lastanswer.json"), HoyoApi.LastRaw); } catch { } }

    // ---------- rmctl ----------
    bool Uid(out string u)
    {
        u = uid; if (!uint.TryParse(u, out _)) { Err("enter the player's UID (a number) at the top right"); return false; }
        return true;
    }
    void LoadSettings()
    {
        try
        {
            if (File.Exists(settingsFile))
            {
                var l = File.ReadAllLines(settingsFile);
                if (l.Length > 0) rmctl = l[0].Trim();
                if (l.Length > 1 && l[1].Trim().Length > 0) uid = l[1].Trim();
                if (l.Length > 2) serverFolder = l[2].Trim();
            }
        }
        catch { }
        if (!File.Exists(rmctl) && serverFolder.Length > 0) rmctl = FindRmctl(serverFolder) ?? rmctl;
        if (File.Exists(rmctl)) return;
        // otherwise look near the app, and next to a server that is already running
        var dir = AppContext.BaseDirectory;
        for (int i = 0; i < 5 && dir != null; i++, dir = Path.GetDirectoryName(dir)) { var f = FindRmctl(dir); if (f != null) { rmctl = f; return; } }
        var running = RunningServerFolder(); var found = running == null ? null : FindRmctl(running);
        if (found != null) { rmctl = found; serverFolder = running; }
    }

    /// <summary>rmctl.exe inside a server folder: kaysanrooms keeps it in bin, so look there first, then a few levels down.</summary>
    static string FindRmctl(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return null;
            foreach (var c in new[] { Path.Combine(folder, "rmctl.exe"), Path.Combine(folder, "bin", "rmctl.exe") }) if (File.Exists(c)) return c;
            var opts = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            return Directory.EnumerateFiles(folder, "rmctl.exe", opts).OrderBy(f => f.Length).FirstOrDefault();
        }
        catch { return null; }
    }

    static readonly string[] serverNames = { "remielle-gamesv", "remielle-dpsv", "remielle-sdksv" };
    static bool ServerRunning() { try { return Process.GetProcessesByName("remielle-gamesv").Length > 0; } catch { return false; } }
    /// <summary>The folder a running server program was started from, when Windows lets us read it (it does not for programs started as administrator).</summary>
    static string RunningServerFolder()
    {
        foreach (var n in serverNames)
            foreach (var pr in Process.GetProcessesByName(n))
                try { var f = pr.MainModule?.FileName; if (f != null) return Path.GetDirectoryName(f); } catch { } finally { pr.Dispose(); }
        return null;
    }

    void SaveSettings() { try { File.WriteAllLines(settingsFile, new[] { rmctl, uid, serverFolder }); } catch { } }
    void UpdateStatus()
    {
        bool up = ServerRunning(), ok = File.Exists(rmctl);
        string tail = ok ? "rmctl ready" : "pick the server folder";
        status.Set(up, Modern ? (up ? (ok ? "Server ready" : "Server running") : "Server not running") : (up ? "Server running" : "Server not running") + "   ·   " + tail);
    }
    string Browse()
    {
        using var d = new FolderBrowserDialog { Description = "Pick the server folder (the one you built: kaysanrooms or kaysanroomswithparse).", UseDescriptionForTitle = true, SelectedPath = serverFolder.Length > 0 ? serverFolder : "" };
        if (d.ShowDialog() != DialogResult.OK) return null;
        var f = FindRmctl(d.SelectedPath);
        if (f == null) { Err("no rmctl.exe under " + d.SelectedPath + " - build the server first (Build.cmd) and pick that folder"); return "No rmctl.exe found. Build the server or choose another folder."; }
        serverFolder = d.SelectedPath; rmctl = f; SaveSettings(); TargetChanged?.Invoke(); UpdateStatus(); Info("server folder set: " + serverFolder);
        return null;
    }

    public void RunDev(params string[] args) => Run(args);
    public void DevScan(string path) { Scan(File.ReadAllBytes(path)); }
    public void DevPopup(string path)
    {
        discMode.Selected = 1; ShowPage(2); preset.Selected = "Corin";
        var t = new System.Windows.Forms.Timer { Interval = 600 }; t.Tick += (_, _) => { t.Stop(); PickPopup.Open(set4, set4.Items, set4.Selected, v => set4.Selected = v);
            var t2 = new System.Windows.Forms.Timer { Interval = 900 }; t2.Tick += (_, _) => { t2.Stop(); var f = Application.OpenForms.Cast<Form>().FirstOrDefault(x => x is PickPopup); if (f != null) { using var bmp = new Bitmap(f.Width, f.Height); using var gg = Graphics.FromImage(bmp); gg.CopyFromScreen(f.Location, Point.Empty, f.Size); bmp.Save(path); } FindForm()?.Close(); }; t2.Start(); };
        t.Start();
    }
    public void DevMode(int m) { if (m == 1) { discMode.Selected = 1; preset.Selected = "Phoenix"; } if (m == 2) { agentId.Box.Text = "9999"; } }
    bool noted;
    void Run(params string[] args) => RunAll(new List<string[]> { args });
    // Runs the commands one after another on a background thread, stopping at the first failure.
    void RunAll(List<string[]> commands)
    {
        if (!File.Exists(rmctl)) { Err("rmctl.exe not found - press Server folder… and pick your kaysanrooms folder"); return; }
        var exe = rmctl;
        new Thread(() =>
        {
            foreach (var args in commands)
                if (!Exec(exe, args)) return;
        }) { IsBackground = true }.Start();
    }
    bool Exec(string exe, string[] args) => Exec(exe, args, out _);
    bool Exec(string exe, string[] args, out string output)
    {
        string cmd = string.Join(' ', args);
        output = "";
        try
        {
            var psi = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var pr = Process.Start(psi)!;
            var o = pr.StandardOutput.ReadToEnd() + pr.StandardError.ReadToEnd(); output = o.Trim();
            if (!pr.WaitForExit(15000)) { try { pr.Kill(); } catch { } Post(cmd + "  -  timed out: is the server running?", true); return false; }
            if (o.Trim().Length > 0) Post(o.Trim(), pr.ExitCode != 0);
            // one line per command: what was sent and how it went
            Post(cmd + (pr.ExitCode == 0 ? "  -  sent" : $"  -  failed (exit {pr.ExitCode}). Is the server running and the player logged in?"), pr.ExitCode != 0);
            if (pr.ExitCode == 0 && !noted) { noted = true; Post("rmctl doesn't say whether the server acted on a command, so check in game.", false, true); }
            return pr.ExitCode == 0;
        }
        catch (Exception ex) { Post(cmd + "  -  error: " + ex.Message, true); return false; }
    }
    void Post(string text, bool error, bool note = false) { try { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)(() => log.Add(text, note ? UiDim : error ? Color.FromArgb(255, 120, 110) : Color.FromArgb(120, 210, 140)))); } catch { } }
    void Info(string text) => log.Add(text, Color.FromArgb(130, 190, 255));
    void Err(string text) => log.Add(text, Color.FromArgb(255, 120, 110));
}
