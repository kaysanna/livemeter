using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace LiveMeter;

/// <summary>Codename -> in-game name, from the same table the combat-log summaries use.</summary>
static class Names
{
    static readonly Dictionary<string, string> table = Load();
    static readonly string[] codes = table.Keys.OrderByDescending(k => k.Length).ToArray();
    static readonly Regex generic = new(@"^(?:(?:Bangboo|Monster)_)?[^_]+", RegexOptions.Compiled);

    static Dictionary<string, string> Load()
    {
        var map = new Dictionary<string, string>();
        try
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("codenames.json");
            using var doc = JsonDocument.Parse(s!);
            foreach (var p in doc.RootElement.GetProperty("names").EnumerateObject())
                map[p.Name] = p.Value.GetProperty("name").GetString() ?? p.Name;
        }
        catch { }
        return map;
    }

    /// <summary>The codename a name starts with: a known one, else the first token (Bangboo_/Monster_ keep the next).</summary>
    public static string Codename(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        foreach (var c in codes) if (value == c || value.StartsWith(c + "_", StringComparison.Ordinal)) return c;
        var m = generic.Match(value);
        return m.Success ? m.Value : "";
    }

    public static IEnumerable<KeyValuePair<string,string>> EnemyCatalog => table.Where(p=>p.Key.StartsWith("Monster_",StringComparison.Ordinal)&&p.Value!=p.Key);

    public static string Canonical(string name) => name.Equals("CampusLead",StringComparison.OrdinalIgnoreCase) || name.Equals("Lindverne",StringComparison.OrdinalIgnoreCase) ? "Sunbringer" : name.Equals("Hugie",StringComparison.OrdinalIgnoreCase) ? "Hughie" : name.Equals("Cecilia",StringComparison.OrdinalIgnoreCase) ? "Secilia" : name;
    public static string Display(string code) => Canonical(
        table.TryGetValue(code, out var n) ? n : code.StartsWith("Bangboo_") ? code[8..] + " (Bangboo)" : code.EndsWith("Origin") && code.Length > 6 ? Display(code[..^6]) : code);
}

// Keep one hit shared by the team and the agent so a late HP write also
// updates rolling DPS and the chart without moving the hit in time.
sealed record MeterHit(double Recorded, bool Crit, double Daze, double Buildup, string Skill, double Capture, string Target, long Order)
{
    public double Dmg = Recorded;
    public Agent Owner;
}

sealed class Agent
{
    public string Name;
    public double Damage, Daze, Buildup;
    public int Hits, Crits;
    public readonly List<MeterHit> Recent = new();
    public readonly Dictionary<string, (double dmg, int hits)> Skills = new();
    public Agent(string name) { Name = name; }
}

sealed class Buff
{
    public string Holder, Name;
    public readonly List<(double s, double e)> Done = new();
    public int Applications, Peak;
}

/// <summary>Turns the logger's live rows (damage-live-*.tsv, state.tsv) into damage, DPS and buff uptime.</summary>
sealed class Engine
{
    readonly ResultFeed resultFeed = new();
    readonly CombatHud hud = new();
    bool hudCaptureActive = true;
    public void SetHudCaptureActive(bool active) { lock(Gate) hudCaptureActive=active; }
    public bool LiveBuffsActive { get { lock (Gate) return hudCaptureActive && !Frozen && FirstHit >= 0; } }
    public void AnimationEvent(string line) { lock (Gate) hud.Event(line); }
    public void HitConfig(string line) { lock (Gate) { resultFeed.Config(line); hud.Config(line); } }
    public object HudEvidence() { lock (Gate) return hud.Evidence(); }
    readonly BattleClock clock = new();
    long clockRevision;
    public void Clock(string line) { lock (Gate) {clock.Feed(line);clockRevision++;} }
    public void LoadClock(string folder)
    {
        var tail = new Tail(System.IO.Path.Combine(folder, "timescale.tsv"));
        foreach (var line in tail.Read()) Clock(line);
    }
    public readonly object Gate = new();
    public double FirstHit = -1, LastT, WallAtLastT;
    // Legacy fallback without a recorded game clock: exclude long gaps between damage.
    public double ActiveSecs, LastDmgT = -1;
    public const double IdleGap = 5;
    double firstDamageCapture = -1, lastDamageCapture = -1, lastObservedCapture;
    const string Generic = "Anomalies and effects";
    readonly DamageCredit credit = new();
    readonly Dictionary<string, List<MeterHit>> pending = new();

