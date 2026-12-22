using System.Globalization;

namespace LiveMeter;

/// <summary>HP changes belong to the display only. Never rewrite the logger's hits or settlement.</summary>
sealed class DamageCredit
{
    // Native result rows and state rows have different sequences but share a capture order.
    // Track table ownership as well as entity identity: a later wave can recycle an HP table.
    readonly record struct Write(long Order, double Ms, ulong Table, ulong Owner, double Loss, double After);
    readonly Dictionary<ulong, ulong> owners = new();
    readonly List<Write> writes = new();
    bool hasDeath, changed;

    public void Clear()
    {
        owners.Clear();
        writes.Clear();
        hasDeath = changed = false;
    }

    static bool Pointer(ReadOnlySpan<char> s, out ulong id) =>
        ulong.TryParse(s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? s[2..] : s,
            NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out id) && id != 0;

    static bool Number(ReadOnlySpan<char> s, out double value) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    // The summary joins HP writes by damage, so an overkill often has null
    // enemy_hp_after. Recover its actual target and HP loss from the companion
    // files. Never key a death by the enemy's display name or HP alone.
    public static void ApplyReport(List<RHit> hits, string folder)
    {
        if (hits.Any(h => h.DamagingHit && h.HpAfter is null or 0) && TryMatchCapture(hits, folder)) return;

        // Standalone JSON: require an explicit zero and a known previous HP.
        // A missing sample could also be a logging gap, so don't assume death.
        var remaining = new Dictionary<string, double>();
        foreach (var hit in hits)
        {
            if (hit.Target.Length == 0) continue;
            if (hit.HpAfter is double after)
            {
                if (after == 0 && remaining.TryGetValue(hit.Target, out var before) && before > 0 && hit.Dmg > before)
                    hit.Dmg = before;
                remaining[hit.Target] = after;
            }
            else if (hit.DamagingHit) remaining.Remove(hit.Target);
        }
    }

    static bool TryMatchCapture(List<RHit> hits, string folder)
    {
        try
        {
            string state = Path.Combine(folder, "state.tsv");
            if (!File.Exists(state)) return false;
            var feeds = Directory.GetFiles(folder, "damage-result-*.tsv");
            if (feeds.Length != 1) return false;
            var ledger = new DamageCredit();
            ledger.ReadState(state);
            if (!ledger.hasDeath) return false;

            // Reports can omit zero-damage events. Require a one-to-one match
            // of ALL damaging rows in order before applying any corrections.
            var reported = hits.Where(h => h.DamagingHit).ToArray();
            var native = new List<MeterHit>(reported.Length);
            var decoder = new ResultFeed();
            foreach (var line in File.ReadLines(feeds[0]))
            {
                var cells = decoder.Normalize(line)?.Split('\t');
                if (cells == null || cells.Length < 15 || !Number(cells[4], out var damage) || damage <= 0) continue;
                if (native.Count >= reported.Length || reported[native.Count].Dmg != damage
                    || !Number(cells[1], out var ms) || !long.TryParse(cells[14], out var order) || order <= 0) return false;
                native.Add(new(damage, false, 0, 0, "", ms / 1000, cells[3], order));
            }
            if (native.Count != reported.Length) return false;
            ledger.Reconcile(native, static (hit, value) => hit.Dmg = value);
            for (int i = 0; i < native.Count; i++) reported[i].Dmg = native[i].Dmg;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    public void ReadState(string path)
    {
        foreach (var line in File.ReadLines(path))
            if (line.Contains("\tprop\t", StringComparison.Ordinal) || line.Contains("\tptab\t", StringComparison.Ordinal))
                State(line);
    }

    // state.tsv has many more unrelated property updates than HP changes.
    public void State(ReadOnlySpan<char> row)
    {
        Span<Range> fields = stackalloc Range[15];
        int count = row.Split(fields, '\t');
        if (count < 4 || !Pointer(row[fields[2]], out var table)) return;
        if (row[fields[1]].SequenceEqual("ptab"))
        {
            if (Pointer(row[fields[3]], out var owner)) owners[table] = owner;
            else owners.Remove(table);
            return;
        }
        if (count < 14 || !row[fields[1]].SequenceEqual("prop") || !row[fields[7]].SequenceEqual("0")
            || !Number(row[fields[9]], out var change) || change == 0
            || !Number(row[fields[10]], out var hp) || hp < 0 || !Number(row[fields[0]], out var ms)
            || !long.TryParse(row[fields[13]], out var order) || order <= 0) return;
        writes.Add(new(order, ms, table, owners.GetValueOrDefault(table), -change, hp));
        hasDeath |= change < 0 && hp == 0;
        changed = true;
    }

    public void HitAdded() => changed = true;

    // The two files can reach the meter in either order. Reconcile on a read, only
    // when something changed and there is a real zero-HP write in this capture.
    public void Reconcile(List<MeterHit> hits, Action<MeterHit, double> adjust)
    {
        if (!hasDeath || !changed || hits.Count == 0) return;
        changed = false;
        var byTable = new Dictionary<ulong, (ulong initial, ulong current)>();
        var pending = new List<Write>();
        var depleted = new HashSet<ulong>();
        int next = 0;
        long previousOrder = 0;
        foreach (var hit in hits)
        {
            if (hit.Order <= 0 || !Pointer(hit.Target, out var target)) continue;
            // The native HP write precedes its result. The same 50 ms pairing
            // window as the logger allows a write from the preceding frame.
            while (next < writes.Count && writes[next].Order < hit.Order)
            {
                var w = writes[next++];
                ulong owner = byTable.TryGetValue(w.Table, out var link) && link.initial == w.Owner ? link.current : w.Owner;
                if (w.After > 0 && w.Loss < 0) depleted.Remove(owner);
                if (w.Loss > 0 && Math.Abs(w.Ms - hit.Capture * 1000) <= 50) pending.Add(w);
            }

            // Keep neighboring targets' writes for their own result, even when
            // several enemies lose HP within a single frame.
            for (int i = pending.Count - 1; i >= 0; --i)
                if (Math.Abs(pending[i].Ms - hit.Capture * 1000) > 50) pending.RemoveAt(i);
            int match = -1, anchor = -1;
            for (int i = pending.Count - 1; i >= 0; --i)
            {
                var w = pending[i];
                ulong owner = byTable.TryGetValue(w.Table, out var link) && link.initial == w.Owner ? link.current : w.Owner;
                if (owner == target && (w.After == 0 ? w.Loss <= hit.Recorded : w.Loss == hit.Recorded))
                {
                    match = i;
                    break;
                }
                // Tables can be recycled without a new ptab. Learn only from
                // an unambiguous, full nonlethal debit, never from a death.
                if (w.Order > previousOrder && w.After > 0 && w.Loss == hit.Recorded)
                    anchor = anchor == -1 ? i : -2;
            }
            previousOrder = hit.Order;
            if (match == -1) match = anchor;
            double credit = depleted.Contains(target) ? 0 : hit.Recorded;
            if (match >= 0)
            {
                var w = pending[match];
                pending.RemoveAt(match);
                byTable[w.Table] = (w.Owner, target);
                credit = w.Loss;
                if (w.After == 0) depleted.Add(target);
                else depleted.Remove(target);
            }
            if (hit.Dmg != credit) adjust(hit, credit);
        }
    }
}
