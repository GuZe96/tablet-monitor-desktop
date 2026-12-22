using System.Drawing;
using System.Text;

namespace TabletMonitor;

/// <summary>
/// The QR code Android reads in "Pair device with QR code". Always version 3 (29x29), correction M:
/// up to 42 bytes. shortcut: always mask 0, ZXing misses 3 codes in 1000 in a single picture; the window
/// draws a new one every time it opens. Choose the best mask if codes must be printed.
/// </summary>
public static class QrCode
{
    public const int Size = 29, MaxBytes = 42;
    const int DataBytes = 44, CheckBytes = 26;
    const int Format = 0x5412; // correction M, mask 0

    /// <summary>true = dark, [row, column].</summary>
    public static bool[,] Encode(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length > MaxBytes) throw new ArgumentException($"{bytes.Length} bytes do not fit", nameof(text));

        // mode "bytes" (0100), 8 bits of length, the bytes, then filler
        var data = new byte[DataBytes];
        data[0] = (byte)(0x40 | bytes.Length >> 4);
        data[1] = (byte)(bytes.Length << 4);
        for (int i = 0; i < bytes.Length; i++)
        {
            data[i + 1] |= (byte)(bytes[i] >> 4);
            data[i + 2] = (byte)(bytes[i] << 4);
        }
        for (int i = bytes.Length + 2, k = 0; i < DataBytes; i++, k++) data[i] = (byte)(k % 2 == 0 ? 0xEC : 0x11);

        var dark = new bool[Size, Size];
        var taken = new bool[Size, Size];
        void Set(int row, int column, bool on) => (dark[row, column], taken[row, column]) = (on, true);

        for (int i = 0; i < Size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
        foreach (var (r, c) in new[] { (3, 3), (3, Size - 4), (Size - 4, 3) }) Rings(r, c, 4, 2, 4);
        Rings(22, 22, 2, 1, 1);

        // concentric squares: light at the given distances from the centre, dark elsewhere
        void Rings(int row, int column, int radius, int light1, int light2)
        {
            for (int r = -radius; r <= radius; r++)
                for (int c = -radius; c <= radius; c++)
                    if (row + r is >= 0 and < Size && column + c is >= 0 and < Size)
                        Set(row + r, column + c, Math.Max(Math.Abs(r), Math.Abs(c)) is var d && d != light1 && d != light2);
        }

        for (int i = 0; i < 15; i++)
        {
            bool on = (Format >> i & 1) != 0;
            // around the first corner, then split between the other two
            if (i < 8) Set(i < 6 ? i : i + 1, 8, on);
            else Set(8, i == 8 ? 7 : 14 - i, on);
            if (i < 8) Set(8, Size - 1 - i, on);
            else Set(Size - 15 + i, 8, on);
        }
        Set(Size - 8, 8, true);

        // two columns at a time from the right, going up and down
        byte[] all = [.. data, .. Check(data)];
        int bit = 0;
        for (int right = Size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int step = 0; step < Size; step++)
                for (int column = right; column > right - 2; column--)
                {
                    int row = (right + 1 & 2) == 0 ? Size - 1 - step : step;
                    if (taken[row, column]) continue;
                    bool on = bit < all.Length * 8 && (all[bit / 8] >> 7 - bit % 8 & 1) != 0;
                    dark[row, column] = on ^ (row + column) % 2 == 0;
                    bit++;
                }
        }
        return dark;
    }

    /// <summary>Black on white with the empty border readers need.</summary>
    public static Bitmap Draw(string text, int scale)
    {
        const int Border = 4;
        var dark = Encode(text);
        var image = new Bitmap((Size + Border * 2) * scale, (Size + Border * 2) * scale);
        using var g = Graphics.FromImage(image);
        g.Clear(Color.White);
        for (int r = 0; r < Size; r++)
            for (int c = 0; c < Size; c++)
                if (dark[r, c]) g.FillRectangle(Brushes.Black, (c + Border) * scale, (r + Border) * scale, scale, scale);
        return image;
    }

    /// <summary>Reed-Solomon check bytes.</summary>
    static byte[] Check(byte[] data)
    {
        var divisor = new byte[CheckBytes];
        divisor[^1] = 1;
        byte root = 1;
        for (int i = 0; i < CheckBytes; i++)
        {
            for (int j = 0; j < CheckBytes; j++)
                divisor[j] = (byte)(Multiply(divisor[j], root) ^ (j + 1 < CheckBytes ? divisor[j + 1] : 0));
            root = Multiply(root, 2);
        }
        var rest = new byte[CheckBytes];
        foreach (var b in data)
        {
            byte factor = (byte)(b ^ rest[0]);
            Array.Copy(rest, 1, rest, 0, CheckBytes - 1);
            rest[^1] = 0;
            for (int i = 0; i < CheckBytes; i++) rest[i] ^= Multiply(divisor[i], factor);
        }
        return rest;
    }

    static byte Multiply(byte x, byte y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--) z = z << 1 ^ (z >> 7) * 0x11D ^ (y >> i & 1) * x;
        return (byte)z;
    }
}
