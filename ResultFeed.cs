using System.Globalization;
using System.Text;

namespace LiveMeter;

/// <summary>Adapts the supplied logger's versioned schema-5 result rows to the live engine.
/// Offsets and string slots match that logger's emitted per-hit-log.mjs layout.
/// Unknown clients/schemas are deliberately not decoded with these offsets.</summary>
sealed class ResultFeed
{
    Dictionary<string, int> columns;
    Dictionary<string, int> configColumns;
    readonly Dictionary<ulong, HashSet<int>> effects = new();
    sealed record Layout(int Attacker, int Target, int Damage, int Crit, int Daze, int Buildup, string PropertyColumn, int Effect1, int Effect2, int Element, string AbilityColumn = "a8s10_hex", int Effect3 = -1);
    static readonly Layout Version342 = new(0xc8, 0x60, 0x1f8, 0x11c, 0x1ac, 0x108, "a8s18_hex", 0x98, 0xa8, 0x1bc);
    static readonly Layout Version343 = new(0xa0, 0x58, 0x1c0, 0x1a0, 0x178, 0x120, "a8s20_hex", 0x48, 0xc8, 0xe4);
    // 3.4.4's emitted per-hit-log.mjs: damage_final is the applied double;
    // damage at 0x118 is intermediate. Effect pointers match its attribution.mjs.
    static readonly Layout Version344 = new(0x50, 0x80, 0x268, 0x1d8, 0x1fc, 0x14c, "a8s20_hex", 0x98, 0xa0, 0xf8);
    // Supplied 3.4.5 per-hit-log.mjs and attribution.mjs: applied values,
    // ability in slot 2, attack property in slot 0, native effect pointers.
    static readonly Layout Version345 = new(0xc8, 0x60, 0x148, 0x170, 0x260, 0xf4, "a8s10_hex", 0x18, 0xb8, 0x140, "a8s28_hex");
    // Supplied 3.5.0 per-hit-log.mjs and attribution.mjs: damage_final, applied
    // daze/buildup, attack property in slot 0, ability in slot 1, effects 0x50/0xc0.
    static readonly Layout Version350 = new(0x60, 0xb0, 0x290, 0x20c, 0x280, 0x1b8, "a8s10_hex", 0x50, 0xc0, 0x138, "a8s18_hex");
    // 3.5.1 exact client/result formatter: applied double +0x180; ability slot 0,
    // property slot 1. Keep the pre-floor settlement track separate from live applied damage.
    static readonly Layout Version351 = new(0x88, 0x20, 0x180, 0x1b0, 0x1bc, 0x288, "a8s20_hex", 0x30, 0xd0, 0x1b8, "a8s10_hex");
    // Supplied 3.5.2/3.5.3 schema-5 per-hit formatter: applied damage/daze/buildup.
    // attribution.mjs has three effect identities for these clients. The 3.5.3
    // identities are paired-code mappings, pending a new live-capture measurement.
    static readonly Layout Version352 = new(0x48, 0x90, 0x288, 0x258, 0x2c4, 0x1ec, "a8s10_hex", 0x10, 0x38, 0x214, "a8s28_hex", 0xa0);
    static readonly Layout Version353 = new(0x98, 0x38, 0x190, 0x148, 0xfc, 0x274, "a8s20_hex", 0x58, 0xc0, 0xf8, "a8s28_hex", 0x20);
    Layout layout;
    string client;
    public void Clear() { effects.Clear(); configColumns = null; columns = null; layout = null; client = null; }
    public void Config(string line)
    {
        var f = line.Split('\t');
        if (f[0] == "elapsed_ms") { configColumns = f.Select((n,i)=>(n,i)).ToDictionary(x=>x.n,x=>x.i); return; }
        if (configColumns == null) return;
        string Cell(string key) => configColumns.TryGetValue(key,out int i) && i < f.Length ? f[i] : "";
        if (!int.TryParse(Cell("skillId"), out int skill) || skill <= 0) return;
        foreach (var key in new[] { "attackEffect", "groundHitEffect", "downHitEffect", "skyHitEffect" })
        {
            if (!ulong.TryParse(Cell(key).Replace("0x", ""), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var ptr) || ptr == 0) continue;
            if (!effects.TryGetValue(ptr, out var ids)) effects[ptr] = ids = new(); ids.Add(skill);
        }
    }

    static string ElementName(int code) => code switch { 200 => "Physical", 201 => "Fire", 202 => "Ice", 203 => "Electric", 204 => "Wind", 205 => "Ether", _ => "" };

