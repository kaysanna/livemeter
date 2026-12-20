namespace LiveMeter;

/// <summary>Score field 27 inside the version-specific EndBattleCsReq wrapper.</summary>
static class SettlementScore
{
    static bool Varint(byte[] b, ref int i, out ulong v)
    {
        v = 0; int s = 0;
        while (i < b.Length) { var c = b[i++]; v |= (ulong)(c & 0x7f) << s; if ((c & 0x80) == 0) return true; s += 7; if (s > 63) return false; }
        return false;
    }
    static bool Next(byte[] b, ref int i, out int field, out int wire, out ulong num, out byte[] bytes)
    {
        field = wire = 0; num = 0; bytes = null;
        if (i >= b.Length || !Varint(b, ref i, out var key)) return false;
        field = (int)(key >> 3); wire = (int)(key & 7);
        switch (wire)
        {
            case 0: return Varint(b, ref i, out num);
            case 1: i += 8; return i <= b.Length;
            case 5: i += 4; return i <= b.Length;
            case 2:
                if (!Varint(b, ref i, out var n) || n > (ulong)(b.Length - i)) return false;
                bytes = b[i..(i + (int)n)]; i += (int)n; return true;
            default: return false;
        }
    }
    public static long? Read(byte[] packet, string client = null)
    {
        int wrapper = client switch { "CNBetaWin3.5.3" => 12, "CNBetaWin3.5.2" => 7, "CNBetaWin3.5.1" => 10, "CNBetaWin3.5.0" => 12, "CNBetaWin3.4.5" => 2, "CNBetaWin3.4.4" => 1, "CNBetaWin3.4.3" => 7, "CNBetaWin3.4.2" => 2, "CNBetaWin3.4.1" => 6, null or "" => 0, _ => -1 };
        if (wrapper < 0) return null;
        int i = 0;
        while (Next(packet, ref i, out var field, out var wire, out _, out var inner))
            if (wire == 2 && (wrapper == 0 ? field == 2 || field == 6 : field == wrapper))
            {
                int j = 0;
                while (Next(inner, ref j, out var child, out var kind, out var score, out _))
                    if (child == 27 && kind == 0) return score <= long.MaxValue ? (long)score : null;
                return null;
            }
        return null;
    }
}
