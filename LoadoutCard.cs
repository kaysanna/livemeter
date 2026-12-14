using System.Text.Json;

namespace LiveMeter;

sealed class LoadoutCard : ReportCardSurface
{
    RMember member;
    bool selected, hover;

    public LoadoutCard()
    {
        SetStyle(ControlStyles.Selectable, true);
        AccessibleRole = AccessibleRole.RadioButton;
        Cursor = Cursors.Hand;
        Visible = false;
    }

    internal static string Lookup(SortedDictionary<string, int> names, int id) =>
        names.FirstOrDefault(x => x.Value == id).Key ?? $"ID {id}";
    protected override string WeaponName(int id) => Lookup(CtlData.Weapons, id);
    protected override string SetName(int id) => Lookup(CtlData.Disks, id);

    internal static RMember Describe(LoadoutFile.Agent a)
    {
        var m = new RMember
        {
            AvatarId = a.avatar_id,
            Name = Lookup(CtlData.Avatars, a.avatar_id),
            WeaponId = a.weapon?.id ?? 0,
            WeaponRefine = a.weapon?.refine ?? 0,
            Mindscape = -1
        };
        if (a.mindscape is { ValueKind: JsonValueKind.Object } ms && ms.TryGetProperty("level", out var level) &&
            level.ValueKind == JsonValueKind.Number && level.TryGetInt32(out int n) && n is >= 0 and <= 6)
            m.Mindscape = n;

        var rolls = new Dictionary<int, int>();
        foreach (var d in a.drive_discs)
        {
            m.DiscSets.Add(d.id / 100);
            if (d.slot >= 4)
            {
                int key = d.properties[0].key;
                var name = ReportData.Prop(key);
                if (name.StartsWith("Stat ") || name == "DMG%") name = CtlData.Stats.FirstOrDefault(x => x.Id == key)?.Name ?? name;
                m.Mains.Add(name);
            }
            foreach (var p in d.properties.Skip(1))
                rolls[p.key] = rolls.GetValueOrDefault(p.key) + p.add_value;
        }
        ReportData.FillSubstats(m, rolls);
        if (m.Mains.Count == 0) m.Mains.Add("—");
        if (m.Subs.Count == 0) m.Subs.Add("—");
        return m;
    }

    public void ShowMember(RMember m, bool active)
    {
        member = m;
        selected = TabStop = active;
        Visible = m != null;
        if (m == null) return;
        AccessibleName = $"{m.Name}, ID {m.AvatarId}" + (active ? ", selected" : "");
        AccessibleDescription = string.Join(". ", new[]
        {
            ReportData.AgentInfo(m.AvatarId).label,
            m.Mindscape < 0 ? "" : $"File Mindscape {m.Mindscape} (unchanged by Apply)",
            m.WeaponId == 0 ? "" : $"{WeaponName(m.WeaponId)} R{m.WeaponRefine}",
            SetSummary(m), string.Join(", ", m.Mains), string.Join(", ", m.Subs)
        }.Where(x => x.Length > 0));
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void Paint2(Graphics g)
    {
        if (member is not { } m) return;
        var box = new RectangleF(1, 1, Width - 2, Height - 2);
        var (role, element) = ReportData.AgentInfo(m.AvatarId);
        DrawCardBox(g, box);
        if (hover) Theme.Fill(g, box, 12 * S, Theme.White(7));
        var (x, width) = DrawAgentHeader(g, m, role, element.IsEmpty ? GuiTheme.Accent : element, 1, 1, box.Width);
        Theme.Draw(g, $"ID {m.AvatarId}", Body, Theme.Accent, new Rectangle((int)x, (int)(1 + 52*S), (int)width, (int)(20*S)));
        DrawBuild(g, m, 1, 1 + 82*S, box.Width);
        if (selected || Focused)
        {
            using var pen = new Pen(Focused ? GuiTheme.Text : GuiTheme.Accent, 1.5f * S);
            using var border = Theme.Round(box, 12 * S);
            g.DrawPath(pen, border);
        }
    }
}
