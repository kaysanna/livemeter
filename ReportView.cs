using System.Drawing.Drawing2D;

namespace LiveMeter;

// Report and imported equipment use the same card geometry and text. Battle metrics stay in ReportView.
abstract class ReportCardSurface : GlassControl
{
    protected Font Hd => F(10f, FontStyle.Bold); protected Font Body => F(9.5f); protected Font Bold => F(9.5f, FontStyle.Bold); protected Font Small => F(8.5f);

    void CardText(Graphics g, string text, Font font, Color color, float x, float y, float w, float h, bool right = false) =>
        Theme.Draw(g, text, font, color, new Rectangle((int)x, (int)y, (int)Math.Max(1, w), (int)h), right);

    protected void DrawCardBox(Graphics g, RectangleF r)
    {
        Theme.Fill(g, r, 12 * S, GuiGlass.ReportCard);
        Theme.Glass(g, r, 12 * S, fill: 0, lift: 0);
    }

    protected (float tx, float tw) DrawAgentHeader(Graphics g, RMember m, string role, Color color, float x, float cy, float cw)
    {
        using (var b = new SolidBrush(Theme.A(color, 200))) g.FillRectangle(b, x + 1, cy + 14 * S, 3 * S, 40 * S);
        // the agent's portrait fills the header's left edge; the name, role and damage line move over to make room for it
        var portrait = m.Bangboo ? null : Portraits.For(m.Name);
        float tx = x + 16 * S + (portrait != null ? 68 * S : 0), tw = cw - 32 * S - (portrait != null ? 68 * S : 0);
        if (portrait != null)
        {
            var box = new RectangleF(x + 16 * S, cy + 12 * S, 60 * S, 60 * S); var st = g.Save();
            using (var clip = Theme.Round(box, 14 * S)) g.SetClip(clip, System.Drawing.Drawing2D.CombineMode.Intersect);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(portrait, box); g.Restore(st);
            using var rim = new Pen(Theme.A(color, 150), 1.5f); using var rp = Theme.Round(box, 14 * S); g.DrawPath(rim, rp);
        }
        CardText(g, m.Name, Hd, Theme.Text, tx, cy + 12 * S, tw - 58 * S, 22 * S);
        if (!m.Bangboo && m.Mindscape >= 0 && m.AvatarId != 0) CardText(g, "M" + m.Mindscape, Bold, Theme.Accent, x + cw - 56 * S, cy + 12 * S, 40 * S, 22 * S, true);
        if (role.Length > 0) CardText(g, role, Small, color, tx, cy + 34 * S, tw, 18 * S);
        return (tx, tw);
    }

    protected virtual string WeaponName(int id) => ReportData.WeaponName(id);
    protected virtual string SetName(int id) => ReportData.SetName(id);
    protected string SetSummary(RMember m) => string.Join("   ", m.DiscSets.GroupBy(s => s)
        .OrderByDescending(s => s.Count()).Select(s => $"{SetName(s.Key)} {(s.Count() >= 4 ? "4pc" : s.Count() >= 2 ? "2pc" : "1pc")}"));

    protected void DrawBuild(Graphics g, RMember m, float x, float ly, float cw)
    {
        if (m.WeaponId != 0) CardText(g, $"{WeaponName(m.WeaponId)} R{m.WeaponRefine}", Bold, Theme.Text, x + 16 * S, ly, cw - 32 * S, 20 * S);
        var sets = SetSummary(m);
        CardText(g, sets, Body, Theme.Dim, x + 16 * S, ly + 22 * S, cw - 32 * S, 20 * S);
        CardText(g, "Main stats: " + string.Join(" / ", m.Mains), Small, Theme.Dim, x + 16 * S, ly + 48 * S, cw - 32 * S, 18 * S);
        CardText(g, "Substats: " + string.Join(" / ", m.Subs), Small, Theme.Dim, x + 16 * S, ly + 68 * S, cw - 32 * S, 18 * S);
    }
}

/// <summary>
/// The report for a settled battle: team cards, summary, charts and tables on one scrolling page. It is drawn by hand in a single pass
/// (text through TextRenderer ignores a Graphics transform, so every y is offset by the scroll position instead). Every chart, bar and
/// table row also registers a hover region while it is drawn, and the region under the pointer supplies the tooltip.
/// </summary>
sealed class ReportView : ReportCardSurface
{
    ReportData data;
    float scroll, contentH;bool scrollDragging;float scrollAnchor;
    string buffGroup = "All"; bool showAllBuffs;
    readonly List<(RectangleF rect, Action act)> hot = new();

    sealed record Tip(string Title, string[] Lines, Color Color);
    sealed class Hover { public RectangleF Rect; public Func<PointF, Tip> Probe; }
    List<Hover> hovers = new(), building = new();
    Hover current; Tip tip; PointF mouse; bool inside;

    public string Message = "Open a battle from the Battles tab to see its report.";
    public float InitialScroll; // developer option: where a freshly opened report starts
    public bool HasData => data != null;
    /// <summary>Developer option: put the pointer at a spot (control pixels) as if the mouse were there, then work out the tooltip.</summary>
    public void DevHover(float x, float y) { Refresh(); mouse = new PointF(x, y); inside = true; Probe(true); }
    public void SetData(ReportData d) { data = d; scroll = d == null ? 0 : InitialScroll; current = null; tip = null; Invalidate(); }

