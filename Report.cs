using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LiveMeter;

static class Fmt
{
    public static string N(double v) => v >= 1e6 ? (v / 1e6).ToString("0.00") + "M" : v >= 1e4 ? (v / 1e3).ToString("0.0") + "k" : v.ToString("N0");
    public static string Full(double v) => v.ToString("N0", CultureInfo.InvariantCulture);
    public static string Pct(double v) => v.ToString("0.0", CultureInfo.InvariantCulture) + "%";
    public static string Clock(double s) => $"{(int)s / 60}:{(int)s % 60:00}";
}

sealed class RHit
{
    public double T, Dmg, Daze, Buildup;
    public double? HpAfter;
    public bool DamagingHit;
    public string Agent = "", Target = "", SkillId = "", Skill = "", Tags = "", Category = "";
    public bool Stun, Crit, Anomaly;
    public double ApMult, Mv;     // Mv: the hit's damage ratio in percent (the logger's damage_mv_pct), e.g. an anomaly's 1063.64%
}

sealed class RMember
{
    public string Name = "";
    public int AvatarId, Mindscape, WeaponId, WeaponRefine;
    public PotentialLoadout Potential;
    public List<int> DiscSets = new();
    public List<string> Mains = new(), Subs = new();
    public double Damage, Daze, Dps, Share;
    public bool Bangboo;
}

/// <summary>One row of the buff table: a buff on a holder with one effect, when it was up and how much of the fight's damage fell inside it.</summary>
sealed class RBuff
{
    public string Name = "", Holder = "", Effect = "", Group = "";
    public double Uptime, DamageShare, BuildupShare;
    public double? UpInStun, UpOutStun, DmgInStun, DmgOutStun, BuInStun, BuOutStun; // null when there was nothing to share (no stun, or no buildup)
    public List<(double s, double e)> Spans = new();
}

sealed class RSkill { public string Agent = "", Skill = "", SkillId = "", Category = ""; public int Hits; public double Damage, Daze; }
sealed class RAnomaly { public string Kind = "", Agent = ""; public int Hits; public double Damage, Daze, Mv; }
sealed class RStun { public string Agent = ""; public int Hits; public double Damage, InStun, OutStun; }

/// <summary>Everything the report view shows, worked out from a settled battle's combat-log.json and loadout JSON.</summary>
sealed class ReportData
{
    public string Name = "", Enemy = "";
    public double Duration, TotalDamage, TotalDaze;
    public long? Score;
    public bool BuffEffectsUnavailable;
    public bool Unsettled;
    public double CritPct => Hits.Count(h => h.DamagingHit) is var n && n > 0 ? Hits.Count(h => h.DamagingHit && h.Crit) * 100.0 / n : 0;
    public List<RMember> Members = new();
    public List<RHit> Hits = new();
    public List<RBuff> Buffs = new();
    public List<RSkill> Skills = new();
    public List<RAnomaly> Anomalies = new();
    public List<RStun> Stun = new();
    public List<string> Categories = new();
    public List<(double s, double e)> StunWindows = new();
    public double Dps => Duration > 0 ? TotalDamage / Duration : 0;
    (double time,double dps)[] damageTimeline;
    public (double time,double dps)[] DamageTimeline() => damageTimeline??=Engine.BinDamage(Hits.Select(h=>(h.T,h.Dmg)),Duration);

