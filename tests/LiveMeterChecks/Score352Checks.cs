using System.Text;

namespace LiveMeter;

static class Score352Checks
{
    static byte[] V(ulong value)
    {
        var bytes = new List<byte>();
        while (value >= 128) { bytes.Add((byte)((value & 127) | 128)); value >>= 7; }
        bytes.Add((byte)value); return bytes.ToArray();
    }
    static byte[] Packet(int wrapper, ulong score)
    {
        byte[] inner = [..V((27UL << 3)), ..V(score)];
        return [..V(((ulong)wrapper << 3) | 2), ..V((ulong)inner.Length), ..inner];
    }
    static void Expect(long? value, long? expected, string label)
    { if (value != expected) throw new Exception($"{label}: {value} != {expected}"); }
    public static void Run()
    {
        var correct = Packet(7, 60000);
        Expect(SettlementScore.Read(correct, "CNBetaWin3.5.2"), 60000, "352 score wrapper");
        Expect(SettlementScore.Read(correct, "CNBetaWin3.5.1"), null, "352 packet must not use 351 layout");
        Expect(SettlementScore.Read(correct, "CNBetaWin9.9.9"), null, "unknown version");
        Expect(SettlementScore.Read(correct[..^1], "CNBetaWin3.5.2"), null, "truncated score");
        Expect(SettlementScore.Read(Packet(7, 0), "CNBetaWin3.5.2"), 0, "real zero score");
        Expect(SettlementScore.Read(Packet(7, ulong.MaxValue), "CNBetaWin3.5.2"), null, "overflow score");
        Expect(SettlementScore.Read([..Packet(10, 1234), ..correct], "CNBetaWin3.5.2"), 60000, "ignore decoy 351 wrapper");
        var folder = Path.Combine(Path.GetTempPath(), "livemeter-score352-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "endbattle_1.pb"), correct);
            File.WriteAllText(Path.Combine(folder, "combat-log.json"), """{"gameVersion":"CNBetaWin3.5.2","durationSeconds":1,"hits":{"columns":[],"values":{},"rows":[]}}""");
            Expect(ReportData.ReadScore(folder), 60000, "battle-list inferred version");
            Expect(ReportData.Load(folder, "fixture").Score, 60000, "report header");
            Expect(ReportData.ReadScore(folder, "CNBetaWin3.5.1"), null, "explicit caller version is respected");
            File.WriteAllText(Path.Combine(folder, "combat-log.json"), """{"gameVersion":"CNBetaWin9.9.9"}""");
            Expect(ReportData.ReadScore(folder), null, "unknown report version");
            File.WriteAllBytes(Path.Combine(folder, "endbattle_1.pb"), Packet(6, 60000));
            File.WriteAllText(Path.Combine(folder, "combat-log.json"), "{malformed");
            Expect(ReportData.ReadScore(folder), 60000, "malformed old metadata preserves legacy score path");
        }
        finally { Directory.Delete(folder, true); }
        Console.WriteLine("PASS 352 score, report/list version selection, decoy, zero, unknown, overflow and truncation");
    }
    public static void Actual(string folder)
    {
        Expect(ReportData.ReadScore(folder), 60000, "actual Battle15 list score");
        Expect(ReportData.Load(folder, "Battle 15").Score, 60000, "actual Battle15 report score");
        Console.WriteLine("PASS actual read-only Battle15 score: 60000");
    }
}
