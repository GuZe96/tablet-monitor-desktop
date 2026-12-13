namespace TabletMonitor;

public static class H264
{
    /// <summary>Shrinks (never enlarges) within the limits, keeping the aspect ratio and even sides.</summary>
    public static (int, int) FitSize(int w, int h, int maxW, int maxH)
    {
        if (w > maxW || h > maxH)
            (w, h) = (long)w * maxH > (long)h * maxW ? (maxW, (int)((long)h * maxW / w)) : ((int)((long)w * maxH / h), maxH);
        return (w & ~1, h & ~1);
    }

    /// <summary>SPS and PPS (NAL 7 and 8) of an Annex B access unit, with 4-byte start codes.</summary>
    public static byte[] ParameterSets(ReadOnlySpan<byte> au)
    {
        var result = new List<byte>();
        int i = Next(au, 0);
        while (i >= 0)
        {
            int start = i + 3; // after 00 00 01
            int next = Next(au, start);
            int end = next < 0 ? au.Length : next > start && au[next - 1] == 0 ? next - 1 : next;
            if (end > start && (au[start] & 0x1F) is 7 or 8)
            {
                result.AddRange([0, 0, 0, 1]);
                result.AddRange(au[start..end]);
            }
            i = next;
        }
        return result.ToArray();
    }

    static int Next(ReadOnlySpan<byte> au, int from)
    {
        int i = au[from..].IndexOf("\0\0\u0001"u8);
        return i < 0 ? -1 : from + i;
    }
}