    static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);
    // categories keep the same colour in every battle, so a Luminize bar is always the same pink
    static readonly Dictionary<string, Color> fixedCat = new()
    {
        ["Luminize"] = C(255, 138, 222), ["Vortex"] = C(120, 110, 255), ["Windswept"] = C(60, 215, 110), ["Abloom"] = C(80, 205, 235), ["Burn"] = C(255, 105, 60),
        ["Disorder"] = C(255, 200, 60), ["Shock"] = C(80, 140, 255), ["Corruption"] = C(200, 90, 230), ["Frostbite"] = C(150, 220, 255), ["Assault"] = C(255, 170, 90),
        ["Basic Attack"] = C(0, 170, 110), ["Special Attack"] = C(191, 90, 242), ["EX Special"] = C(10, 132, 255), ["Chain Attack"] = C(255, 69, 58), ["Ultimate"] = C(255, 200, 0),
        ["Quick Assist"] = C(140, 230, 140), ["Assist Follow-Up"] = C(255, 159, 10), ["Defensive Assist"] = C(64, 200, 224), ["Bangboo"] = C(180, 140, 95), ["Other"] = C(150, 150, 160),
    };
    static Color CatColor(string c) => fixedCat.TryGetValue(c, out var col) ? col : Theme.Pal(Math.Abs(c.GetHashCode()));
    Color MemberColor(string name)
    {
        int i = data.Members.FindIndex(m => m.Name == name);
        return i >= 0 ? Theme.Pal(i) : name == data.Enemy ? C(150, 150, 160) : Theme.For(name);
    }

    Font Caps => F(8f, FontStyle.Bold);

    // ---- pointer ----
    protected override void OnMouseWheel(MouseEventArgs e) { scroll = Math.Clamp(scroll - e.Delta * 0.6f, 0, Math.Max(0, contentH - Height)); Probe(true); Invalidate(); base.OnMouseWheel(e); }
    protected override void OnMouseEnter(EventArgs e) { inside = true; base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { inside = false; if (tip != null || current != null) { tip = null; current = null; Invalidate(); } base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button==MouseButtons.Left&&e.X>=Width-18*S&&contentH>Height){
            float track=Math.Max(1,Height-8*S),thumb=Math.Min(track,Math.Max(30*S,track*Height/contentH)),top=4*S+(track-thumb)*scroll/(contentH-Height);
            scrollAnchor=e.Y>=top&&e.Y<=top+thumb?e.Y-top:thumb/2;scrollDragging=true;Capture=true;DragScroll(e.Y);return;
        }
        var p = new PointF(e.X, e.Y + scroll);
        foreach (var (r, act) in hot) if (r.Contains(p)) { act(); Invalidate(); return; }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(scrollDragging){DragScroll(e.Y);return;}
        mouse = e.Location; inside = true;
        Probe(false);
        base.OnMouseMove(e);
    }

    void DragScroll(int y){float track=Math.Max(1,Height-8*S),thumb=Math.Min(track,Math.Max(30*S,track*Height/Math.Max(1,contentH)));scroll=Math.Clamp((y-4*S-scrollAnchor)/Math.Max(1,track-thumb)*Math.Max(0,contentH-Height),0,Math.Max(0,contentH-Height));tip=null;current=null;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){scrollDragging=false;Capture=false;base.OnMouseUp(e);}
    protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture)scrollDragging=false;base.OnMouseCaptureChanged(e);}
    /// <summary>Find the region under the pointer (the last drawn wins, so a bar beats the card behind it) and ask it for its tooltip.</summary>
    void Probe(bool force)
    {
        var p = new PointF(mouse.X, mouse.Y + scroll);
        Hover found = null; Tip t = null;
        if (inside) for (int i = hovers.Count - 1; i >= 0; i--) if (hovers[i].Rect.Contains(p)) { t = hovers[i].Probe(p); if (t != null) { found = hovers[i]; break; } }
        var hand = hot.Any(h => h.rect.Contains(p));
        Cursor = hand ? Cursors.Hand : Cursors.Default;
        bool changed = found?.Rect != current?.Rect || (t == null) != (tip == null) || (t != null && tip != null && (t.Title != tip.Title || !t.Lines.SequenceEqual(tip.Lines)));
        current = found; tip = t;
        if (changed || force || tip != null) Invalidate(); // a tooltip follows the pointer
    }

    bool Vis(float y, float h) => y + h - scroll > -4 && y - scroll < Height + 4;
    float Y(float y) => y - scroll;
    bool IsHover(RectangleF r) => current != null && current.Rect == r;
    void AddHoverRegion(RectangleF r, Func<PointF, Tip> probe) => building.Add(new Hover { Rect = r, Probe = probe });
    void AddHoverRegion(RectangleF r, Tip t) => building.Add(new Hover { Rect = r, Probe = _ => t });
    void Txt(Graphics g, string s, Font f, Color c, float x, float y, float w, float h, bool right = false) => Theme.Draw(g, s, f, c, new Rectangle((int)x, (int)Y(y), (int)Math.Max(1, w), (int)h), right);

    void CardBox(Graphics g, float x, float y, float w, float h, string title = null)
    {
        if (!Vis(y, h)) return;
        var r = new RectangleF(x, Y(y), w, h);
        DrawCardBox(g, r);
        if (title != null) Txt(g, title, Hd, Theme.Text, x + 16 * S, y + 10 * S, w - 32 * S, 22 * S);
    }

    protected override void Paint2(Graphics g)
    {
        building = new();
        hot.Clear();
        if (data == null)
        {
            Theme.Fill(g, new RectangleF(1, 1, Width - 2, Height - 2), 12 * S, GuiGlass.ReportCard);
            TextRenderer.DrawText(g, Message, Body, new Rectangle(0, 0, Width, Height), Theme.Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            hovers = building; return;
        }
        float gap = 14 * S, W = Width - 14 * S; // leave room for the scroll thumb
        float y = 0;
        y = Cards(g, y, W, gap) + gap;
        y = Summary(g, y, W, gap) + gap;
        y = Donuts(g, y, W, gap) + gap;
        y = Ranking(g, y, W) + gap;
        y = Split(g, y, W, "Damage split per unit by category", "damage", m => m.Damage, h => h.Dmg) + gap;
        y = Split(g, y, W, "Daze split per unit by category", "daze", m => m.Daze, h => h.Daze) + gap;
        y = Series(g, y, W, "Damage over time", "damage", h => h.Dmg) + gap;
        y = Series(g, y, W, "Daze over time", "daze", h => h.Daze) + gap;
        if(!data.Unsettled) {
            y = StunTable(g, y, W) + gap;
            y = AnomalyTable(g, y, W) + gap;
            y = BuffTable(g, y, W) + gap;
        }
        y = SkillTable(g, y, W);
        contentH = y;
        scroll = Math.Clamp(scroll, 0, Math.Max(0, contentH - Height));
        if (contentH > Height)
        {
            float track = Height - 8 * S, thumb = Math.Max(30 * S, track * Height / contentH), top = 4 * S + (track - thumb) * scroll / (contentH - Height);
            Theme.Fill(g, new RectangleF(Width - 7 * S, top, 3 * S, thumb), 2, Theme.White(70));
        }
        hovers = building;
        if (tip != null && inside) DrawTip(g);
    }

    void DrawTip(Graphics g)
    {
        var lines = tip.Lines; var tf = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        float w = TextRenderer.MeasureText(tip.Title, Bold, new Size(int.MaxValue, 100), tf).Width + 22 * S;
        foreach (var l in lines) w = Math.Max(w, TextRenderer.MeasureText(l, Small, new Size(int.MaxValue, 100), tf).Width + 22 * S);
        float h = 14 * S + 22 * S + lines.Length * 19 * S;
        float x = mouse.X + 16 * S, y = mouse.Y + 16 * S;
        if (x + w > Width - 4) x = mouse.X - w - 12 * S;
        if (y + h > Height - 4) y = mouse.Y - h - 12 * S;
        x = Math.Max(4, x); y = Math.Max(4, y);
        var r = new RectangleF(x, y, w, h);
        Theme.Fill(g, new RectangleF(r.X + 2, r.Y + 3, r.Width, r.Height), 9 * S, Color.FromArgb(70, 0, 0, 0));
        Theme.Fill(g, r, 9 * S, Color.FromArgb(246, 22, 22, 24)); Theme.Glass(g, r, 9 * S, fill: 0, lift: 0);
        if (tip.Color != Color.Empty) using (var b = new SolidBrush(tip.Color)) g.FillRectangle(b, x + 10 * S, y + 14 * S, 9 * S, 9 * S);
        float tx = x + (tip.Color != Color.Empty ? 26 : 11) * S;
        Theme.Draw(g, tip.Title, Bold, tip.Color != Color.Empty ? tip.Color : Theme.Text, new Rectangle((int)tx, (int)(y + 8 * S), (int)(w - (tx - x) - 6 * S), (int)(20 * S)));
        for (int i = 0; i < lines.Length; i++) Theme.Draw(g, lines[i], Small, Theme.Dim, new Rectangle((int)(x + 11 * S), (int)(y + 32 * S + i * 19 * S), (int)(w - 16 * S), (int)(19 * S)));
    }

    // ---- team cards ----
    float Cards(Graphics g, float y, float W, float gap)
    {
        var list = data.Members.Where(m => !m.Bangboo && !(data.Unsettled && m.AvatarId==0 && m.Damage==0)).ToList(); // Keep unknown nondamaging effects in tables, not character cards.
        int cols = Math.Max(1, Math.Min(list.Count, (int)(W / (300 * S)))); float cw = (W - gap * (cols - 1)) / cols, ch = (data.Unsettled ? 116 : list.Any(m => m.Potential != null) ? 206 : 184) * S;
        for (int i = 0; i < list.Count; i++)
        {
            var m = list[i]; float x = (i % cols) * (cw + gap), cy = y + (i / cols) * (ch + gap);
            if (!Vis(cy, ch)) continue;
            var (role, element) = ReportData.AgentInfo(m.AvatarId);
            var color = element != Color.Empty ? element : MemberColor(m.Name);
            CardBox(g, x, cy, cw, ch);
            if (IsHover(new RectangleF(x, cy, cw, ch))) Theme.Fill(g, new RectangleF(x, Y(cy), cw, ch), 12 * S, Theme.White(7));
            var (tx, tw) = DrawAgentHeader(g, m, role, color, x, Y(cy), cw);
            Txt(g, $"{Fmt.Pct(m.Share)} DMG   {Fmt.N(m.Damage)}   {Fmt.N(m.Dps)}/s", Body, Theme.Accent, tx, cy + (role.Length > 0 ? 52 : 36) * S, tw, 20 * S);
            var lines = new List<string> { $"{Fmt.Full(m.Damage)} damage  ({Fmt.Pct(m.Share)} of the team's)", $"{Fmt.Full(m.Dps)} DPS over the {data.Duration:0.0} s fight" };
            if (m.Bangboo) { Txt(g, "Bangboo", Body, Theme.Dim, x + 16 * S, cy + 62 * S, cw - 32 * S, 20 * S); AddHoverRegion(new RectangleF(x, cy, cw, ch), new Tip(m.Name, lines.ToArray(), color)); continue; }
            float ly = cy + 82 * S;
            if(data.Unsettled) {
                Txt(g,"Loadout unavailable in this capture",Body,Theme.Dim,x+16*S,ly,cw-32*S,20*S);
                lines.Add("Unsettled capture: no settlement loadout was recorded.");
                AddHoverRegion(new RectangleF(x,cy,cw,ch),new Tip(m.Name,lines.ToArray(),color));
                continue;
            }
            if (m.Potential is { } potential)
            {
                Txt(g, potential.Label, Body, potential.Enabled == false ? Theme.Dim : Theme.Accent, x + 16 * S, ly, cw - 32 * S, 20 * S);
                lines.Add(potential.Label);
                ly += 22 * S;
            }
            DrawBuild(g, m, x, Y(ly), cw);
            lines.Insert(0, $"{(role.Length > 0 ? role + "  -  " : "")}Mindscape {m.Mindscape}");
            lines.Add($"W-Engine: {ReportData.WeaponName(m.WeaponId)}, refinement {m.WeaponRefine}");
            lines.Add("Main stats (slots 4-6): " + string.Join(", ", m.Mains));
            lines.Add("Most-rolled substats: " + string.Join(", ", m.Subs));
            AddHoverRegion(new RectangleF(x, cy, cw, ch), new Tip(m.Name, lines.ToArray(), color));
        }
        return y + ((list.Count + cols - 1) / cols) * (ch + gap) - gap;
    }

    // ---- summary ----
    float Summary(Graphics g, float y, float W, float gap)
    {
        float h = 78 * S;
        var items = new List<(string label, string value, string[] what)>
        {
            ("DPS over the fight", Fmt.Full(data.Dps), new[] { "Total damage divided by the fight length", $"{Fmt.Full(data.TotalDamage)} / {data.Duration:0.0} s" }),
            ("Total damage", Fmt.Full(data.TotalDamage), new[] { "Includes counters and executes.", "Excludes overkill when target HP is recorded." }),
            ("Score", data.Score is long sc ? Fmt.Full(sc) : "-", new[] { "The Deadly Assault score in the battle result" }),
            ("Fight length", Fmt.Clock(data.Duration), new[] { "The logger's countdown clock, with time-slow", "counted at real speed" }),
        };
        float cw = (W - gap * (items.Count - 1)) / items.Count;
        for (int i = 0; i < items.Count; i++)
        {
            float x = i * (cw + gap); if (!Vis(y, h)) continue;
            CardBox(g, x, y, cw, h);
            if (IsHover(new RectangleF(x, y, cw, h))) Theme.Fill(g, new RectangleF(x, Y(y), cw, h), 12 * S, Theme.White(7));
            Txt(g, items[i].label, Small, Theme.Dim, x + 14 * S, y + 10 * S, cw - 28 * S, 18 * S);
            Txt(g, items[i].value, F(13f, FontStyle.Bold), Theme.Text, x + 14 * S, y + 34 * S, cw - 28 * S, 30 * S);
            AddHoverRegion(new RectangleF(x, y, cw, h), new Tip(items[i].label, items[i].what, Color.Empty));
        }
        return y + h;
    }

    // ---- donuts ----
    float Donuts(Graphics g, float y, float W, float gap)
    {
        float cw = (W - gap * 2) / 3, h = 200 * S;
        var members = data.Members.Where(m => m.Damage > 0).ToList();
        Donut(g, 0, y, cw, h, "Character DPS", "DPS", members.Select(m => (m.Name, m.Damage, MemberColor(m.Name))).ToList(), data.Duration, v => Fmt.N(v / Math.Max(1, data.Duration)) + "/s");
        Donut(g, cw + gap, y, cw, h, "Daze buildup", "daze", data.Members.Where(m => m.Daze > 0).Select(m => (m.Name, m.Daze, MemberColor(m.Name))).ToList(), 0, Fmt.N);
        var an = data.Anomalies.GroupBy(a => a.Kind).Select(a => (a.Key, a.Sum(x => x.Damage), CatColor(a.Key))).OrderByDescending(x => x.Item2).ToList();
        Donut(g, (cw + gap) * 2, y, cw, h, "Anomaly damage", "damage", an, 0, Fmt.N);
        return y + h;
    }

    void Donut(Graphics g, float x, float y, float w, float h, string title, string unit, List<(string name, double value, Color color)> items, double seconds, Func<double, string> fmt)
    {
        if (!Vis(y, h)) return;
        CardBox(g, x, y, w, h, title);
        double total = items.Sum(i => i.value);
        float d = Math.Min(h - 60 * S, w * 0.34f), cx = x + 18 * S, cy = Y(y) + 46 * S;
        if (total <= 0) { Txt(g, "No data", Body, Theme.Faint, x + 16 * S, y + 80 * S, w - 32 * S, 20 * S); return; }
        float th = 18 * S; var rc = new RectangleF(cx + th / 2, cy + th / 2, d - th, d - th);
        float start = -90; var sweeps = new List<(float from, float to, int idx)>();
        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i]; float sweep = (float)(it.value / total * 360);
            sweeps.Add((start + 90, start + 90 + sweep, i));
            bool hover = current != null && tip != null && tip.Title == it.name && IsHover(new RectangleF(x, y, w, h));
            if (sweep >= 0.05f)
            {
                // slices touch each other; each has an outline in a darker shade of its own colour
                float grow = hover ? 2.5f * S : 0;
                var outer = RectangleF.Inflate(rc, th / 2 + grow, th / 2 + grow); var inner = RectangleF.Inflate(rc, -th / 2 - grow, -th / 2 - grow);
                using var path = new GraphicsPath();
                if (sweep >= 359.9f) { path.AddEllipse(outer); path.AddEllipse(inner); path.FillMode = FillMode.Alternate; }
                else { path.AddArc(outer, start, sweep); path.AddArc(inner, start + sweep, -sweep); path.CloseFigure(); }
                using (var fill = new SolidBrush(it.color)) g.FillPath(fill, path);
                var edge = Color.FromArgb(it.color.R * 55 / 100, it.color.G * 55 / 100, it.color.B * 55 / 100);
                using var line = new Pen(edge, 1.5f * S) { LineJoin = LineJoin.Round };
                g.DrawPath(line, path);
            }
            start += sweep;
        }
        TextRenderer.DrawText(g, fmt(total), Small, Rectangle.Round(new RectangleF(cx + th, cy, d - th * 2, d)), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        float lx = cx + d + 14 * S, ly = y + 50 * S;
        foreach (var it in items.OrderByDescending(i => i.value).Take(8))
        {
            using (var b = new SolidBrush(it.color)) g.FillEllipse(b, lx, Y(ly) + 6 * S, 8 * S, 8 * S);
            Txt(g, it.name, Small, Theme.Text, lx + 14 * S, ly, x + w - lx - 14 * S - 44 * S, 20 * S);
            Txt(g, Fmt.Pct(it.value / total * 100), Small, Theme.Dim, x + w - 56 * S, ly, 44 * S, 20 * S, true);
            ly += 20 * S;
        }
        var ring = new RectangleF(cx, y + 46 * S, d, d); var card = new RectangleF(x, y, w, h);
        // a region per ring: the pointer's angle picks the slice, and its distance from the centre decides whether it is on the ring
        AddHoverRegion(ring, p =>
        {
            float ddx = p.X - (ring.X + d / 2), ddy = p.Y - (ring.Y + d / 2), dist = (float)Math.Sqrt(ddx * ddx + ddy * ddy);
            if (dist < d / 2 - th - 4 * S || dist > d / 2 + 4 * S) return null;
            double ang = Math.Atan2(ddy, ddx) * 180 / Math.PI + 90; if (ang < 0) ang += 360;
            foreach (var (from, to, idx) in sweeps)
                if (ang >= from && ang < to)
                {
                    var it = items[idx];
                    var lines = new List<string> { $"{Fmt.Pct(it.value / total * 100)} of the total" };
                    if (unit == "DPS") { lines.Insert(0, $"{Fmt.Full(it.value / Math.Max(1, seconds))} DPS"); lines.Add($"{Fmt.Full(it.value)} damage"); }
                    else lines.Insert(0, $"{Fmt.Full(it.value)} {unit}");
                    return new Tip(it.name, lines.ToArray(), it.color);
                }
            return null;
        });
    }

    // ---- highest damaging skills ----
    float Ranking(Graphics g, float y, float W)
    {
        var top = data.Skills.Where(s => s.Damage > 0).OrderByDescending(s => s.Damage).Take(10).ToList();
        float row = 28 * S, h = 46 * S + top.Count * row + 8 * S;
        if (!Vis(y, h)) return y + h;
        CardBox(g, 0, y, W, h, "Source DPS ranking (highest damaging skills)");
        double max = top.Count == 0 ? 1 : top[0].Damage;
        // the bars start right after the longest label, so each one reads straight across from its name
        float lw = top.Select(s => TextRenderer.MeasureText($"{s.Skill}  ({s.Agent})", Small).Width).DefaultIfEmpty(100).Max() + 14 * S;
        lw = Math.Min(lw, W * 0.46f);
        for (int i = 0; i < top.Count; i++)
        {
            var s = top[i]; float ry = y + 40 * S + i * row; var color = MemberColor(s.Agent);
            var rr = new RectangleF(10 * S, ry, W - 20 * S, row);
            if (IsHover(rr)) Theme.Fill(g, new RectangleF(rr.X, Y(rr.Y), rr.Width, rr.Height), 6 * S, Theme.White(9));
            Txt(g, $"{s.Skill}  ({s.Agent})", Small, Theme.Text, 16 * S, ry, lw, row);
            float bx = 16 * S + lw + 8 * S, bw = W - bx - 120 * S, by = Y(ry) + row / 2 - 4 * S;
            Theme.Fill(g, new RectangleF(bx, by, bw, 8 * S), 4 * S, Theme.White(16));
            Theme.Fill(g, new RectangleF(bx, by, Math.Max(3 * S, (float)(bw * s.Damage / max)), 8 * S), 4 * S, color);
            Txt(g, Fmt.N(s.Damage / Math.Max(1, data.Duration)) + "/s", Small, Theme.Dim, W - 110 * S, ry, 94 * S, row, true);
            if (i < top.Count - 1) using (var pen = new Pen(Theme.White(14))) g.DrawLine(pen, 16 * S, Y(ry) + row - 1, W - 16 * S, Y(ry) + row - 1);
            var sk = s;
            AddHoverRegion(rr, new Tip(sk.Skill, new[] { $"{sk.Agent}  -  {sk.Category}", $"{Fmt.Full(sk.Damage / Math.Max(1, data.Duration))} DPS over the fight", $"{Fmt.Full(sk.Damage)} damage in {sk.Hits} hits", $"{Fmt.Pct(data.TotalDamage > 0 ? sk.Damage / data.TotalDamage * 100 : 0)} of the team's damage" }, color));
        }
        return y + h;
    }

    // ---- stacked split by category ----
    float Split(Graphics g, float y, float W, string title, string unit, Func<RMember, double> total, Func<RHit, double> value)
    {
        var members = data.Members.Where(m => total(m) > 0).ToList();
        var cats = data.Categories.Where(c => data.Hits.Any(hh => hh.Category == c && value(hh) > 0)).ToList();
        float row = 36 * S;
        int lines = 1; { float lm = 16 * S; foreach (var c0 in cats) { float t0 = TextRenderer.MeasureText(c0, Small).Width + 24 * S; if (lm + t0 > W - 16 * S) { lines++; lm = 16 * S; } lm += t0 + 8 * S; } }
        float h = 52 * S + members.Count * row + 10 * S + lines * 20 * S + 12 * S;
        if (!Vis(y, h)) return y + h;
        CardBox(g, 0, y, W, h, title);
        double max = members.Select(total).DefaultIfEmpty(1).Max(), teamTotal = data.Hits.Sum(value);
        float lx = 150 * S, bw = W - lx - 24 * S;
        for (int i = 0; i < members.Count; i++)
        {
            var m = members[i]; float ry = y + 44 * S + i * row;
            var rowRect = new RectangleF(10 * S, ry, W - 20 * S, row);
            Txt(g, m.Name, Bold, Theme.Text, 16 * S, ry, lx - 24 * S, row - 8 * S);
            float x = lx; double sum = total(m);
            foreach (var c in cats)
            {
                double v = data.Hits.Where(hh => hh.Agent == m.Name && hh.Category == c).Sum(value); if (v <= 0) continue;
                float w = (float)(bw * (sum / max) * (v / sum)); if (w < 1) continue;
                var seg = new RectangleF(x, ry + 4 * S, Math.Max(1, w - 1), row - 14 * S);
                bool hv = IsHover(seg);
                Theme.Fill(g, new RectangleF(seg.X, Y(seg.Y), seg.Width, seg.Height), 2 * S, hv ? Lighten(CatColor(c)) : CatColor(c));
                var cn = c; var vv = v; var mm = m; var ss = sum; var col = CatColor(c);
                AddHoverRegion(seg, new Tip($"{mm.Name} - {cn}", unit == "damage"
                    ? new[] { $"{Fmt.Full(vv / Math.Max(1, data.Duration))} DPS", $"{Fmt.Pct(teamTotal > 0 ? vv / teamTotal * 100 : 0)} of team damage", $"{Fmt.Pct(vv / ss * 100)} of {mm.Name}'s damage" }
                    : new[] { $"{vv:0.0} daze", $"{Fmt.Pct(teamTotal > 0 ? vv / teamTotal * 100 : 0)} of team daze", $"{Fmt.Pct(vv / ss * 100)} of {mm.Name}'s daze" }, col));
                x += w;
            }
            if (i < members.Count - 1) using (var pen = new Pen(Theme.White(12))) g.DrawLine(pen, 16 * S, Y(ry) + row, W - 16 * S, Y(ry) + row);
        }
        float ly = y + 56 * S + members.Count * row, lx2 = 16 * S;
        foreach (var c in cats)
        {
            float tw = TextRenderer.MeasureText(c, Small).Width + 24 * S;
            if (lx2 + tw > W - 16 * S) { lx2 = 16 * S; ly += 20 * S; }
            using (var b = new SolidBrush(CatColor(c))) g.FillRectangle(b, lx2, Y(ly) + 6 * S, 8 * S, 8 * S);
            Txt(g, c, Small, Theme.Dim, lx2 + 13 * S, ly, tw, 20 * S); lx2 += tw + 8 * S;
        }
        return y + h;
    }
    static Color Lighten(Color c) => Color.FromArgb(c.A, Math.Min(255, c.R + 40), Math.Min(255, c.G + 40), Math.Min(255, c.B + 40));

    // ---- over time ----
    float Series(Graphics g, float y, float W, string title, string unit, Func<RHit, double> value)
    {
        float h = 250 * S; if (!Vis(y, h)) return y + h;
        CardBox(g, 0, y, W, h, title);
        float px = 64 * S, py = y + 48 * S, pw = W - px - 24 * S, ph = h - 48 * S - 38 * S;
        int bins = Math.Max(2, (int)Math.Ceiling(data.Duration) + 1);
        var members = data.Members.Where(m => data.Hits.Any(hh => hh.Agent == m.Name && value(hh) > 0)).ToList();
        var series = new List<(RMember m, double[] v)>();
        double max = 1;
        foreach (var m in members)
        {
            var v = new double[bins];
            foreach (var hh in data.Hits.Where(hh => hh.Agent == m.Name)) { int b = (int)Math.Clamp(hh.T, 0, bins - 1); v[b] += value(hh); }
            var sm = new double[bins];
            for (int i = 0; i < bins; i++) { double s = 0; int n = 0; for (int k = Math.Max(0, i - 2); k <= Math.Min(bins - 1, i + 2); k++) { s += v[k]; n++; } sm[i] = s / n; }
            series.Add((m, sm)); max = Math.Max(max, sm.Max());
        }
        using (var pen = new Pen(Theme.White(18)))
            for (int i = 0; i <= 4; i++)
            {
                float gy = Y(py) + ph * i / 4; g.DrawLine(pen, px, gy, px + pw, gy);
                Txt(g, Fmt.N(max * (4 - i) / 4), Small, Theme.Faint, 8 * S, py + ph * i / 4 - 9 * S, px - 14 * S, 18 * S, true);
            }
        for (int s = 0; s <= data.Duration; s += 10)
        {
            float gx = px + (float)(pw * s / Math.Max(1, data.Duration));
            Txt(g, s + "s", Small, Theme.Faint, gx - 20 * S, py + ph + 6 * S, 40 * S, 18 * S);
        }
        foreach (var (m, v) in series)
        {
            var pts = new PointF[bins];
            for (int i = 0; i < bins; i++) pts[i] = new PointF(px + pw * i / (bins - 1), Y(py) + ph - (float)(ph * v[i] / max));
            using var pen = new Pen(MemberColor(m.Name), 2f * S) { LineJoin = LineJoin.Round };
            g.DrawLines(pen, pts);
        }
        float lx = W - 16 * S - series.Count * 118 * S;
        foreach (var (m, _) in series)
        {
            using (var b = new SolidBrush(MemberColor(m.Name))) g.FillEllipse(b, lx, Y(y) + 15 * S, 8 * S, 8 * S);
            Txt(g, m.Name, Small, Theme.Dim, lx + 13 * S, y + 9 * S, 100 * S, 20 * S); lx += 118 * S;
        }
        var plot = new RectangleF(px, py, pw, ph);
        // a crosshair and a tooltip listing every unit's value at the second under the pointer
        if (current != null && current.Rect == plot && inside)
        {
            float mx = Math.Clamp(mouse.X, px, px + pw);
            using var pen = new Pen(Theme.White(60)) { DashStyle = DashStyle.Dash }; g.DrawLine(pen, mx, Y(py), mx, Y(py) + ph);
        }
        AddHoverRegion(plot, p =>
        {
            double t = (p.X - px) / pw * Math.Max(1, data.Duration); int bi = (int)Math.Clamp(Math.Round(t * (bins - 1) / Math.Max(1, data.Duration)), 0, bins - 1);
            var lines = series.OrderByDescending(s => s.v[bi]).Select(s => $"{s.m.Name}:  {Fmt.N(s.v[bi])}{(unit == "damage" ? "/s" : "")}").ToList();
            lines.Add($"Total:  {Fmt.N(series.Sum(s => s.v[bi]))}{(unit == "damage" ? "/s" : "")}");
            return new Tip($"{t:0.0} s", lines.ToArray(), Color.Empty);
        });
        return y + h;
    }

    // ---- tables ----
    /// <summary>A card with a table: row lines, row highlight on hover, and a tooltip with the whole row spelled out under its headings.</summary>
    float DrawTable(Graphics g, float y, float W, string title, string[] heads, float[] widths, bool[] left, List<string[]> rows, Func<int, Color> rowColor = null, int flex = 0)
    {
        float row = 30 * S, head = 40 * S + 26 * S, h = head + rows.Count * row + 10 * S;
        if (!Vis(y, h)) return y + h;
        CardBox(g, 0, y, W, h, title);
        float avail = W - 32 * S, fixedW = Enumerable.Range(0, widths.Length).Where(c => c != flex).Sum(c => widths[c]) * S, x0 = 16 * S;
        var xs = new float[heads.Length]; var ws = new float[heads.Length];
        float x = x0; for (int c = 0; c < heads.Length; c++) { ws[c] = c == flex ? avail - fixedW : widths[c] * S; xs[c] = x; x += ws[c]; }
        // a left-aligned column right after a right-aligned one gets a gap, so the two never read as one
        for (int c = 1; c < heads.Length; c++) if (left[c] && !left[c - 1]) { xs[c] += 18 * S; ws[c] -= 18 * S; }
        for (int c = 0; c < heads.Length; c++) Txt(g, heads[c], Caps, Theme.Faint, xs[c], y + 40 * S, ws[c] - 6 * S, 22 * S, !left[c]);
        using (var pen = new Pen(Theme.White(28))) g.DrawLine(pen, x0, Y(y) + 64 * S, W - 16 * S, Y(y) + 64 * S);
        for (int i = 0; i < rows.Count; i++)
        {
            float ry = y + head + i * row; if (!Vis(ry, row)) continue;
            var rr = new RectangleF(10 * S, ry, W - 20 * S, row);
            if (IsHover(rr)) Theme.Fill(g, new RectangleF(rr.X, Y(rr.Y), rr.Width, rr.Height), 6 * S, Theme.White(9));
            for (int c = 0; c < heads.Length; c++)
            {
                // an agent's name is in that agent's colour wherever it appears; the main column (the thing the row is about) is bold
                var text = rows[i][c]; bool isAgent = data.Members.Any(m => m.Name == text);
                Txt(g, text, c == flex ? Bold : Body, isAgent ? MemberColor(text) : c == flex ? Theme.Text : Theme.Dim, xs[c], ry, ws[c] - 6 * S, row, !left[c]);
            }
            using (var pen = new Pen(Theme.White(14))) g.DrawLine(pen, x0, Y(ry) + row - 1, W - 16 * S, Y(ry) + row - 1);
            var cells = rows[i];
            AddHoverRegion(rr, new Tip(cells[flex], Enumerable.Range(0, heads.Length).Where(c => c != flex && cells[c].Length > 0).Select(c => $"{heads[c]}:  {cells[c]}").ToArray(), rowColor?.Invoke(i) ?? Color.Empty));
        }
        return y + h;
    }

    float StunTable(Graphics g, float y, float W)
    {
        var rows = data.Stun.Select(s => new[] { s.Agent, Fmt.Full(s.Hits), Fmt.Full(s.Damage), Fmt.Full(s.InStun), Fmt.Full(s.OutStun), s.Damage > 0 ? Fmt.Pct(s.InStun / s.Damage * 100) : "" }).ToList();
        return DrawTable(g, y, W, "Damage in and out of stun", new[] { "Agent", "Hits", "Damage", "In stun", "Out of stun", "In-stun share" }, new float[] { 0, 70, 130, 130, 130, 110 },
            new[] { true, false, false, false, false, false }, rows, i => MemberColor(data.Stun[i].Agent));
    }

    float AnomalyTable(Graphics g, float y, float W)
    {
        double total = data.TotalDamage;
        var rows = data.Anomalies.Select(a => new[] { a.Agent, a.Kind + (a.Mv > 0 ? $" ({a.Mv:0.##}%)" : ""), Fmt.Full(a.Hits), Fmt.Full(a.Damage), total > 0 ? Fmt.Pct(a.Damage / total * 100) : "", a.Daze.ToString("0.00") }).ToList();
        return DrawTable(g, y, W, "Anomaly damage", new[] { "Applied by", "Anomaly", "Hits", "Damage", "Share", "Daze" }, new float[] { 140, 0, 60, 130, 80, 80 },
            new[] { true, true, false, false, false, false }, rows, i => CatColor(data.Anomalies[i].Kind), flex: 1);
    }

    float SkillTable(Graphics g, float y, float W)
    {
        var rows = data.Skills.Select(s => new[] { s.Agent, s.Skill, s.SkillId, s.Category, Fmt.Full(s.Hits), Fmt.Full(s.Damage), s.Daze.ToString("0.00") }).ToList();
        return DrawTable(g, y, W, "Damage and daze by skill", new[] { "Agent", "Skill", "Skill ID", "Category", "Hits", "Damage dealt", "Daze" }, new float[] { 110, 0, 80, 120, 56, 116, 76 },
            new[] { true, true, true, true, false, false, false }, rows, i => CatColor(data.Skills[i].Category), flex: 1);
    }

    static List<(double time,float left,float width,string label)> BuffTimelineTicks(double duration,float width,float gap,Func<string,float> measure)
    {
        var result=new List<(double time,float left,float width,string label)>();
        if(width<=0 || !double.IsFinite(duration))return result;
        duration=Math.Max(0,duration);
        string Label(double t)=>t.ToString(t>0&&t<1?"0.###":"0",System.Globalization.CultureInfo.InvariantCulture)+"s";
        float endpointWidth=Math.Min(width,measure(Label(duration)));
        float widest=Math.Max(endpointWidth,measure(new string('8',Math.Max(1,Label(duration).Length-1))+"s"));
        int capacity=Math.Max(1,(int)(width/(widest+gap)));
        double minStep=Math.Max(1,duration/capacity);
        double step=new[]{1d,2d,5d,10d,15d,30d,60d,120d,180d,300d,600d,900d,1800d,3600d,7200d,21600d,43200d,86400d}.FirstOrDefault(n=>n>=minStep);
        if(step==0){double unit=Math.Pow(10,Math.Floor(Math.Log10(minStep)));step=new[]{1d,2d,5d,10d}.First(n=>n*unit>=minStep)*unit;}
        float firstWidth=Math.Min(width,measure("0s"));
        result.Add((0,0,firstWidth,"0s"));
        if(duration==0 || Label(duration)=="0s" || firstWidth+gap+endpointWidth>width)return result;
        float endpointLeft=width-endpointWidth;
        for(double t=step;t<duration;t+=step) {
            string label=Label(t);float labelWidth=Math.Min(width,measure(label));
            float left=Math.Clamp((float)(t/duration*width)-labelWidth/2,0,width-labelWidth);
            var previous=result[^1];
            if(left<previous.left+previous.width+gap || left+labelWidth+gap>endpointLeft)continue;
            result.Add((t,left,labelWidth,label));
        }
        result.Add((duration,endpointLeft,endpointWidth,Label(duration)));
        return result;
    }

    float BuffTable(Graphics g, float y, float W)
    {
        var groups = new[] { "All", "Drive Disc", "W-Engine", "Agent Kit", "Debuff on Enemy" };
        var list = data.Buffs.Where(b => buffGroup == "All" || b.Group == buffGroup).Where(b => showAllBuffs || b.DamageShare > 0).ToList();
        float row = 32 * S, head = 40 * S + 38 * S + 26 * S, h = head + list.Count * row + 10 * S;
        if (!Vis(y, h)) return y + h;
        CardBox(g, 0, y, W, h, "Buff uptimes");
        // filter chips
        float cx = 16 * S, cyy = y + 40 * S;
        foreach (var gr in groups.Append("Show buffs with no damage"))
        {
            bool isToggle = gr == "Show buffs with no damage"; bool on = isToggle ? showAllBuffs : buffGroup == gr;
            float tw = TextRenderer.MeasureText(gr, Small).Width + 22 * S; var r = new RectangleF(cx, Y(cyy), tw, 26 * S);
            Theme.Fill(g, r, 8 * S, on ? Theme.A(Theme.Accent, 60) : Theme.White(12)); Theme.Glass(g, r, 8 * S, fill: 0, lift: 0);
            TextRenderer.DrawText(g, gr, Small, Rectangle.Round(r), on ? Color.FromArgb(150, 205, 255) : Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            var cr = new RectangleF(cx, cyy, tw, 26 * S); var capture = gr; hot.Add((cr, () => { if (isToggle) showAllBuffs = !showAllBuffs; else buffGroup = capture; }));
            cx += tw + 8 * S;
        }
        float avail = W - 32 * S; float[] w = { 130, 0, 190, 70, 230, 150 }; // source, buff, effect, uptime, timeline, damage/buildup
        bool showDmg = true, showLine = true;
        float need() => (w[0] + w[2] + w[3] + (showLine ? w[4] : 0) + (showDmg ? w[5] : 0)) * S; // what the fixed-width columns take
        if (avail - need() < 230 * S) showDmg = false;
        if (avail - need() < 230 * S) showLine = false;
        if (!showDmg) w[5] = 0; if (!showLine) w[4] = 0;
        w[1] = (avail - (w[0] + w[2] + w[3] + w[4] + w[5]) * S) / S;
        string[] heads = { "Source", "Buff", "Effect", "Uptime", showLine ? "Timeline" : "", showDmg ? "Damage / buildup in buff" : "" };
        float x = 16 * S; var xs = new float[6]; var ws = new float[6];
        for (int c = 0; c < 6; c++) { ws[c] = w[c] * S; xs[c] = x; x += ws[c]; }
        float hy = y + 40 * S + 36 * S;
        for (int c = 0; c < 6; c++) if (c != 4) Txt(g, heads[c], Caps, Theme.Faint, xs[c], hy, ws[c] - 6 * S, 22 * S, c == 3);
        // Choose ticks from the actual font/column width, and keep endpoint labels inside the timeline.
        float tlx = xs[4] + 8 * S, tlw = ws[4] - 16 * S;
        if (showLine)
        {
            Txt(g, "Timeline  (white: enemy stunned)", Caps, Theme.Faint, xs[4], hy - 14 * S, ws[4], 14 * S);
            float Measure(string label)=>TextRenderer.MeasureText(g,label,Small,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width;
            foreach (var tick in BuffTimelineTicks(data.Duration,tlw,18*S,Measure))
            {
                Txt(g,tick.label,Small,Theme.Faint,tlx+tick.left,hy+6*S,tick.width,16*S);
            }
        }
        using (var pen = new Pen(Theme.White(28))) g.DrawLine(pen, 16 * S, Y(hy) + 26 * S, W - 16 * S, Y(hy) + 26 * S);
        for (int i = 0; i < list.Count; i++)
        {
            var b = list[i]; float ry = y + head + i * row; if (!Vis(ry, row)) continue;
            var rr = new RectangleF(10 * S, ry, W - 20 * S, row);
            if (IsHover(rr)) Theme.Fill(g, new RectangleF(rr.X, Y(rr.Y), rr.Width, rr.Height), 6 * S, Theme.White(9));
            var holderColor = MemberColor(b.Holder);
            Txt(g, b.Holder, Bold, holderColor, xs[0], ry, ws[0] - 6 * S, row);
            Txt(g, b.Name, Body, Theme.Text, xs[1], ry, ws[1] - 6 * S, row);
            Txt(g, b.Effect, Body, Theme.Dim, xs[2], ry, ws[2] - 6 * S, row);
            Txt(g, Fmt.Pct(b.Uptime), Bold, Theme.Text, xs[3], ry, ws[3] - 6 * S, row, true);
            if (showLine)
            {
                // straight-ended bars in the holder's colour over a faint full-length track
                float ty = Y(ry) + row / 2 - 5 * S, th = 10 * S;
                using (var tb = new SolidBrush(Theme.White(14))) g.FillRectangle(tb, tlx, ty, tlw, th);
                using var sb = new SolidBrush(Theme.A(holderColor, 235));
                float Tx(double t) => tlx + (float)(tlw * Math.Clamp(t, 0, data.Duration) / Math.Max(1, data.Duration));
                foreach (var (s, e) in b.Spans) g.FillRectangle(sb, Tx(s), ty, Math.Max(1.5f * S, Tx(e) - Tx(s)), th);
                // the enemy's stun, in white across the bar: solid where the buff was up, faint where it was not
                using (var faint = new SolidBrush(Theme.White(70))) using (var solid = new SolidBrush(Theme.White(240)))
                    foreach (var (sw0, sw1) in data.StunWindows)
                    {
                        g.FillRectangle(faint, Tx(sw0), ty, Math.Max(1f, Tx(sw1) - Tx(sw0)), th);
                        foreach (var (s, e) in b.Spans)
                        {
                            double a = Math.Max(s, sw0), z = Math.Min(e, sw1);
                            if (z > a) g.FillRectangle(solid, Tx(a), ty, Math.Max(1f, Tx(z) - Tx(a)), th);
                        }
                    }
            }
            if (showDmg) Txt(g, $"{Fmt.Pct(b.DamageShare)}  /  {Fmt.Pct(b.BuildupShare)}", Body, Theme.Dim, xs[5], ry, ws[5] - 6 * S, row);
            if (i < list.Count - 1) using (var pen = new Pen(Theme.White(14))) g.DrawLine(pen, 16 * S, Y(ry) + row - 1, W - 16 * S, Y(ry) + row - 1);
            var bb = b;
            string P(double? v) => v is double d ? Fmt.Pct(d).Replace(".0%", "%") : "-";
            AddHoverRegion(rr, new Tip(bb.Name, new[]
            {
                bb.Group, $"Used by: {bb.Holder}", $"Effect: {bb.Effect}", $"Uptime: {Fmt.Pct(bb.Uptime)} of the {data.Duration:0.0} s fight",
                $"Time up in/out of stun: {P(bb.UpInStun)} / {P(bb.UpOutStun)}",
                $"Direct damage in/out of stun: {P(bb.DmgInStun)} / {P(bb.DmgOutStun)}",
                $"Buildup in/out of stun: {P(bb.BuInStun)} / {P(bb.BuOutStun)}",
            }, holderColor));
        }
        return y + h;
    }
}