    static void Credit(Agent a, MeterHit r, int sign, bool skills)
    {
        a.Damage += sign * r.Dmg; a.Hits += sign; if (r.Crit) a.Crits += sign; a.Daze += sign * r.Daze; a.Buildup += sign * r.Buildup;
        if (r.Recorded > 0) { if (sign > 0) a.Recent.Add(r); else a.Recent.Remove(r); }
        if (!skills) return;
        if (sign > 0) r.Owner = a;
        var s = a.Skills.GetValueOrDefault(r.Skill);
        var next = (s.dmg + sign * r.Dmg, s.hits + sign);
        if (next.Item2 <= 0) a.Skills.Remove(r.Skill); else a.Skills[r.Skill] = next;
    }
    void AdjustDamage(MeterHit hit, double amount)
    {
        double delta = amount - hit.Dmg;
        hit.Dmg = amount;
        Team.Damage += delta;
        hit.Owner.Damage += delta;
        var skill = hit.Owner.Skills[hit.Skill];
        hit.Owner.Skills[hit.Skill] = (skill.dmg + delta, skill.hits);
        timelineRows = -1;
        timelineAt = -1000;
    }
    public double FightTime(double now) => clock.Available && firstDamageCapture >= 0
        ? Math.Max(0, now - clock.Map(firstDamageCapture))
        : ActiveSecs + (LastDmgT >= 0 ? Math.Min(IdleGap, Math.Max(0, now - LastDmgT)) : 0);
    public readonly Dictionary<string, Agent> Agents = new();
    public readonly Agent Team = new("Team");
    public readonly Dictionary<string, string> EntityName = new();
    public readonly Dictionary<string, double> Taken = new();
    public readonly Dictionary<string, Agent> Enemies = new();
    public double TakenTotal;
    public long FeedRows, StateRows;
    readonly Dictionary<(string holder, string name), Buff> buffs = new();
    readonly Dictionary<string, (Buff buff, double start)> open = new();
    readonly Dictionary<string, (double capture, double remaining, bool running)> buffTimers = new();
    readonly Dictionary<string, string> abilityOf = new(); // modifier instance -> the set ability it belongs to (state.tsv modN rows)
    readonly List<(double capture,string instance,string holder,bool attach)> stunEvents=new();
    static readonly Regex noise = new(@"^(__|Check|AFK|WalkToRun|Reflect|Default)", RegexOptions.Compiled);
    public double Window = 10;

    public void Reset(bool newCapture = false)
    {
        lock (Gate)
        {
            FirstHit = -1; LastT = 0; WallAtLastT = 0; ActiveSecs = 0; LastDmgT = -1; FeedRows = StateRows = 0; TakenTotal = 0;
            Agents.Clear(); Team.Damage = Team.Daze = Team.Buildup = 0; Team.Hits = Team.Crits = 0;
            Team.Recent.Clear(); Team.Skills.Clear();timelineRows=-1;timelineClock=-1;timelineAt=-1000;timelineCache=Array.Empty<(double,double)>();
            EntityName.Clear(); pending.Clear(); Taken.Clear(); Enemies.Clear(); buffs.Clear(); open.Clear(); buffTimers.Clear(); abilityOf.Clear();
            stunEvents.Clear(); credit.Clear();
            firstDamageCapture = lastDamageCapture = -1;
            lastObservedCapture = 0;
            clock.Clear();
            hud.Clear();
            if (newCapture) resultFeed.Clear();
        }
    }