    // W-Engine, disc-set and agent names bundled in names.json (see build-names.py);
    // an id that is not in it is shown as its id, never guessed
    sealed class AgentEntry { public string name = "", element = "", role = "", color = ""; }
    static readonly Dictionary<int, string> weapons = new(), sets = new();
    static readonly Dictionary<int, AgentEntry> agents = new();
    static ReportData()
    {
        try
        {
            using var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("names.json");
            using var doc = JsonDocument.Parse(s!);
            foreach (var p in doc.RootElement.GetProperty("weapons").EnumerateObject()) if (int.TryParse(p.Name, out var k)) weapons[k] = p.Value.GetString() ?? "";
            foreach (var p in doc.RootElement.GetProperty("sets").EnumerateObject()) if (int.TryParse(p.Name, out var k)) sets[k] = p.Value.GetString() ?? "";
            foreach (var p in doc.RootElement.GetProperty("agents").EnumerateObject())
                if (int.TryParse(p.Name, out var k))
                    agents[k] = new AgentEntry { name = p.Value.GetProperty("name").GetString() ?? "", element = p.Value.GetProperty("element").GetString() ?? "", role = p.Value.GetProperty("role").GetString() ?? "", color = p.Value.GetProperty("color").GetString() ?? "" };
        }
        catch { }
    }
    /// <summary>"Anomaly • Fire" and the element colour for an avatar id, or empty when it is not in the names file.</summary>
    /// <summary>The avatar id for an agent's display name (case ignored), or 0.</summary>
    public static int AgentIdByName(string name)
    {
        static string Norm(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        string n = Norm(Names.Canonical(name));
        foreach (var kv in agents) if (Norm(kv.Value.name) == n) return kv.Key;
        // Native animator names (e.g. Pheony for Phoenix) share the catalog's verified avatar identity.
        foreach (var alias in OverlayCatalog.AnimatorAliases) if (Norm(alias.Key) == n && agents.ContainsKey(alias.Value)) return alias.Value;
        // the game's own names sometimes differ in spacing or length (YiXuan / Yi Xuan, Hugo / Hugo Vlad)
        foreach (var kv in agents) { var m = Norm(kv.Value.name); if (n.Length >= 4 && m.Length >= 4 && (m.StartsWith(n) || n.StartsWith(m))) return kv.Key; }
        return 0;
    }
    public static (string label, Color color) AgentInfo(int id)
    {
        if (!agents.TryGetValue(id, out var a)) return ("", Color.Empty);
        if (a.role.Length == 0 && a.element.Length == 0) return ("", Color.Empty); // newly added agent, details not yet known
        Color c = Color.Empty; try { if (a.color.Length == 7) c = ColorTranslator.FromHtml(a.color); } catch { }
        return ($"{a.role} • {a.element}", c);
    }
    static readonly Dictionary<int, string> props = new()
    {
        [11102] = "HP%", [11103] = "HP", [12102] = "ATK%", [12103] = "Flat ATK", [13102] = "DEF%", [13103] = "DEF", [20103] = "CRIT Rate", [21103] = "CRIT DMG",
        [23103] = "PEN Ratio", [23203] = "Flat PEN", [30502] = "ER", [31203] = "AP", [31402] = "AM", [31603] = "DMG%", [31503] = "DMG%", [31703] = "DMG%", [31803] = "DMG%", [31903] = "DMG%",
    };
    static readonly int[] subOrder = { 12102, 31203, 12103, 23203, 20103, 21103, 11102, 13102 };
    public static string WeaponName(int id) => weapons.TryGetValue(id, out var n) ? n : $"W-Engine {id}";
    public static string SetName(int id) => sets.TryGetValue(id, out var n) ? n : $"Set {id}";
    internal static string Prop(int key) => props.TryGetValue(key, out var n) ? n : $"Stat {key}";

    // ---- reading the logger's columnwise tables ----
    sealed class Tbl
    {
        public List<string> Cols = new(); public Dictionary<string, List<JsonElement>> Dict = new(); public List<JsonElement[]> Rows = new();
        public int Ix(string c) => Cols.IndexOf(c);
        public JsonElement Cell(JsonElement[] r, int ci)
        {
            if (ci < 0 || ci >= r.Length) return default;
            var v = r[ci];
            if (ci >= 0 && Dict.TryGetValue(Cols[ci], out var d) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var k) && k >= 0 && k < d.Count) return d[k];
            return v;
        }
    }
    static Tbl Read(JsonElement e)
    {
        var t = new Tbl();
        foreach (var c in e.GetProperty("columns").EnumerateArray()) t.Cols.Add(c.GetString() ?? "");
        if (e.TryGetProperty("values", out var vals) && vals.ValueKind == JsonValueKind.Object)
            foreach (var p in vals.EnumerateObject()) t.Dict[p.Name] = p.Value.EnumerateArray().ToList();
        foreach (var r in e.GetProperty("rows").EnumerateArray()) t.Rows.Add(r.EnumerateArray().ToArray());
        return t;
    }
    static string S(JsonElement e) => e.ValueKind switch { JsonValueKind.String => e.GetString() ?? "", JsonValueKind.Number => e.GetRawText(), _ => "" };
    static double D(JsonElement e) => e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out var v) ? v : double.TryParse(S(e), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) ? w : 0;

    /// <summary>Null when the folder has no combat-log.json (an old battle, or one the summary has not been made for yet).</summary>
    public static ReportData Load(string folder, string name)
    {
        var logPath = Path.Combine(folder, "combat-log.json");
        if (!File.Exists(logPath)) return LoadUnsettled(folder, name);
        using var doc = JsonDocument.Parse(File.ReadAllBytes(logPath));
        var root = doc.RootElement;
        var r = new ReportData { Name = name, Duration = root.TryGetProperty("durationSeconds", out var du) ? D(du) : 0, Score = ReadScore(folder, root.TryGetProperty("gameVersion", out var version) && version.ValueKind == JsonValueKind.String ? version.GetString() : null) };
        r.BuffEffectsUnavailable = root.TryGetProperty("capture", out var capture)
            && capture.TryGetProperty("detailedStatSources", out var detailed) && detailed.ValueKind == JsonValueKind.False;

        var h = Read(root.GetProperty("hits"));
        int iT = h.Ix("time_s"), iA = h.Ix("attacker"), iTg = h.Ix("target"), iSid = h.Ix("skill_id"), iAb = h.Ix("ability"), iTags = h.Ix("attack_tags"), iDm = h.Ix("damage"),
            iDz = h.Ix("daze"), iBu = h.Ix("anomaly_buildup"), iSt = h.Ix("during_stun"), iCr = h.Ix("crit"), iAp = h.Ix("anomaly_proficiency_multiplier"), iMv = h.Ix("damage_mv_pct"),
            iAs = h.Ix("attacker_stat_sources"), iTs = h.Ix("target_stat_sources"), iHp = h.Ix("enemy_hp_after");
        var targets = new Dictionary<string, int>();
        var effects = new Dictionary<string, List<(string stat, double val)>>();
        foreach (var row in h.Rows)
        {
            var hit = new RHit
            {
                T = D(h.Cell(row, iT)), Agent = Names.Canonical(S(h.Cell(row, iA))), Target = S(h.Cell(row, iTg)), SkillId = S(h.Cell(row, iSid)), Skill = S(h.Cell(row, iAb)),
                Tags = S(h.Cell(row, iTags)), Dmg = D(h.Cell(row, iDm)), Daze = D(h.Cell(row, iDz)), Buildup = D(h.Cell(row, iBu)),
                Stun = S(h.Cell(row, iSt)) == "Yes", Crit = S(h.Cell(row, iCr)) is "Yes" or "Crit", ApMult = iAp >= 0 ? D(h.Cell(row, iAp)) : 0, Mv = iMv >= 0 ? D(h.Cell(row, iMv)) : 0,
            };
            if (double.TryParse(S(h.Cell(row, iHp)), NumberStyles.Float, CultureInfo.InvariantCulture, out var hp)
                && double.IsFinite(hp) && hp >= 0) hit.HpAfter = hp;
            hit.DamagingHit = hit.Dmg > 0;
            hit.Anomaly = hit.SkillId == "anomaly";
            hit.Category = Categorize(hit);
            r.Hits.Add(hit);
            targets[hit.Target] = targets.GetValueOrDefault(hit.Target) + 1;
            if (iAs >= 0) CollectEffects(S(h.Cell(row, iAs)), effects);
            if (iTs >= 0) CollectEffects(S(h.Cell(row, iTs)), effects);
        }
        r.Enemy = targets.OrderByDescending(k => k.Value).Select(k => k.Key).FirstOrDefault() ?? "";
        DamageCredit.ApplyReport(r.Hits, folder);
        // what the enemy dealt to the team is not part of the team's damage; the enemy hitting itself (a counter or execute) is
        r.Hits = r.Hits.Where(x => !(x.Agent == r.Enemy && x.Target != r.Enemy)).ToList();
        r.TotalDamage = r.Hits.Sum(x => x.Dmg); r.TotalDaze = r.Hits.Sum(x => x.Daze);
        if (r.Duration <= 0 && r.Hits.Count > 0) r.Duration = r.Hits.Max(x => x.T);

        // team: the loadout's avatars, named in team order from the starting stats (the same order the result lists them in)
        var order = new List<string>();
        if (root.TryGetProperty("startingStats", out var ss))
            foreach (var m in ss.EnumerateArray()) { var n = Names.Canonical(m.TryGetProperty("member", out var mm) ? mm.GetString() ?? "" : ""); if (n.Length > 0 && !order.Contains(n)) order.Add(n); }
        var bangboos = r.Hits.Where(x => x.SkillId.StartsWith("54") && x.SkillId.Length == 7).Select(x => x.Agent).ToHashSet();
        var agentNames = order.Where(n => !bangboos.Contains(n) && n != r.Enemy).ToList();
        foreach (var n in r.Hits.Select(x => x.Agent).Distinct().Where(n => !agentNames.Contains(n) && !bangboos.Contains(n) && n != r.Enemy)) agentNames.Add(n);
        var loadPath = Directory.EnumerateFiles(folder, "endbattle_*_loadout.json").FirstOrDefault();
        var avatars = new List<JsonElement>();
        if (loadPath != null) try { using var ld = JsonDocument.Parse(File.ReadAllBytes(loadPath)); foreach (var a in ld.RootElement.GetProperty("avatars").EnumerateArray()) avatars.Add(a.Clone()); } catch { }
        for (int i = 0; i < agentNames.Count; i++)
        {
            var m = new RMember { Name = agentNames[i] };
            if (i < avatars.Count) FillLoadout(m, avatars[i]);
            r.Members.Add(m);
        }
        foreach (var b in bangboos) r.Members.Add(new RMember { Name = b, Bangboo = true });
        foreach (var m in r.Members)
        {
            m.Damage = r.Hits.Where(x => x.Agent == m.Name).Sum(x => x.Dmg); m.Daze = r.Hits.Where(x => x.Agent == m.Name).Sum(x => x.Daze);
            m.Dps = r.Duration > 0 ? m.Damage / r.Duration : 0; m.Share = r.TotalDamage > 0 ? m.Damage / r.TotalDamage * 100 : 0;
        }

        r.StunWindows = BuildStun(root, r.Hits, r.Duration);
        r.BuildTables();
        if (root.TryGetProperty("buffSpans", out var bs)) r.BuildBuffs(Read(bs), effects);
        return r;
    }

    // A settlement is optional: abandoned attempts still have native hit logs.
    // Read a snapshot only; never generate or modify files in the capture folder.
    static ReportData LoadUnsettled(string folder, string name)
    {
        if (!Directory.Exists(folder)) return null;
        var feed = Directory.GetFiles(folder, "damage-live-*.tsv").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
            ?? Directory.GetFiles(folder, "damage-result-*.tsv").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        if (feed == null) return null;
        var engine = new Engine { Frozen = true }; engine.LoadClock(folder);
        var decoder = new ResultFeed();
        void ReadLines(string path, Action<string> accept) {
            var tail = new Tail(path);
            for (List<string> batch; (batch = tail.Read()).Count > 0;) foreach (var line in batch) accept(line);
        }
        ReadLines(Path.Combine(folder,"hits.tsv"), line => { engine.HitConfig(line); decoder.Config(line); });
        ReadLines(Path.Combine(folder,"state.tsv"), engine.State);
        var raw = new List<string[]>();
        ReadLines(feed, line => {
            engine.Feed(line);
            var normalized = decoder.Normalize(line);
            if (string.IsNullOrEmpty(normalized) || normalized[0]=='#' || normalized.StartsWith("sequence")) return;
            var cells=normalized.Split('\t'); if(cells.Length>=10) raw.Add(cells);
        });
        if (engine.FeedRows == 0) return null;
        var r = new ReportData { Name=name, Unsettled=true, BuffEffectsUnavailable=true, Duration=engine.Damage().fight };
        var adjusted = engine.Team.Recent.Where(hit => hit.Dmg != hit.Recorded).ToDictionary(hit => hit.Order, hit => hit.Dmg);
        double origin=Math.Max(0,engine.FirstHit);
        foreach(var f in raw) {
            var code=Names.Codename((f[9].Length>0?f[9]:f[8]).TrimStart('#'));
            string attacker=f[2].ToLowerInvariant(), target=f[3].ToLowerInvariant();
            bool self=attacker==target && code.StartsWith("Monster_",StringComparison.Ordinal);
            if(code.Length==0 || code.StartsWith("Monster_",StringComparison.Ordinal)&&!self)continue;
            double Number(int i)=>double.TryParse(f[i],NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)?n:0;
            string agent=self?"Counter or execute (enemy self-hit)":code=="Player"?engine.EntityName.GetValueOrDefault(attacker,"Anomalies and effects"):Names.Display(code);
            var hit=new RHit { T=Math.Max(0,engine.CombatTime(Number(1)/1000)-origin), Agent=agent, Target=target,
                Dmg=Number(4), Crit=f[5]!="0", Daze=Number(6), Buildup=Number(7), Skill=f[8], SkillId=f.Length>10?f[10]:"", Tags=f[9] };
            hit.DamagingHit = hit.Dmg > 0;
            if (f.Length > 14 && long.TryParse(f[14], out var stamp) && adjusted.TryGetValue(stamp, out var applied))
                hit.Dmg = applied;
            hit.Category=Categorize(hit); r.Hits.Add(hit);
        }
        r.TotalDamage=r.Hits.Sum(h=>h.Dmg); r.TotalDaze=r.Hits.Sum(h=>h.Daze);
        r.Enemy=engine.Enemies.Values.Select(e=>e.Name).FirstOrDefault()??"";
        foreach(var group in r.Hits.GroupBy(h=>h.Agent).Where(g=>g.Any(h=>h.Dmg!=0||h.Daze!=0||h.Buildup!=0))) {
            var member=new RMember { Name=group.Key, AvatarId=AgentIdByName(group.Key), Mindscape=-1, Bangboo=group.Key.EndsWith("(Bangboo)"), Damage=group.Sum(h=>h.Dmg), Daze=group.Sum(h=>h.Daze) };
            member.Dps=r.Duration>0?member.Damage/r.Duration:0;member.Share=r.TotalDamage>0?member.Damage/r.TotalDamage*100:0;
            r.Members.Add(member);
        }
        r.StunWindows=engine.StunTimeline();
        r.BuildTables(); return r;
    }

    public static long? ReadScore(string folder, string client = null)
    {
        try
        {
            var packet = Directory.EnumerateFiles(folder, "endbattle_*.pb").FirstOrDefault();
            if (packet == null) return null;
            if (string.IsNullOrEmpty(client))
            {
                var log = Path.Combine(folder, "combat-log.json");
                if (File.Exists(log))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllBytes(log));
                        if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("gameVersion", out var version) && version.ValueKind == JsonValueKind.String)
                            client = version.GetString();
                    }
                    catch (JsonException) { } // Preserve legacy packet reading when old report metadata is malformed.
                }
            }
            return SettlementScore.Read(File.ReadAllBytes(packet), client);
        }
        catch { return null; }
    }
    /// <summary>When the battle began, from battle.txt's awake time, or null.</summary>
    public static DateTime? ReadStart(string folder)
    {
        try
        {
            var f = Path.Combine(folder, "battle.txt"); if (!File.Exists(f)) return null;
            foreach (var line in File.ReadLines(f)) if (line.StartsWith("awake_unix_ms=") && long.TryParse(line[14..], out var ms)) return DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime;
        }
        catch { }
        return null;
    }

    static void FillLoadout(RMember m, JsonElement a)
    {
        if (a.TryGetProperty("avatar_id", out var id)) m.AvatarId = id.GetInt32();
        if (a.TryGetProperty("mindscape", out var ms) && ms.ValueKind == JsonValueKind.Object && ms.TryGetProperty("level", out var lv)) m.Mindscape = lv.GetInt32();
        m.Potential = PotentialLoadout.Read(a);
        if (a.TryGetProperty("weapon", out var w) && w.ValueKind == JsonValueKind.Object) { m.WeaponId = w.TryGetProperty("id", out var wi) ? wi.GetInt32() : 0; m.WeaponRefine = w.TryGetProperty("refine", out var rf) ? rf.GetInt32() : 0; }
        var rolls = new Dictionary<int, int>();
        if (a.TryGetProperty("drive_discs", out var discs))
            foreach (var d in discs.EnumerateArray())
            {
                int did = d.GetProperty("id").GetInt32(), slot = d.TryGetProperty("slot", out var sl) ? sl.GetInt32() : 0;
                m.DiscSets.Add(did / 100);
                var plist = d.GetProperty("properties").EnumerateArray().ToList();
                if (plist.Count == 0) continue;
                if (slot >= 4) m.Mains.Add(Prop(plist[0].GetProperty("key").GetInt32()));
                foreach (var p in plist.Skip(1)) { int k = p.GetProperty("key").GetInt32(); rolls[k] = rolls.GetValueOrDefault(k) + (p.TryGetProperty("add_value", out var av) ? av.GetInt32() : 0); }
            }
        FillSubstats(m, rolls);
    }

    internal static void FillSubstats(RMember m, Dictionary<int, int> rolls)
    {
        // the substats the character leans on: the three most rolled, shown in a fixed order
        var top = rolls.Where(k => k.Value > 2).OrderByDescending(k => k.Value).Take(3).Select(k => k.Key).OrderBy(k => Array.IndexOf(subOrder, k) is var ix && ix < 0 ? 99 : ix).ToList();
        foreach (var k in top) m.Subs.Add($"{rolls[k]} {Prop(k)}");
    }

    static readonly Regex srcNum = new(@"^(.*?)\s(-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?)$", RegexOptions.Compiled);
    /// <summary>"STAT total (mode) = Buff (Holder) value + Buff2 (Holder) value" -> buff label -> (stat, value).</summary>
    static void CollectEffects(string text, Dictionary<string, List<(string, double)>> into)
    {
        if (text.Length == 0) return;
        foreach (var seg in text.Split("; "))
        {
            int eq = seg.IndexOf(" = ", StringComparison.Ordinal); if (eq < 0) continue;
            var head = seg[..eq]; int sp = head.IndexOf(' '); if (sp < 0) continue;
            var stat = head[..sp];
            foreach (var part in seg[(eq + 3)..].Split(" + "))
            {
                var m = srcNum.Match(part.Trim()); if (!m.Success) continue;
                var label = m.Groups[1].Value;
                if (label.StartsWith("initial value") || label.StartsWith("slot ") || label.StartsWith("attacker's") || label.StartsWith("hit direction")) continue;
                if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) continue;
                if (!into.TryGetValue(label, out var l)) into[label] = l = new();
                if (!l.Any(x => x.Item1 == stat && Math.Abs(x.Item2 - v) < 1e-9)) l.Add((stat, v));
            }
        }
    }

    static string Categorize(RHit h)
    {
        if (h.Anomaly) { var s = h.Skill; int p = s.IndexOf(' '); return p > 0 ? s[..p] : s; }
        var ab = h.Skill; int c = ab.IndexOf(':');
        if (c > 0)
        {
            var pre = ab[..c].Trim();
            return pre switch
            {
                "EX Special Attack" => "EX Special", "Active Skill" => "Bangboo", "Assist" => "Quick Assist", "Core Passive" => "EX Special",
                _ => pre,
            };
        }
        if (h.SkillId.StartsWith("54") && h.SkillId.Length == 7) return "Bangboo";
        if (h.Tags.Contains("AttackSpecial") || h.Tags.Contains("NormalSp")) return "Special Attack";
        return ab.Length == 0 ? "Other" : (h.Tags.Contains("ExSpecial") || h.Tags.Contains("Special") ? "EX Special" : "Other");
    }

    /// <summary>When the enemy was stunned: the start and end rows of the logger's stun timer, or the stretches of hits flagged "during stun" when a log has no timer.</summary>
    static List<(double s, double e)> BuildStun(JsonElement root, List<RHit> hits, double duration)
    {
        var res = new List<(double s, double e)>();
        if (root.TryGetProperty("stunTimer", out var st))
            try
            {
                var t = Read(st); int iT = t.Ix("time_s"), iE = t.Ix("event"); double? open = null; double last = 0;
                foreach (var row in t.Rows.OrderBy(r => D(t.Cell(r, iT))))
                {
                    var ev = S(t.Cell(row, iE)); var tm = D(t.Cell(row, iT)); last = tm;
                    if (ev == "start" && open == null) open = tm;
                    else if (ev == "end" && open != null) { res.Add((open.Value, tm)); open = null; }
                }
                if (open != null) res.Add((open.Value, Math.Max(last, open.Value)));
            }
            catch { res.Clear(); }
        if (res.Count == 0)
        {
            var ts = hits.Where(h => h.Stun).Select(h => h.T).OrderBy(x => x).ToList();
            if (ts.Count > 0)
            {
                double s = ts[0], p = ts[0];
                foreach (var x in ts.Skip(1)) { if (x - p > 2) { res.Add((s, p)); s = x; } p = x; }
                res.Add((s, p));
            }
        }
        return res.Select(w => (Math.Max(0, w.s), Math.Min(duration, w.e))).Where(w => w.Item2 > w.Item1).ToList();
    }
    static double Overlap(List<(double s, double e)> a, List<(double s, double e)> b)
    {
        double sum = 0;
        foreach (var (s1, e1) in a) foreach (var (s2, e2) in b) sum += Math.Max(0, Math.Min(e1, e2) - Math.Max(s1, s2));
        return sum;
    }
    static double? Share(double part, double whole) => whole > 1e-9 ? part / whole * 100 : null;

    void BuildTables()
    {
        var names = Members.Select(m => m.Name).ToHashSet();
        var mine = Hits.Where(h => names.Contains(h.Agent)).ToList();
        Categories = mine.Select(h => h.Category).Distinct().OrderBy(c => c).ToList();
        Stun = mine.GroupBy(h => h.Agent).Select(g => new RStun { Agent = g.Key, Hits = g.Count(), Damage = g.Sum(x => x.Dmg), InStun = g.Where(x => x.Stun).Sum(x => x.Dmg), OutStun = g.Where(x => !x.Stun).Sum(x => x.Dmg) })
            .OrderByDescending(s => s.Damage).ToList();
        Skills = mine.GroupBy(h => (h.Agent, h.Skill, h.SkillId)).Select(g => new RSkill
        { Agent = g.Key.Agent, Skill = g.Key.Skill.Length == 0 ? "(unnamed)" : g.Key.Skill, SkillId = g.Key.SkillId, Category = g.First().Category, Hits = g.Count(), Damage = g.Sum(x => x.Dmg), Daze = g.Sum(x => x.Daze) })
            .OrderByDescending(s => s.Damage).ThenByDescending(s => s.Daze).ToList();
        Anomalies = mine.Where(h => h.Anomaly).GroupBy(h => (h.Agent, Kind: AnomalyKind(h.Skill), Mv: Math.Round(h.Mv, 2)))
            .Select(g => new RAnomaly { Agent = g.Key.Agent, Kind = g.Key.Kind, Mv = g.Key.Mv, Hits = g.Count(), Damage = g.Sum(x => x.Dmg), Daze = g.Sum(x => x.Daze) })
            .OrderByDescending(a => a.Damage).ToList();
    }
    static string AnomalyKind(string ability) { int p = ability.IndexOf(' '); return p > 0 ? ability[..p] : ability; }

    static readonly Regex camel = new(@"(?<=[a-z0-9])(?=[A-Z])", RegexOptions.Compiled);
    /// <summary>"BossFight51_Buff_03_BaseBuff (Remielle)" -> "Boss Fight51 Buff 03 Base Buff"</summary>
    public static string Pretty(string buff)
    {
        var s = Regex.Replace(buff, @"\s*\(default modifier\)", "");
        var setM = Regex.Match(s, @"Suit\w*?504(\d{3})\d{2}");
        if (setM.Success) return SetName(int.Parse(setM.Groups[1].Value)) + " set bonus";
        var w2 = Regex.Match(s, @"^W(\d{5})_");
        if (w2.Success && weapons.ContainsKey(int.Parse(w2.Groups[1].Value))) return WeaponName(int.Parse(w2.Groups[1].Value)) + " " + Pretty(s[w2.Length..]);
        var wM = Regex.Match(s, @"Weapon_(?:Ability_)?(\d{5})");
        if (wM.Success && weapons.ContainsKey(int.Parse(wM.Groups[1].Value))) return WeaponName(int.Parse(wM.Groups[1].Value)) + Pretty(s[(wM.Index + wM.Length)..].Trim('_', ' ')).Insert(0, s.Length > wM.Index + wM.Length ? " " : "").TrimEnd();
        s = Regex.Replace(s, @"\s*\([^()]*\)\s*$", "");
        s = s.Replace('_', ' ');
        s = camel.Replace(s, " ");
        return Regex.Replace(s, @"\s+", " ").Trim();
    }

    static readonly string[] internalStats = { "SPThreashold", "SPPositionShow", "NoHitEffect", "BlockState", "NoDamage", "NoElementAbnormalHitAnimator", "ImmediatelyBreakFrozen", "Backstab" };
    static bool Shown(string stat, double v) => Math.Abs(v) > 1e-9 && !internalStats.Any(i => stat.StartsWith(i));

    static string EffectText(string stat, double v)
    {
        var name = Pretty(stat.Replace("_", " ")).Replace("Delta", "").Trim();
        if (stat == "ElementMysteryDelta") return $"{v:0.##} AP";
        if (stat == "BaseAttackDelta") return $"{v:0.##} ATK";
        if (stat.StartsWith("AbnormalResistDelta")) return $"{v:0.##} {Pretty(stat).Replace(" Delta", "")}";
        if (stat.Contains("Ratio") || stat.Contains("Percentage") || stat.StartsWith("Critical") || stat == "DamageTakeRatio") return $"{v * 100:0.##}% {name.Replace(" Ratio", "")}";
        return $"{v:0.##} {name}";
    }

    void BuildBuffs(Tbl b, Dictionary<string, List<(string stat, double val)>> effects)
    {
        int iB = b.Ix("buff"), iH = b.Ix("holder"), iS = b.Ix("start_s"), iE = b.Ix("end_s");
        var spansBy = new Dictionary<(string buff, string holder), List<(double s, double e)>>();
        foreach (var row in b.Rows)
        {
            var buff = S(b.Cell(row, iB)); var holder = S(b.Cell(row, iH));
            double s = D(b.Cell(row, iS)); var ev = b.Cell(row, iE); double e = ev.ValueKind == JsonValueKind.Number ? D(ev) : Duration;
            s = Math.Max(0, s); e = Math.Min(Duration, e); if (e <= s) continue;
            if (!spansBy.TryGetValue((buff, holder), out var l)) spansBy[(buff, holder)] = l = new();
            l.Add((s, e));
        }
        var buildupTotal = Hits.Sum(h => h.Buildup);
        var stun = StunWindows; double stunTime = stun.Sum(w => w.e - w.s), outTime = Math.Max(0, Duration - stunTime);
        double dmgStun = 0, dmgOut = 0, buStun = 0, buOut = 0;
        foreach (var h in Hits) { if (InAny(stun, h.T)) { dmgStun += h.Dmg; buStun += h.Buildup; } else { dmgOut += h.Dmg; buOut += h.Buildup; } }
        var members = Members.Select(m => m.Name).ToHashSet();
        foreach (var ((buff, holder), list) in spansBy)
        {
            bool unmeasured = !effects.TryGetValue(buff, out var eff0);
            if (unmeasured && !BuffEffectsUnavailable) continue;
            var eff = unmeasured ? new List<(string stat, double val)> { ("", 0) } : eff0.Where(x => Shown(x.stat, x.val)).ToList();
            if (eff.Count == 0) continue;
            var merged = Merge(list);
            double up = merged.Sum(x => x.e - x.s);
            double dmgIn = 0, buIn = 0, dIs = 0, dOs = 0, bIs = 0, bOs = 0;
            foreach (var h in Hits)
            {
                if (!InAny(merged, h.T)) continue;
                dmgIn += h.Dmg; buIn += h.Buildup;
                if (InAny(stun, h.T)) { dIs += h.Dmg; bIs += h.Buildup; } else { dOs += h.Dmg; bOs += h.Buildup; }
            }
            double upIn = Overlap(merged, stun), upOut = up - upIn;
            string group = holder == Enemy ? "Debuff on Enemy" : buff.Contains("Suit", StringComparison.OrdinalIgnoreCase) || buff.Contains("EquipSuit") ? "Drive Disc"
                : buff.StartsWith("Weapon", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(buff, @"^W\d{4,}") ? "W-Engine" : members.Contains(holder) ? "Agent Kit" : "Other";
            foreach (var (stat, val) in eff)
                Buffs.Add(new RBuff
                {
                    Name = Pretty(buff), Holder = holder, Effect = unmeasured ? "Effect not recorded" : EffectText(stat, val), Group = group, Spans = merged,
                    Uptime = Duration > 0 ? up / Duration * 100 : 0, DamageShare = TotalDamage > 0 ? dmgIn / TotalDamage * 100 : 0, BuildupShare = buildupTotal > 0 ? buIn / buildupTotal * 100 : 0,
                    UpInStun = Share(upIn, stunTime), UpOutStun = Share(upOut, outTime), DmgInStun = Share(dIs, dmgStun), DmgOutStun = Share(dOs, dmgOut), BuInStun = Share(bIs, buStun), BuOutStun = Share(bOs, buOut),
                });
        }
        Buffs = Buffs.OrderByDescending(x => x.Uptime).ThenBy(x => x.Name).ThenBy(x => x.Holder).ToList();
    }

    static List<(double s, double e)> Merge(List<(double s, double e)> spans)
    {
        var res = new List<(double s, double e)>();
        foreach (var (s, e) in spans.OrderBy(x => x.s))
            if (res.Count > 0 && s <= res[^1].e + 0.05) res[^1] = (res[^1].s, Math.Max(res[^1].e, e)); else res.Add((s, e));
        return res;
    }
    static bool InAny(List<(double s, double e)> spans, double t) { foreach (var (s, e) in spans) if (t >= s && t <= e) return true; return false; }
}