    // Native attack-modifier value, not an inference from damage element or agent name.
    static float ForcedDisorder(string keys, string entries)
    {
        try
        {
        byte[] bytes = Convert.FromHexString(entries);
        foreach (var cell in keys.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = cell.Split(':');
            if (parts.Length < 4) continue;
            if (Encoding.Unicode.GetString(Convert.FromHexString(parts[3])) != "Actor_DisorderByAttackProperty") continue;
            if (!int.TryParse(parts[0], out int slot) || slot < 0 || bytes.Length < 20 || slot > (bytes.Length - 20) / 24) return -1;
            float value = BitConverter.ToSingle(bytes, slot * 24 + 16);
            return float.IsFinite(value) ? value : -1;
        }
        return 0;
        }
        catch (FormatException) { return -1; } // Optional HUD metadata must not discard a damage row.
    }

    public string Normalize(string line)
    {
        if (line.StartsWith("#"))
        {
            if (line.Contains("schema="))
            {
                var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                client = tokens.FirstOrDefault(t=>t.StartsWith("client=",StringComparison.Ordinal))?[7..];
                layout = !tokens.Contains("schema=5") ? null
                    : tokens.Contains("client=CNBetaWin3.4.2") ? Version342
                    : tokens.Contains("client=CNBetaWin3.4.3") ? Version343
                    : tokens.Contains("client=CNBetaWin3.4.4") ? Version344
                    : tokens.Contains("client=CNBetaWin3.4.5") ? Version345
                    : tokens.Contains("client=CNBetaWin3.5.0") ? Version350
                    : tokens.Contains("client=CNBetaWin3.5.1") ? Version351
                    : tokens.Contains("client=CNBetaWin3.5.2") ? Version352
                    : tokens.Contains("client=CNBetaWin3.5.3") ? Version353 : null;
            }
            return null;
        }
        var fields = line.Split('\t');
        if (fields[0] == "sequence")
        {
            columns = fields.Contains("result_hex")
                ? fields.Select((name, index) => (name, index)).ToDictionary(p => p.name, p => p.index)
                : null;
            return null;
        }
        if (columns == null) return line; // Existing damage-live format.
        if (layout == null) return null;
        string Get(string key) => columns.TryGetValue(key, out int i) && i < fields.Length ? fields[i] : "";
        try
        {
            byte[] result = Convert.FromHexString(Get("result_hex"));
            int required = new[] { layout.Attacker+8, layout.Target+8, layout.Damage+8,
                layout.Crit+1, layout.Daze+4, layout.Buildup+4, layout.Effect1+8,
                layout.Effect2+8, layout.Effect3+8, layout.Element+4 }.Max();
            if (result.Length < required) return null;
            double damage = BitConverter.ToDouble(result, layout.Damage);
            double daze = BitConverter.ToSingle(result, layout.Daze);
            double buildup = BitConverter.ToSingle(result, layout.Buildup);
            if (!double.IsFinite(damage) || !double.IsFinite(daze) || !double.IsFinite(buildup)) return null;
            string Text(string key) => Encoding.Unicode.GetString(Convert.FromHexString(Get(key)));
            string property = Text(layout.PropertyColumn);
            var ids = new HashSet<int>();
            foreach (int offset in new[] { layout.Effect1, layout.Effect2, layout.Effect3 }.Where(o => o >= 0))
                if (effects.TryGetValue(BitConverter.ToUInt64(result, offset), out var found)) ids.UnionWith(found);
            int skill = ids.Count == 1 ? ids.Single() : OverlayCatalog.PropertyId(property, client);
            var tags = new List<string>();
            foreach (var cell in Get("tags").Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = cell.Split(':');
                if (parts.Length < 4) continue;
                try { tags.Add(Encoding.Unicode.GetString(Convert.FromHexString(parts[3]))); } catch (FormatException) { }
            }
            return string.Join('\t', Get("sequence"), Get("elapsed_ms"),
                "0x" + BitConverter.ToUInt64(result, layout.Attacker).ToString("x"),
                "0x" + BitConverter.ToUInt64(result, layout.Target).ToString("x"),
                damage.ToString("R", CultureInfo.InvariantCulture), result[layout.Crit] == 0 ? "0" : "1",
                daze.ToString("R", CultureInfo.InvariantCulture), buildup.ToString("R", CultureInfo.InvariantCulture),
                Text(layout.AbilityColumn), property, skill.ToString(CultureInfo.InvariantCulture), string.Join('|', tags), ElementName(BitConverter.ToInt32(result, layout.Element)), (tags.Contains("Disorder") ? ForcedDisorder(Get("keys60"), Get("entries60_hex")) : 0).ToString("R", CultureInfo.InvariantCulture),
                Get("order")); // Shared with state.tsv, unlike the result file's own sequence.
        }
        catch (FormatException) { return null; }
    }
}
