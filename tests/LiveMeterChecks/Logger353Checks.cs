using System.Globalization;
using System.Text;

namespace LiveMeter;

static class Logger353Checks
{
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    static string Hex(string value) => Convert.ToHexString(Encoding.Unicode.GetBytes(value));
    public static void Run()
    {
        // Independent supplied formatter/attribution data, not values read from ResultFeed.
        foreach (bool latest in new[] { false, true })
        {
            string client = latest ? "CNBetaWin3.5.3" : "CNBetaWin3.5.2";
            byte[] b = new byte[0x2c8];
            void U(int offset, ulong value) => BitConverter.TryWriteBytes(b.AsSpan(offset), value);
            void D(int offset, double value) => BitConverter.TryWriteBytes(b.AsSpan(offset), value);
            void F(int offset, float value) => BitConverter.TryWriteBytes(b.AsSpan(offset), value);
            U(latest ? 0x98 : 0x48, 0x123); U(latest ? 0x38 : 0x90, 0x456);
            D(latest ? 0x198 : 0x190, 999999); // intermediate damage must never reach the HUD
            D(latest ? 0x1e0 : 0x278, 888888); // separate pre-floor settlement track
            D(latest ? 0x190 : 0x288, 1200.25);
            F(latest ? 0xfc : 0x2c4, 12.5f); F(latest ? 0x274 : 0x1ec, 4.25f);
            F(latest ? 0x290 : 0x160, 999); // unrelated value; 353 requested buildup is at 0x290
            BitConverter.TryWriteBytes(b.AsSpan(latest ? 0xf8 : 0x214), 204);
            b[latest ? 0x148 : 0x258] = 1;
            int[] effects = latest ? [0x58, 0xc0, 0x20] : [0x10, 0x38, 0xa0];
            var decoder = new ResultFeed();
            decoder.Normalize("# schema=5 client=" + client);
            decoder.Normalize("sequence\telapsed_ms\tresult_hex\ta8s10_hex\ta8s18_hex\ta8s20_hex\ta8s28_hex");
            decoder.Config("elapsed_ms\tskillId\tattackEffect\tgroundHitEffect\tdownHitEffect\tskyHitEffect");
            decoder.Config("0\t1671001\t0x1234\t0\t0\t0");
            string Row(byte[] bytes) => string.Join('\t', "1", "1000", Convert.ToHexString(bytes),
                Hex(latest ? "poison" : "fixture_property"), Hex("poison"),
                Hex(latest ? "fixture_property" : "poison"), Hex("Secilia_Normal"));
            foreach (int offset in effects)
            {
                foreach (int clear in effects) U(clear, 0);
                U(offset, 0x1234);
                var cells = decoder.Normalize(Row(b))?.Split('\t') ?? throw new Exception(client + " rejected");
                Check(cells[2] == "0x123" && cells[3] == "0x456" && cells[5] == "1" && cells[8] == "Secilia_Normal"
                    && cells[9] == "fixture_property" && cells[10] == "1671001" && cells[12] == "Wind", client + " identity/strings/effect");
                Check(double.Parse(cells[4], CultureInfo.InvariantCulture) == 1200.25
                    && double.Parse(cells[6], CultureInfo.InvariantCulture) == 12.5
                    && double.Parse(cells[7], CultureInfo.InvariantCulture) == 4.25, client + " applied values");
            }
            // Shared effect pointers must not invent a skill when identities disagree.
            decoder.Config("0\t1691001\t0x1234\t0\t0\t0");
            Check(decoder.Normalize(Row(b))!.Split('\t')[10] == "0", client + " ambiguous skill");
            int min = latest ? 0x278 : 0x2c8;
            Check(decoder.Normalize(Row(b[..(min - 1)])) == null, client + " truncation");
            D(latest ? 0x190 : 0x288, double.NaN);
            Check(decoder.Normalize(Row(b)) == null, client + " nonfinite damage");
            decoder.Normalize("# schema=6 client=" + client);
            Check(decoder.Normalize(Row(b)) == null, "unknown schema");
        }
        // Independently encoded protobuf: wrapper 12, child 27, score 8073.
        byte[] packet = [0x62, 0x04, 0xd8, 0x01, 0x89, 0x3f];
        Check(SettlementScore.Read(packet, "CNBetaWin3.5.3") == 8073, "353 score");
        Check(SettlementScore.Read(packet, "CNBetaWin3.5.2") == null, "353 is not 352 wrapper");
        Check(SettlementScore.Read(packet[..^1], "CNBetaWin3.5.3") == null, "353 truncated score");
        byte[] decoy = [0x3a, 0x03, 0xd8, 0x01, 0x01, ..packet];
        Check(SettlementScore.Read(decoy, "CNBetaWin3.5.3") == 8073, "353 ignores old wrapper");
        foreach (var (id, name) in new (int, string)[] { (13024, "Perfect Audience"), (14160, "Dragonfire Mirage"),
            (14165, "Requiem Araneae"), (14166, "Iridescent Starsong"), (14167, "Lost Pearl of the Ocean’s Heart") })
            Check(ReportData.WeaponName(id) == name, "report engine " + id);
        for (int id = 12001; id <= 12016; id++) Check(!ReportData.WeaponName(id).StartsWith("W-Engine "), "B-rank engine name " + id);
        Check(ReportData.SetName(343) == "Monument of the Star" && ReportData.SetName(344) == "Bloodwing Nocturne", "new disc names");
        string folder = Path.Combine(Path.GetTempPath(), "livemeter-353-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "endbattle_1.pb"), packet);
            File.WriteAllText(Path.Combine(folder, "combat-log.json"), """{"gameVersion":"CNBetaWin3.5.3","durationSeconds":1,"hits":{"columns":[],"values":{},"rows":[]}}""");
            Check(ReportData.ReadScore(folder) == 8073 && ReportData.Load(folder, "fixture").Score == 8073, "353 list/report score");
        }
        finally { Directory.Delete(folder, true); }
        Console.WriteLine("PASS 352/353 applied result fields, three effect identities, ambiguity, bounds, schema and 353 report/list score");
    }
    public static void ActualScores(string folder)
    {
        long[] expected = [548, 8073, 18, 1];
        for (int i = 0; i < expected.Length; i++)
            Check(SettlementScore.Read(File.ReadAllBytes(Path.Combine(folder, $"endbattle_{i + 1}.pb")), "CNBetaWin3.5.3") == expected[i], "actual 353 score " + (i + 1));
        Console.WriteLine("PASS four actual 353 settlement packets: 548, 8073, 18, 1");
    }
}
