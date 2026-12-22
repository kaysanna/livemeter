using System.Globalization;
using System.Text;

namespace LiveMeter;

static class Logger345Checks
{
    static readonly string[] Header = ["sequence", "elapsed_ms", "result_hex", "a8s10_hex", "a8s20_hex", "a8s28_hex"];
    static string Hex(string s) => Convert.ToHexString(Encoding.Unicode.GetBytes(s));
    static void Equal(double actual, double expected, string label)
    {
        if (Math.Abs(actual - expected) > .00001) throw new Exception($"{label}: {actual} != {expected}");
    }
    public static void Run()
    {
        // Independent constants from the supplied 3.4.5 logger's formatter,
        // not values read from ResultFeed.Layout. Poison old/intermediate slots.
        byte[] bytes = new byte[0x2b0];
        BitConverter.TryWriteBytes(bytes.AsSpan(0xc8), 0x123UL);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x60), 0x456UL);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x240), 987654321d);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x268), 7654321d);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x148), 1200.25d);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x260), 12.5f);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x104), 900f);
        BitConverter.TryWriteBytes(bytes.AsSpan(0xf4), 4.25f);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x258), 800f);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x140), 201);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x18), 0x1234UL);
        BitConverter.TryWriteBytes(bytes.AsSpan(0xb8), 0x6789UL);
        bytes[0x170] = 3;
        string Row(byte[] b) => string.Join('\t', "1", "1000", Convert.ToHexString(b), Hex("Kafka_AttackProperty"), Hex("unrelated-other"), Hex("Kafka_Normal"));
        var decoder = new ResultFeed();
        decoder.Normalize("# schema=5 client=CNBetaWin3.4.5");
        decoder.Normalize(string.Join('\t', Header));
        decoder.Config("elapsed_ms\tskillId\tattackEffect\tgroundHitEffect\tdownHitEffect\tskyHitEffect");
        decoder.Config("0\t1581007\t0x1234\t0x6789\t0\t0");
        var cells = decoder.Normalize(Row(bytes))?.Split('\t') ?? throw new Exception("3.4.5 result rejected");
        if (cells[2] != "0x123" || cells[3] != "0x456" || cells[5] != "1" || cells[12] != "Fire" || cells[10] != "1581007")
            throw new Exception("3.4.5 entities, crit, element or effect attribution");
        Equal(double.Parse(cells[4], CultureInfo.InvariantCulture), 1200.25, "3.4.5 final damage");
        Equal(double.Parse(cells[6], CultureInfo.InvariantCulture), 12.5, "3.4.5 applied daze");
        Equal(double.Parse(cells[7], CultureInfo.InvariantCulture), 4.25, "3.4.5 applied buildup");
        if (cells[8] != "Kafka_Normal" || cells[9] != "Kafka_AttackProperty") throw new Exception("3.4.5 string slots");
        decoder.Config("0\t1581008\t0x1234\t0\t0\t0");
        if (decoder.Normalize(Row(bytes))?.Split('\t')[10] != "0") throw new Exception("3.4.5 ambiguous effect accepted");
        if (decoder.Normalize(Row(new byte[1])) != null) throw new Exception("3.4.5 truncated row accepted");
        BitConverter.TryWriteBytes(bytes.AsSpan(0x148), double.NaN);
        if (decoder.Normalize(Row(bytes)) != null) throw new Exception("3.4.5 nonfinite damage accepted");
        decoder.Normalize("# schema=99 client=CNBetaWin3.4.5");
        if (decoder.Normalize(Row(bytes)) != null) throw new Exception("Unknown schema accepted");
        byte[] packet = [0x12, 0x05, 0xd8, 0x01, 0xee, 0xf9, 0x03];
        if (SettlementScore.Read(packet, "CNBetaWin3.4.5") != 64750 ||
            SettlementScore.Read(packet, "CNBetaWin3.4.4") != null ||
            SettlementScore.Read(packet[..^1], "CNBetaWin3.4.5") != null)
            throw new Exception("3.4.5 settlement wrapper or invalid packet");
        Console.WriteLine("PASS 3.4.5 applied fields, reordered strings, effect attribution, invalid rows and score wrapper");
    }

    public static void Replay(string folder)
    {
        var engine = new Engine();
        foreach (var line in File.ReadLines(Path.Combine(folder, "hits.tsv"))) engine.HitConfig(line);
        foreach (var line in File.ReadLines(Path.Combine(folder, "timescale.tsv"))) engine.Clock(line);
        foreach (var file in Directory.GetFiles(folder, "damage-result-*.tsv"))
            foreach (var line in File.ReadLines(file)) engine.Feed(line);
        var report = ReportData.Load(folder, "3.4.5 captured battle") ?? throw new Exception("3.4.5 report missing");
        if (report.Score != 60000) throw new Exception("3.4.5 actual score");
        Equal(engine.Team.Damage, 264582869, "3.4.5 native result damage before HP reconciliation");
        // Native floats before the formatter's per-hit two-decimal rounding.
        Equal(engine.Team.Daze, 23077.547119140625, "3.4.5 live applied daze");
        Equal(report.TotalDaze, 23077.58, "3.4.5 per-hit rounded report daze");
        foreach (var (name, damage) in new[] { ("Remielle", 143230540d), ("Pheony", 22286405d), ("Velina", 89806169d), ("Counter or execute (enemy self-hit)", 9259755d) })
            Equal(engine.Agents[name].Damage, damage, "3.4.5 live member " + name);
        engine.LoadHealth(folder);
        Equal(report.TotalDamage, 264582869 - (18438 - 1), "3.4.5 last hit consumed one HP");
        Equal(engine.Damage().rows.Single(r => r.Name == "Team").Damage, report.TotalDamage, "3.4.5 live/reported damage");
        Equal(engine.Agents["Pheony"].Damage, 22286405 - (18438 - 1), "3.4.5 overkill assigned to finishing agent");
        Console.WriteLine($"PASS actual 3.4.5 battle: live/report damage {engine.Team.Damage:R}, applied daze {engine.Team.Daze:R}, score {report.Score}");
    }
}
