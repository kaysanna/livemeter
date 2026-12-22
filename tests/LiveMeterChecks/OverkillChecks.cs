using System.Text.Json;

namespace LiveMeter;

static class OverkillChecks
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("Damage credit: " + label);
    }

    static string Bind(string table, string target) => $"1\tptab\t{table}\t{target}\t\t\t\t1\t\t\t\t\t\t1";
    static string HP(int ms, int order, string table, int change, int after) =>
        $"{ms}\tprop\t{table}\t\t\t\t\t0\t1\t{change}\t{after}\t\t\t{order}";
    static string Hit(int ms, int order, string target, int amount, string who = "Kafka") =>
        $"{order}\t{ms}\t0x11\t{target}\t{amount}\t1\t2\t3\t{who}_Normal\t{who}_AttackProperty\t0\t\tElectric\t0\t{order}";

    static string Native(string row)
    {
        string[] cells = row.Split('\t');
        byte[] result = new byte[0x2c8];
        BitConverter.TryWriteBytes(result.AsSpan(0x98), 0x11UL);
        BitConverter.TryWriteBytes(result.AsSpan(0x38), Convert.ToUInt64(cells[3], 16));
        BitConverter.TryWriteBytes(result.AsSpan(0x190), double.Parse(cells[4]));
        string ability = Convert.ToHexString(System.Text.Encoding.Unicode.GetBytes(cells[8]));
        return $"{cells[0]}\t{cells[1]}\t{Convert.ToHexString(result)}\t{ability}\t{cells[14]}";
    }

    static double Total(Engine e) => e.Damage().rows.Single(r => r.Name == "Team").Damage;
    static void CheckTimeline((double time, double dps)[] points, double amount)
    {
        Check(points.Length >= 2 && Math.Abs(points.Sum(p => p.dps) * (points[1].time - points[0].time) - amount) < .001, "chart area");
    }

    public static void Run()
    {
        var engine = new Engine { Frozen = true };
        string[] hp = [Bind("0xAA", "0xB"), Bind("0xBB", "0xC"),
            HP(1000, 3, "0xAA", -80, 20), HP(2000, 5, "0xAA", -20, 0), HP(2000, 7, "0xBB", -40, 70)];
        string[] feed = [Hit(1000, 4, "0xb", 80), Hit(2000, 6, "0xb", 50), Hit(2000, 8, "0xc", 40), Hit(2100, 9, "0xb", 30)];
        foreach (var line in feed) engine.Feed(line);
        Check(Total(engine) == 200, "no HP evidence");
        CheckTimeline(engine.DamageTimeline(), 200);
        foreach (var line in hp) engine.State(line);
        Check(Total(engine) == 140 && Total(engine) == 140, "late HP, simultaneous targets, post-kill hit, idempotence");
        Check(engine.Agents["Kafka"].Damage == 140 && engine.Skills().Single().Damage == 140, "agent and skill");
        Check(engine.Team.Hits == 4 && engine.Team.Crits == 4 && engine.Team.Daze == 8 && engine.Team.Buildup == 12, "retain non-damage data");
        CheckTimeline(engine.DamageTimeline(), 140);
        engine.State(HP(3100, 11, "0xAA", 300, 300));
        engine.State(HP(3200, 13, "0xAA", -120, 180));
        engine.Feed(Hit(3200, 14, "0xb", 120));
        Check(Total(engine) == 260, "new life on same entity");
        engine.Reset(true);
        engine.Feed(Hit(1000, 7, "0xb", 100));
        Check(Total(engine) == 100, "reset forgets previous HP");
        engine.Reset(true);
        engine.State(Bind("0xaa", "0xb"));
        engine.State(Bind("0xbb", "0xc"));
        engine.State(HP(2000, 21, "0xaa", -17, 0));
        engine.State(HP(2000, 22, "0xbb", -39, 0));
        engine.Feed(Hit(2000, 23, "0xd", 70));
        engine.Feed(Hit(2000, 24, "0xc", 70));
        engine.Feed(Hit(2000, 25, "0xb", 70));
        Check(Total(engine) == 70 + 39 + 17, "two same-frame kills, reverse result order and unrelated target");
        engine.Reset(true);
        engine.State(Bind("0xaa", "0xb"));
        engine.State(HP(500, 2, "0xaa", -20, 0));
        engine.Feed(Hit(2000, 3, "0xb", 55));
        Check(Total(engine) == 55, "stale zero-HP event cannot reduce a new hit");
        engine.Reset(true);
        engine.State(Bind("0xaa", "0xb"));
        engine.State(HP(1000, 1, "0xaa", -3, 0));
        engine.Feed(Hit(1000, 2, "0xb", 100, "Player"));
        Check(Total(engine) == 3, "unattributed damage");
        engine.Feed(Hit(1100, 3, "0xc", 20));
        Check(Total(engine) == 23 && engine.Agents["Kafka"].Damage == 23, "late ownership retains capped amount");

        string folder = Path.Combine(Path.GetTempPath(), "livemeter-credit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string state = Path.Combine(folder, "state.tsv"), json = Path.Combine(folder, "combat-log.json");
            File.WriteAllLines(state, hp);
            string results = Path.Combine(folder, "damage-result-test.tsv");
            File.WriteAllLines(results, ["# schema=5 client=CNBetaWin3.5.3", "sequence\telapsed_ms\tresult_hex\ta8s28_hex\torder", ..feed.Select(Native)]);
            var raw = ReportData.Load(folder, "raw");
            Check(raw.Unsettled && raw.TotalDamage == 140 && raw.Skills.Single().Damage == 140, "raw report");
            const string summary = """
                {"durationSeconds":4,"hits":{"columns":["time_s","attacker","target","damage","enemy_hp_after","crit","ability","during_stun"],
                "values":{"target":["boss","other"]},"rows":[[1,"Kafka",0,80,20,"Yes","Strike","No"],
                [2,"Kafka",0,50,null,"Yes","Strike","Yes"],[2,"Kafka",1,40,70,"No","Strike","No"],
                [2.1,"Kafka",0,30,null,"No","Strike","No"]]}}
                """;
            File.WriteAllText(json, summary);
            var report = ReportData.Load(folder, "settled");
            Check(report.TotalDamage == 140 && report.Dps == 35 && report.CritPct == 50, "settled damage/DPS/crit");
            Check(report.Members.Single().Damage == 140 && report.Members[0].Share == 100 && report.Skills.Single().Damage == 140, "settled breakdown");
            Check(report.Stun.Single().InStun == 20 && report.Stun[0].OutStun == 120, "stun breakdown");
            CheckTimeline(report.DamageTimeline(), 140);
            Check(File.ReadAllText(json) == summary && File.ReadAllLines(state).SequenceEqual(hp), "inputs left intact");
            File.AppendAllText(results, Native(Hit(2200, 10, "0xc", 10)) + Environment.NewLine);
            Check(ReportData.Load(folder, "mismatch").TotalDamage == 200, "mismatched companion file ignored");
            File.Delete(state);
            Check(ReportData.Load(folder, "missing").TotalDamage == 200, "a missing HP write alone does not prove death");
            File.WriteAllText(json, summary.Replace("50,null", "50,0"));
            Check(ReportData.Load(folder, "explicit").TotalDamage == 170, "explicit zero without companion files");
        }
        finally { Directory.Delete(folder, true); }
        Console.WriteLine("PASS overkill: raw, settled, delayed writes, multiple targets, revival, chart, crit, fallback, unchanged inputs");
    }

    // Read-only comparison against a local capture library. The logger can omit hits
    // from the settled result, so compare the two reductions as well as their totals.
    public static void Replay(string root)
    {
        foreach (var file in Directory.EnumerateFiles(root, "combat-log.json", SearchOption.AllDirectories).Order())
        {
            string folder = Path.GetDirectoryName(file);
            string feed = Directory.EnumerateFiles(folder, "damage-result-*.tsv").FirstOrDefault();
            string state = Path.Combine(folder, "state.tsv");
            if (feed == null || !File.Exists(state)) continue;
            var engine = new Engine { Frozen = true };
            engine.LoadHealth(folder);
            foreach (var line in File.ReadLines(feed)) engine.Feed(line);
            var report = ReportData.Load(folder, "replay");
            double raw = engine.Team.Recent.Sum(h => h.Recorded);
            double live = engine.Damage().rows.FirstOrDefault(r => r.Name == "Team")?.Damage ?? 0;
            Check(engine.Agents.Values.Sum(a => a.Damage) == live, "live agent sum " + folder);
            Check(engine.Team.Recent.All(h => h.Dmg >= 0 && h.Dmg <= h.Recorded), "credit bounds " + folder);
            Console.WriteLine(JsonSerializer.Serialize(new { battle = Path.GetRelativePath(root, folder), raw, live,
                settled = report.TotalDamage, score = report.Score, crit = report.CritPct, hits = report.Hits.Count,
                corrections = engine.Team.Recent.Where(h => h.Dmg != h.Recorded).Select(h => new { h.Order, h.Recorded, h.Dmg }) }));
        }
    }
}