    static double D(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    void Touch(double t) { if (t > LastT) { LastT = t; WallAtLastT = Environment.TickCount64 / 1000.0; } }

    /// <summary>One damage-live row: sequence elapsed_ms attacker target damage crit daze buildup ability prop.</summary>
    public void Feed(string line)
    {
        line = resultFeed.Normalize(line);
        if (line == null) return;
        if (line.Length == 0 || line[0] == '#' || line.StartsWith("sequence", StringComparison.Ordinal)) return;
        var f = line.Split('\t');
        if (f.Length < 10) return;
        double capture = D(f[1]) / 1000.0, t = clock.Map(capture), dmg = D(f[4]);
        string attacker = f[2].ToLowerInvariant(), target = f[3].ToLowerInvariant(), ability = f[8], prop = f[9];
        var code = Names.Codename((prop.Length > 0 ? prop : ability).TrimStart('#'));
        // The HUD counts activations/procs even when their damage was absorbed or zero.
        // Observe before damage-only early returns; damage accounting below is unchanged.
        if (!code.StartsWith("Monster_",StringComparison.Ordinal))
            lock (Gate) hud.Hit(EntityName.GetValueOrDefault(attacker,code.Length>0?Names.Display(code):""),attacker,target,prop,f.Length>10?(int)D(f[10]):0,f.Length>11?f[11]:"",capture,f[0],f.Length>12?f[12]:"",f.Length>13?D(f[13]):0);
        if (code.Length == 0)
        {
            return;
        }
        lock (Gate)
        {
            lastObservedCapture = Math.Max(lastObservedCapture, capture);
            FeedRows++; Touch(t);
            // an enemy entity damaging itself is an execute or counter event landing on the enemy, so it counts as damage dealt
            bool selfHit = attacker == target && code.StartsWith("Monster_", StringComparison.Ordinal);
            if (code.StartsWith("Monster_", StringComparison.Ordinal) && !selfHit)
            {
                // an enemy hitting one of us (or a part event on the enemy itself)
                if (!Enemies.TryGetValue(attacker, out var en)) Enemies[attacker] = en = new Agent(Names.Display(code));
                if (dmg > 0)
                {
                    var who = EntityName.TryGetValue(target, out var n) ? n : "ally ..." + target[^Math.Min(5, target.Length)..];
                    Taken[who] = Taken.GetValueOrDefault(who) + dmg; TakenTotal += dmg;
                }
                return;
            }
            // Anomaly and status ticks carry the owning character's entity as attacker, so they are credited to that character.
            // If that entity has not been seen on a normal hit yet, they wait in the shared row and move over once it is.
            bool shared = code == "Player" && !selfHit;
            string name = selfHit ? "Counter or execute (enemy self-hit)"
                : shared ? (EntityName.TryGetValue(attacker, out var known) ? known : Generic)
                : Names.Display(code);
            bool learning = !selfHit && !shared;
            if (learning) EntityName[attacker] = name;
            if (!Agents.TryGetValue(name, out var a)) Agents[name] = a = new Agent(name);
            if (dmg <= 0 && D(f[6]) == 0 && D(f[7]) == 0) { a.Hits++; return; }
            if (FirstHit < 0 && dmg > 0) FirstHit = t;
            if (dmg > 0)
            {
                if (firstDamageCapture < 0) firstDamageCapture = capture;
                lastDamageCapture = Math.Max(lastDamageCapture, capture);
                if (LastDmgT >= 0 && t > LastDmgT && t - LastDmgT <= IdleGap) ActiveSecs += t - LastDmgT;
                if (t > LastDmgT) LastDmgT = t;
            }
            var skill = ability.Length > 0 ? ability : Regex.Replace(prop[(code.Length + 1 <= prop.Length ? code.Length + 1 : 0)..], @"_?AttackProperty.*$", "", RegexOptions.IgnoreCase);
            long order = f.Length > 14 && long.TryParse(f[14], out var stamp) ? stamp : 0;
            var raw = new MeterHit(dmg, f[5] != "0", D(f[6]), D(f[7]), skill, capture, target, order);
            Credit(a, raw, 1, true); Credit(Team, raw, 1, false);
            if (dmg > 0) credit.HitAdded();
            if (shared && name == Generic)
            {
                if (!pending.TryGetValue(attacker, out var waiting)) pending[attacker] = waiting = new List<MeterHit>();
                waiting.Add(raw);
            }
            if (learning && pending.Remove(attacker, out var moved) && Agents.TryGetValue(Generic, out var generic))
                foreach (var m in moved) { Credit(generic, m, -1, true); Credit(a, m, 1, true); }
        }
    }

    // History summaries need only the HP rows, without replaying all HUD events and buffs.
    public void LoadHealth(string folder)
    {
        try { lock (Gate) credit.ReadState(Path.Combine(folder, "state.tsv")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { credit.Clear(); }
    }

    /// <summary>One state.tsv row, including the HP writes used for killing blows.</summary>
    public void State(string line)
    {
        if (line.Length < 8) return;
        int i1 = line.IndexOf('\t'); if (i1 < 0) return;
        int i2 = line.IndexOf('\t', i1 + 1); if (i2 < 0) return;
        if (double.TryParse(line.AsSpan(0, i1), NumberStyles.Float, CultureInfo.InvariantCulture, out var eventMs) && double.IsFinite(eventMs))
            lock (Gate) lastObservedCapture = Math.Max(lastObservedCapture, eventMs / 1000);
        var kind = line.AsSpan(i1 + 1, i2 - i1 - 1);
        if (kind.SequenceEqual("prop") || kind.SequenceEqual("ptab"))
        {
            lock (Gate) credit.State(line);
            return;
        }
        if (kind.SequenceEqual("modA") || kind.SequenceEqual("modD") || kind.SequenceEqual("modN") || kind.SequenceEqual("modT") || kind.SequenceEqual("swin") || kind.SequenceEqual("swin_live") || kind.SequenceEqual("parry_live") || kind.SequenceEqual("identity_live") || kind.SequenceEqual("config_live") || kind.SequenceEqual("ultimate_live") || kind.SequenceEqual("action_live") || kind.SequenceEqual("ztag"))
            lock (Gate) hud.State(line.Split('\t'));
        bool attach = kind.SequenceEqual("modA"), detach = kind.SequenceEqual("modD");
        if (kind.SequenceEqual("modT"))
        {
            // Logger's native modifier timer: c=duration, i0=running, f0=remaining seconds.
            var timer = line.Split('\t');
            if (timer.Length > 11 && double.TryParse(timer[5], NumberStyles.Float, CultureInfo.InvariantCulture, out var duration) && double.IsFinite(duration) && duration > 0 &&
                double.TryParse(timer[9], NumberStyles.Float, CultureInfo.InvariantCulture, out var remaining) && double.IsFinite(remaining))
                lock (Gate) if (open.ContainsKey(timer[2].ToLowerInvariant()))
                    buffTimers[timer[2].ToLowerInvariant()] = (D(timer[0]) / 1000, Math.Max(0, remaining), timer[7] != "0");
            return;
        }
        if (kind.SequenceEqual("modN"))
        {
            // the ability a modifier belongs to: a disc set's buffs all share generic modifier names, so this is what tells them apart
            var n = line.Split('\t');
            if (n.Length > 4) lock (Gate) { var ab = setId.IsMatch(n[4]) ? n[4] : setId.IsMatch(n[3]) ? n[3] : ""; if (ab.Length > 0) abilityOf[n[2].ToLowerInvariant()] = ab; }
            return;
        }
        if (!attach && !detach) return;
        var f = line.Split('\t');
        if (f.Length < 12) return;
        double t = clock.Map(D(f[0]) / 1000.0); string self = f[2].ToLowerInvariant(), holder = f[3].ToLowerInvariant(), name = f[11];
        if (name.Length == 0) return;
        lock (Gate)
        {
            if(name=="StunBuffModifier")stunEvents.Add((D(f[0])/1000,self,holder,attach));
            StateRows++; Touch(t);
            if (attach)
            {
                if (open.ContainsKey(self)) return;
                buffTimers.Remove(self);
                if (abilityOf.TryGetValue(f[2].ToLowerInvariant(), out var ability)) name = name == "__DEFAULT_MODIFIER" ? ability : ability + " " + name;
                if (!buffs.TryGetValue((holder, name), out var b)) buffs[(holder, name)] = b = new Buff { Holder = holder, Name = name };
                b.Applications++; open[self] = (b, t); b.Peak = Math.Max(b.Peak, open.Values.Count(o => o.buff == b));
            }
            else if (open.Remove(self, out var o)) { o.buff.Done.Add((o.start, t)); buffTimers.Remove(self); }
        }
    }

    /// <summary>A finished battle read from disk: the clock stops at the last damage instead of running on.</summary>
    public bool Frozen;
    public double Now() => clock.Available
        ? Frozen && lastDamageCapture >= 0 ? clock.Map(lastDamageCapture) : clock.Map(Math.Max(lastObservedCapture, clock.LatestCapture))
        : Frozen ? Math.Max(LastDmgT, FirstHit) : LastT;
    public double CombatTime(double capture) => clock.Map(capture);
    public List<(double s,double e)> StunTimeline()
    {
        lock(Gate) {
            if(firstDamageCapture<0)return new();
            double origin=clock.Map(firstDamageCapture),duration=Damage(recordedClockOnly:true).fight;
            var ranges=new List<(double s,double e)>();
            foreach(var group in stunEvents.GroupBy(x=>x.holder)) {
                var active=new HashSet<string>();double start=0;var captured=new List<(double s,double e)>();
                foreach(var ev in group) {
                    if(ev.attach) { if(active.Count==0)start=ev.capture;active.Add(ev.instance); }
                    else if(active.Remove(ev.instance)&&active.Count==0)captured.Add((start,ev.capture));
                }
                if(active.Count>0)captured.Add((start,Math.Max(lastDamageCapture,clock.LatestCapture)));
                // Native stun refreshes detach and reattach within 50 ms.
                var merged=new List<(double s,double e)>();
                foreach(var range in captured) {
                    if(merged.Count>0&&range.s-merged[^1].e<=.05)merged[^1]=(merged[^1].s,Math.Max(merged[^1].e,range.e));
                    else merged.Add(range);
                }
                ranges.AddRange(merged.Select(w=>(Math.Clamp(clock.Map(w.s)-origin,0,duration),Math.Clamp(clock.Map(w.e)-origin,0,duration))));
            }
            var result=new List<(double s,double e)>();
            foreach(var range in ranges.Where(w=>w.e>w.s).OrderBy(w=>w.s)) {
                if(result.Count>0&&range.s<=result[^1].e)result[^1]=(result[^1].s,Math.Max(result[^1].e,range.e));
                else result.Add(range);
            }
            return result;
        }
    }
    public string HolderName(string ptr) => EntityName.TryGetValue(ptr, out var n) ? n : "?" + ptr[^Math.Min(5, ptr.Length)..];

    public sealed record DamageRow(string Name, double Damage, double Share, double Dps, double RollDps, int Hits, double CritPct, double Daze, double Buildup);
    public sealed record BuffRow(string Holder, string Buff, double UptimePct, bool Active, int Applications, double Seconds);
    public sealed record SkillRow(string Agent, string Skill, double Damage, double Share, int Hits);

    // Read-only GUI series, bounded to120 time bins. No HUD/report state is changed.
    long timelineAt=-1000,timelineRows=-1,timelineClock=-1;
    (double time,double dps)[] timelineCache=Array.Empty<(double,double)>();
    public static (double time,double dps)[] BinDamage(IEnumerable<(double t,double d)> hits,double duration)
    {
        if(!double.IsFinite(duration)||duration<0)return Array.Empty<(double,double)>();
        int bins=Math.Clamp((int)Math.Ceiling(duration*2),2,120);double width=Math.Max(.5,duration/bins);
        var damage=new double[bins];bool any=false;
        foreach(var hit in hits) {
            if(!double.IsFinite(hit.t)||!double.IsFinite(hit.d)||hit.d<=0)continue;
            damage[Math.Clamp((int)(hit.t/width),0,bins-1)]+=hit.d;any=true;
        }
        return any?Enumerable.Range(0,bins).Select(b=>((b+.5)*width,damage[b]/width)).ToArray():Array.Empty<(double,double)>();
    }
    public (double time,double dps)[] DamageTimeline()
    {
        lock(Gate)
        {
            credit.Reconcile(Team.Recent, AdjustDamage);
            if(Team.Recent.Count==0)return Array.Empty<(double,double)>();
            if(timelineRows==FeedRows&&timelineClock==clockRevision || Environment.TickCount64-timelineAt<1000)return timelineCache;
            double origin=Team.Recent.Min(p=>clock.Map(p.Capture));
            double span=Team.Recent.Max(p=>clock.Map(p.Capture))-origin;
            timelineRows=FeedRows;timelineClock=clockRevision;timelineAt=Environment.TickCount64;
            var result=BinDamage(Team.Recent.Select(h=>(clock.Map(h.Capture)-origin,h.Dmg)),span);
            timelineRows=FeedRows;timelineAt=Environment.TickCount64;timelineCache=result;return result;
        }
    }

    public (List<OverlayFeed.Row> actions, List<OverlayFeed.Row> effects) Hud(int actionRows=4,double historySeconds=3,IEnumerable<string> extraCounters=null)
    {
        lock (Gate)
        {
            if(!hudCaptureActive) return (new(),new());
            double now = Now();
            string Holder(string ptr) => Enemies.TryGetValue(ptr, out var enemy) ? enemy.Name : HolderName(ptr);
            hud.ConfigureCounters(extraCounters);
            return (hud.Actions(clock.Map, now,actionRows,historySeconds), hud.Effects(clock.Map, now, Holder));
        }
    }

    public (double now, double fight, List<DamageRow> rows) Damage(bool recordedClockOnly = false)
    {
        lock (Gate)
        {
            credit.Reconcile(Team.Recent, AdjustDamage);
            // Post-battle animation/state callbacks can continue after simulation updates stop.
            // DPS uses recorded world time, never extrapolates those callbacks into extra fight time.
            double now = recordedClockOnly && clock.Available && !Frozen ? Math.Max(clock.Latest, lastDamageCapture >= 0 ? clock.Map(lastDamageCapture) : clock.Latest) : Now();
            double fight = FirstHit < 0 ? 0 : Math.Max(0.001, FightTime(now));
            var list = new List<DamageRow>();
            foreach (var a in Agents.Values.Concat(new[] { Team }).Where(a => a.Damage > 0 || a == Team && Team.Hits > 0))
            {
                double roll = 0;
                for (int i = a.Recent.Count - 1; i >= 0; i--) {
                    double hitTime = clock.Map(a.Recent[i].Capture);
                    if (hitTime <= now - Window) break;
                    roll += a.Recent[i].Dmg;
                }
                double span = Math.Min(Window, fight == 0 ? Window : fight);
                list.Add(new DamageRow(a.Name, a.Damage, Team.Damage > 0 ? a.Damage / Team.Damage * 100 : 0,
                    fight > 0 ? a.Damage / fight : 0, span > 0 ? roll / span : 0, a.Hits, a.Hits > 0 ? a.Crits * 100.0 / a.Hits : 0, a.Daze, a.Buildup));
            }
            return (now, fight, list.OrderBy(r => r.Name == "Team" ? 1 : 0).ThenByDescending(r => r.Damage).ToList());
        }
    }

    public List<BuffRow> Buffs(bool allHolders, string filter)
    {
        lock (Gate)
        {
            double now0 = Now(), now = LastDmgT >= 0 ? Math.Min(now0, LastDmgT + IdleGap) : now0, start = FirstHit < 0 ? 0 : FirstHit, span = now - start;
            var rows = new List<BuffRow>();
            var openBy = open.Values.GroupBy(o => o.buff).ToDictionary(g => g.Key, g => g.Select(o => o.start).ToList());
            foreach (var b in buffs.Values)
            {
                var holder = HolderName(b.Holder);
                bool ours = Agents.ContainsKey(holder);
                if (!allHolders && (!ours || noise.IsMatch(b.Name))) continue;
                if (filter.Length > 0 && !b.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) && !holder.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                var spans = b.Done.Select(x => (x.s, x.e)).ToList();
                bool active = openBy.TryGetValue(b, out var starts);
                if (active) spans.AddRange(starts!.Select(s => (s, now)));
                double total = Union(spans, start, now);
                rows.Add(new BuffRow(holder, b.Name, span > 0 ? Math.Min(100, total / span * 100) : 0, active, b.Applications, total));
            }
            return rows.OrderByDescending(r => r.UptimePct).ThenBy(r => r.Holder).ThenBy(r => r.Buff).ToList();
        }
    }

    public sealed record SetPart(string Agent, string Set, string Part, double Pct, bool Active, int Stacks, int Peak)
    {
        public double? Remaining { get; init; }
    }

    // What each set's buffs do, from each set's own description and the stats seen in combat logs. A buff is found by the set it belongs to
    // and its modifier name with the set's number and punctuation removed (the live feed only carries those names).
    static readonly Dictionary<(int set, string key), string> partNames = new()
    {
        [(310, "baseattackratiomodifier01")] = "ATK +9% (skill 1, 6 s)",
        [(310, "baseattackratiomodifier02")] = "ATK +9% (skill 2, 6 s)",
        [(310, "baseattackratiomodifier03")] = "ATK +9% (skill 3, 6 s)",
        [(311, "baseattackratiomodifier")] = "ATK +15% after Ultimate (12 s)",
        [(312, "")] = "Daze +20% on Basic/Dash/Dodge",
        [(313, "abnormalresist")] = "Enemy Anomaly RES -20% (own element, 8 s)",
        [(314, "baseattackratiomodifiercontroller")] = "Trigger cooldown (20 s)",
        [(314, "baseattackratiomodifiereffect")] = "ATK +25% on switch-in (10 s)",
        [(316, "addeddamageratiomodifier")] = "Squad DMG +15% (12 s)",
        [(319, "abilityaddeddamageratiomodifier")] = "Squad DMG +15% (10 s)",
        [(319, "perfectaidlistener")] = "Assist trigger",
        [(324, "buffmodifiereffect")] = "ATK +28% while enemy is Shocked",
        [(324, "buffmodifierprovider")] = "Shock condition trigger",
        [(326, "debuffmodifier")] = "DMG +35% on target (12 s)",
        [(326, "listenermodifier")] = "Assault trigger",
        [(327, "listenermodifier")] = "Freeze condition trigger",
        [(327, "addedbaseattackratiomodifier")] = "Crit Rate +12% (15 s)",
        [(327, "addedcriticaldamagemodifier")] = "Crit DMG +30% (Anomaly Mastery 115+)",
        [(328, "stackcounttimermodifier")] = "Astral stacks (15 s)",
        [(328, "addeddamageratiomodifier")] = "DMG +8% per Astral stack",
        [(328, "listenermodifier")] = "Astral trigger",
        [(330, "listenermodifier")] = "EX Special trigger",
        [(330, "protectmodifier")] = "Duplicate prevention trigger",
        [(330, "elementmysterymodifier")] = "AP +45 (8 s)",
        [(330, "etherdamagemodifier")] = "Ether DMG +25% (8 s)",
        [(331, "buffmodifier")] = "Crit Rate +4% per stack (15 s)",
        [(331, "skipdefbuffmodifier")] = "Sheer DMG +10% (3 stacks)",
        [(332, "uniquebuffmodifier")] = "Squad Crit DMG +15% (15 s)",
        [(332, "uniquebuffmodifierextra")] = "Crit DMG +15% more (CR 50%+)",
        [(333, "")] = "Basic Attack DMG +20%",
        [(333, "buffmodifier")] = "Basic Attack DMG +20% more (25 s)",
        [(334, "uniquebuffmodifier")] = "Squad DMG +18% (25 s)",
        [(335, "applycriticaldeltamodifier01")] = "Crit Rate +10%, ATK +10% (30 s)",
        [(335, "criticaldeltamodifier01")] = "Crit Rate +10% (in Ether Veil)",
        [(335, "criticaldeltamodifier02")] = "Crit Rate +10% (15 s after Veil)",
        [(336, "suitmodifier01")] = "AP +36 on Basic hit (8 s)",
        [(336, "suitmodifier02")] = "DMG +25%, enemy stunned (18 s)",
        [(337, "suitdamgeupmodifier")] = "Squad DMG +6% per stack (25 s)",
        [(337, "listenermodifier")] = "Assist trigger",
        [(338, "buff01modifier")] = "AP +48 on Abloom (30 s)",
        [(338, "buff02modifier")] = "Anomaly DMG +16% (30 s)",
        [(339, "suitdamageupbuff")] = "DMG +18%, Windswept (40 s)",
        [(339, "suitelementmysterybuff")] = "AP +25 per EX (40 s)",
        [(341, "suitlimitedbuff")] = "Anomaly DMG +15% (15 s)",
        [(341, "suitpermanentbuff")] = "AP +50",
        [(342, "critbuff")] = "Crit Rate +16% (DEF 1800+)",
        [(342, "critbufflow")] = "Crit Rate +8% (DEF 1000-1799)",
        [(342, "")] = "DMG +15%",
        [(311, "")] = "Chain/Ultimate DMG +20%",
        [(315, "damagetakeratiomodifiercontroller")] = "Damage reduction cooldown trigger",
        [(315, "damagetakeratiomodifiereffect")] = "DMG taken -40% (2.5 s)",
        [(318, "addeddamageratiomodifier")] = "Fire DMG +15%",
        [(318, "addeddamageratiomodifierelec")] = "Electric DMG +15%",
        [(318, "addeddamageratiomodifierexsp01")] = "EX Special/Assist DMG +20% off-field",
        [(318, "addeddamageratiomodifierexsp02")] = "EX Special/Assist DMG +20% (5 s)",
        [(318, "addeddamageratiomodifierexsp02cd")] = "Switch-in cooldown trigger",
        [(322, "criticaldeltamodifier")] = "Crit Rate +28% after hitting Burning enemy (8 s)",
        [(323, "propmodifier")] = "Crit DMG +20%",
        [(323, "addeddamageratiomodifiersuitability")] = "Crit DMG +5.5% per stack (8 s)",
        [(323, "listenermodifier")] = "Corruption trigger",
        [(325, "")] = "Basic/Dash Attack DMG +20%",
        [(325, "addeddamageratiomodifier")] = "Basic/Dash Attack DMG +20% more (12 s)",
        [(325, "listenermodifier")] = "Freeze condition trigger",
        [(329, "atkcriticaldamagemodifier")] = "ATK +4%, Crit Rate +4% per stack (15 s)",
        [(329, "chainattacklistenermodifier")] = "Chain Attack trigger",
        [(329, "rushatklistenermodifier")] = "Dash Attack trigger",
        [(340, "atkupmodifier")] = "ATK +10% after EX Special/Ultimate (30 s)",
        [(340, "criticaldamagemdf")] = "Crit DMG +30% (Ether agent)",
        [(343, "")] = "Crit Rate +12%; Fire Sheer DMG ignores 16% DEF",
        [(344, "uniquesharpbuffmodifier")] = "Squad Sharp DMG +8% (25 s)",
        [(344, "critthresholdmodifier")] = "Crit DMG +30%, Daze +5% (CR 50%+)",
    };

    static readonly Regex setId = new(@"504(\d{3})\d{2}", RegexOptions.Compiled);

    /// <summary>The modifier part of a set buff's name with the set number and punctuation removed; "" for the set's own marker.</summary>
    static string PartKey(string buff)
    {
        var rest = buff.StartsWith("Suit_Ability_", StringComparison.Ordinal) ? (buff.IndexOf(' ') is int sp && sp > 0 ? buff[(sp + 1)..] : "") : buff;
        return Regex.Replace(Regex.Replace(rest, @"504\d{5}", ""), @"[^A-Za-z0-9]", "").ToLowerInvariant();
    }

    static string PartLabel(int set, string buff)
    {
        if (buff == "Suit_Ability_50431901") return "Shield strength +15%";
        var key = PartKey(buff);
        if (key.Length == 0 && set is 310 or 313 or 314 or 315 or 316 or 318 or 319 or 322 or 323 or 324 or 326 or 327 or 328 or 329 or 330 or 331 or 332 or 334 or 335 or 336 or 337 or 338 or 339 or 340 or 341 or 344) return "Set condition trigger";
        if (partNames.TryGetValue((set, key), out var exact)) return exact;
        foreach (var kv in partNames.OrderByDescending(kv => kv.Key.key.Length)) if (kv.Key.set == set && kv.Key.key.Length > 0 && key.StartsWith(kv.Key.key)) return kv.Value;
        if (key.Length == 0) return "Set effect";
        return "Unidentified set bonus";
    }

    /// <summary>Every modifier a disc set attaches to each character, one row each: whether it is up now, its uptime, and its stacks (now / most at once).</summary>
    sealed record SetMerge(string Primary, string[] Also, string[] Hide);
    /// <summary>
    /// Buffs of a disc set that are alternatives for the same effect (same stat and value, never up at the same time, so the game swaps one for the other):
    /// found from saved combat logs and listed in seteffects.json. The primary buff's row shows the time any of them is up.
    /// </summary>
    static readonly Dictionary<int, List<SetMerge>> setMerges = LoadMerges();
    static Dictionary<int, List<SetMerge>> LoadMerges()
    {
        var d = new Dictionary<int, List<SetMerge>>();
        try
        {
            using var st = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("seteffects.json");
            using var doc = JsonDocument.Parse(st!);
            foreach (var set in doc.RootElement.EnumerateObject())
                d[int.Parse(set.Name)] = set.Value.EnumerateArray().Select(g => new SetMerge(g.GetProperty("primary").GetString()!,
                    g.GetProperty("also").EnumerateArray().Select(x => x.GetString()!).ToArray(), g.GetProperty("hide").EnumerateArray().Select(x => x.GetString()!).ToArray())).ToList();
        }
        catch { }
        return d;
    }

    double? BuffRemaining(Buff buff)
    {
        var timers = open.Where(o => o.Value.buff == buff).Select(o =>
            buffTimers.TryGetValue(o.Key, out var timer)
                ? (double?)Math.Max(0, timer.remaining - (timer.running ? Math.Max(0, Now() - clock.Map(timer.capture)) : 0)) : null)
            .Where(t => t.HasValue).ToList();
        // Stacks can expire independently: show the next observed stack expiry.
        return timers.Count > 0 ? timers.Min() : null;
    }

    public List<SetPart> SetUptimes()
    {
        var rows = Buffs(true, ""); // includes buffs a set puts on the enemy
        var items = new List<(SetPart part, Buff buff, string key, int set)>();
        lock (Gate)
        {
            foreach (var r in rows)
            {
                var m = setId.Match(r.Buff); if (!m.Success) continue;
                var b = buffs.Values.FirstOrDefault(x => x.Name == r.Buff && HolderName(x.Holder) == r.Holder); if (b == null) continue;
                int now = open.Values.Count(o => o.buff == b), set = int.Parse(m.Groups[1].Value);
                var label = PartLabel(set, r.Buff);
                if (label.StartsWith("Trigger cooldown", StringComparison.Ordinal) || label.EndsWith(" trigger", StringComparison.Ordinal)) continue; // cooldowns and triggers are not buffs: an uptime means nothing for them
                items.Add((new SetPart(Agents.ContainsKey(r.Holder) ? r.Holder : "Enemy", ReportData.SetName(set), label, r.UptimePct, now > 0, now, Math.Max(b.Peak, now)) { Remaining = BuffRemaining(b) }, b, PartKey(r.Buff), set));
            }
            // alternatives for one effect: the primary's row shows the time any of them is up, and an alternative that has nothing else to show is dropped
            double now0 = Now(), upTo = LastDmgT >= 0 ? Math.Min(now0, LastDmgT + IdleGap) : now0, from = FirstHit < 0 ? 0 : FirstHit, span = upTo - from;
            foreach (var holderSet in items.GroupBy(i => (i.part.Agent, i.set)).ToList())
            {
                if (!setMerges.TryGetValue(holderSet.Key.set, out var groups)) continue;
                foreach (var g in groups)
                {
                    var prim = holderSet.FirstOrDefault(i => i.key == g.Primary); if (prim.buff == null) continue;
                    var members = holderSet.Where(i => i.key == g.Primary || g.Also.Contains(i.key)).ToList();
                    var spans = new List<(double s, double e)>();
                    foreach (var x in members) { spans.AddRange(x.buff.Done); foreach (var o in open.Values.Where(o => o.buff == x.buff)) spans.Add((o.start, upTo)); }
                    double pct = span > 0 ? Math.Min(100, Union(spans, from, upTo) / span * 100) : prim.part.Pct;
                    bool active = members.Any(x => open.Values.Any(o => o.buff == x.buff));
                    int idx = items.FindIndex(i => i.buff == prim.buff);
                    items[idx] = (prim.part with { Pct = pct, Active = active }, prim.buff, prim.key, prim.set);
                    items.RemoveAll(i => i.set == holderSet.Key.set && i.part.Agent == holderSet.Key.Agent && g.Hide.Contains(i.key));
                }
            }
        }
        var res = items.Select(i => i.part).ToList();
        // the bare "Set effect" marker only matters when it is all that was seen for that character and set
        res = res.Where(r => r.Part != "Set effect" || !res.Any(o => o.Agent == r.Agent && o.Set == r.Set && o.Part != "Set effect")).ToList();
        // a buff the whole squad receives is held by every character: show it once, under "Squad", instead of under each of them
        res = res.GroupBy(r => (r.Set, r.Part)).SelectMany(g => g.Select(x => x.Agent).Distinct().Count() < 2 ? g.AsEnumerable()
            : new[] { new SetPart("Squad", g.Key.Set, g.Key.Part, g.Max(x => x.Pct), g.Any(x => x.Active), g.Max(x => x.Stacks), g.Max(x => x.Peak)) { Remaining = g.Where(x => x.Active).Select(x => x.Remaining).Where(t => t.HasValue).DefaultIfEmpty(null).Min() } }).ToList();
        return res.OrderBy(r => r.Agent).ThenBy(r => r.Set).ThenBy(r => r.Part).ToList();
    }

    static double Union(List<(double s, double e)> spans, double lo, double hi)
    {
        double sum = 0, curS = 0, curE = -1;
        foreach (var (s0, e0) in spans.OrderBy(x => x.s))
        {
            double s = Math.Max(s0, lo), e = Math.Min(e0, hi);
            if (e <= s) continue;
            if (curE < 0) { curS = s; curE = e; }
            else if (s <= curE) curE = Math.Max(curE, e);
            else { sum += curE - curS; curS = s; curE = e; }
        }
        return curE < 0 ? sum : sum + curE - curS;
    }

    public List<SkillRow> Skills()
    {
        lock (Gate)
        {
            credit.Reconcile(Team.Recent, AdjustDamage);
            var rows = new List<SkillRow>();
            foreach (var a in Agents.Values)
                foreach (var (skill, v) in a.Skills)
                    if (v.dmg > 0) rows.Add(new SkillRow(a.Name, skill, v.dmg, a.Damage > 0 ? v.dmg / a.Damage * 100 : 0, v.hits));
            return rows.OrderByDescending(r => r.Damage).Take(200).ToList();
        }
    }

    public List<(string who, double dmg)> TakenRows()
    {
        lock (Gate) return Taken.OrderByDescending(k => k.Value).Select(k => (k.Key, k.Value)).ToList();
    }
}

/// <summary>Reads what a growing file gained since the last call. Opens and closes the file every time so
/// the logger can move or delete it at the end of a battle.</summary>
sealed class Tail
{
    public string Path;
    long pos; byte[] carry = Array.Empty<byte>();
    public Tail(string path) { Path = path; }
    public List<string> Read()
    {
        var lines = new List<string>();
        try
        {
            using var fs = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < pos) { pos = 0; carry = Array.Empty<byte>(); }
            fs.Position = pos;
            var buf = new byte[Math.Min(fs.Length - pos, 8 << 20)];
            int n = fs.Read(buf, 0, buf.Length);
            if (n <= 0) return lines;
            pos += n;
            var all = new byte[carry.Length + n];
            Buffer.BlockCopy(carry, 0, all, 0, carry.Length); Buffer.BlockCopy(buf, 0, all, carry.Length, n);
            int start = 0;
            for (int i = 0; i < all.Length; i++)
                if (all[i] == (byte)'\n')
                {
                    int end = i > start && all[i - 1] == (byte)'\r' ? i - 1 : i;
                    lines.Add(Encoding.UTF8.GetString(all, start, end - start)); start = i + 1;
                }
            carry = all[start..];
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return lines;
    }
}
