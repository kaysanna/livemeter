using System.Globalization;
using System.Text;

namespace LiveMeter;

static class Logger350Checks
{
    static readonly string[] Header = ["sequence", "elapsed_ms", "result_hex", "a8s10_hex", "a8s18_hex", "a8s28_hex"];
    static string Hex(string s) => Convert.ToHexString(Encoding.Unicode.GetBytes(s));
    static void Equal(double actual, double expected, string label)
    {
        if (Math.Abs(actual - expected) > .00001) throw new Exception($"{label}: {actual} != {expected}");
    }
    public static void Run()
    {
        // Independent constants from the supplied 3.5.0 logger's formatter,
        // not values read from ResultFeed.Layout. Poison old/intermediate slots.
        byte[] bytes = new byte[0x2b0];
        BitConverter.TryWriteBytes(bytes.AsSpan(0x60), 0x123UL);
        BitConverter.TryWriteBytes(bytes.AsSpan(0xb0), 0x456UL);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x198), 987654321d);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x180), 7654321d);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x290), 1200.25d);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x280), 12.5f);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x114), 900f);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x1b8), 4.25f);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x228), 800f);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x138), 201);
        BitConverter.TryWriteBytes(bytes.AsSpan(0x50), 0x1234UL);
        BitConverter.TryWriteBytes(bytes.AsSpan(0xc0), 0x6789UL);
        bytes[0x20c] = 3;
        string Row(byte[] b) => string.Join('\t', "1", "1000", Convert.ToHexString(b), Hex("Kafka_AttackProperty"), Hex("Kafka_Normal"), Hex("unrelated-other"));
        var decoder = new ResultFeed();
        decoder.Normalize("# schema=5 client=CNBetaWin3.5.0");
        decoder.Normalize(string.Join('\t', Header));
        decoder.Config("elapsed_ms\tskillId\tattackEffect\tgroundHitEffect\tdownHitEffect\tskyHitEffect");
        decoder.Config("0\t1581007\t0x1234\t0x6789\t0\t0");
        var cells = decoder.Normalize(Row(bytes))?.Split('\t') ?? throw new Exception("3.5.0 result rejected");
        if (cells[2] != "0x123" || cells[3] != "0x456" || cells[5] != "1" || cells[12] != "Fire" || cells[10] != "1581007")
            throw new Exception("3.5.0 entities, crit, element or effect attribution");
        Equal(double.Parse(cells[4], CultureInfo.InvariantCulture), 1200.25, "3.5.0 final damage");
        Equal(double.Parse(cells[6], CultureInfo.InvariantCulture), 12.5, "3.5.0 applied daze");
        Equal(double.Parse(cells[7], CultureInfo.InvariantCulture), 4.25, "3.5.0 applied buildup");
        if (cells[8] != "Kafka_Normal" || cells[9] != "Kafka_AttackProperty") throw new Exception("3.5.0 string slots");
        decoder.Config("0\t1581008\t0x1234\t0\t0\t0");
        if (decoder.Normalize(Row(bytes))?.Split('\t')[10] != "0") throw new Exception("3.5.0 ambiguous effect accepted");
        if (decoder.Normalize(Row(new byte[1])) != null) throw new Exception("3.5.0 truncated row accepted");
        BitConverter.TryWriteBytes(bytes.AsSpan(0x290), double.NaN);
        if (decoder.Normalize(Row(bytes)) != null) throw new Exception("3.5.0 nonfinite damage accepted");
        decoder.Normalize("# schema=99 client=CNBetaWin3.5.0");
        if (decoder.Normalize(Row(bytes)) != null) throw new Exception("Unknown schema accepted");
        byte[] packet = [0x62, 0x05, 0xd8, 0x01, 0xee, 0xf9, 0x03];
        if (SettlementScore.Read(packet, "CNBetaWin3.5.0") != 64750 ||
            SettlementScore.Read(packet, "CNBetaWin3.4.5") != null ||
            SettlementScore.Read(packet[..^1], "CNBetaWin3.5.0") != null)
            throw new Exception("3.5.0 settlement wrapper or invalid packet");
        Console.WriteLine("PASS 3.5.0 applied fields, reordered strings, effect attribution, invalid rows and score wrapper");
    }

    public static void Replay(string folder)
    {
        var engine = new Engine();
        foreach (var line in File.ReadLines(Path.Combine(folder, "hits.tsv"))) engine.HitConfig(line);
        foreach (var line in File.ReadLines(Path.Combine(folder, "timescale.tsv"))) engine.Clock(line);
        foreach (var file in Directory.GetFiles(folder, "damage-result-*.tsv"))
            foreach (var line in File.ReadLines(file)) engine.Feed(line);
        var report = ReportData.Load(folder, "3.5.0 captured battle") ?? throw new Exception("3.5.0 report missing");
        // 2026-11-29 Battle 5: 170 s, 811 result rows; server settlement team total 272,213,252.
        if (report.Score != 65000) throw new Exception("3.5.0 actual score");
        Equal(engine.Team.Damage, 264578491, "3.5.0 native result damage before HP reconciliation");
        engine.LoadHealth(folder);
        Equal(report.TotalDamage, 264578491 - (14060 - 1), "3.5.0 last hit consumed one HP");
        Equal(engine.Damage().rows.Single(r => r.Name == "Team").Damage, report.TotalDamage, "3.5.0 live/reported damage");
        Console.WriteLine($"PASS actual 3.5.0 battle: live/report damage {engine.Team.Damage:R}, applied daze {engine.Team.Daze:R}, score {report.Score}");
    }
}
