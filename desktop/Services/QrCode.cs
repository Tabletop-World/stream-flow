using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StreamFlow.Services;

// QR version 4, error correction L, byte mode, mask 0.
public static class QrCode
{
    private const int Size = 33;
    public static BitmapSource Render(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length > 78) throw new ArgumentException("QR text is too long.");
        var bits = new List<bool>();
        void Append(int value, int count) { for (int i = count - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0); }
        Append(4, 4); Append(bytes.Length, 8);
        foreach (byte b in bytes) Append(b, 8);
        Append(0, Math.Min(4, 640 - bits.Count));
        while (bits.Count % 8 != 0) bits.Add(false);
        for (int i = 0; bits.Count < 640; i++) Append(i % 2 == 0 ? 0xEC : 0x11, 8);
        byte[] data = new byte[80];
        for (int i = 0; i < 640; i++) if (bits[i]) data[i / 8] |= (byte)(1 << (7 - i % 8));
        byte Multiply(byte x, byte y)
        {
            int z = 0;
            for (int i = 7; i >= 0; i--) { z = (z << 1) ^ ((z >> 7) * 0x11D); z ^= ((y >> i) & 1) * x; }
            return (byte)z;
        }
        byte[] divisor = new byte[20]; divisor[19] = 1;
        byte root = 1;
        for (int i = 0; i < 20; i++)
        {
            for (int j = 0; j < 20; j++)
            {
                divisor[j] = Multiply(divisor[j], root);
                if (j + 1 < 20) divisor[j] ^= divisor[j + 1];
            }
            root = Multiply(root, 2);
        }
        byte[] ecc = new byte[20];
        foreach (byte b in data)
        {
            byte factor = (byte)(b ^ ecc[0]);
            Array.Copy(ecc, 1, ecc, 0, 19); ecc[19] = 0;
            for (int j = 0; j < 20; j++) ecc[j] ^= Multiply(divisor[j], factor);
        }
        var code = new byte[100]; data.CopyTo(code, 0); ecc.CopyTo(code, 80);
        bool[,] modules = new bool[Size, Size], fixedCells = new bool[Size, Size];
        void Set(int x, int y, bool black)
        {
            if (x < 0 || y < 0 || x >= Size || y >= Size) return;
            modules[x, y] = black; fixedCells[x, y] = true;
        }
        for (int i = 0; i < Size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
        void Finder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++)
            {
                int d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                Set(cx + dx, cy + dy, d != 2 && d != 4);
            }
        }
        Finder(3, 3); Finder(Size - 4, 3); Finder(3, Size - 4);
        for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++)
            Set(26 + dx, 26 + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        const int format = 0x77C4;
        bool F(int i) => ((format >> i) & 1) != 0;
        for (int i = 0; i <= 5; i++) Set(8, i, F(i));
        Set(8, 7, F(6)); Set(8, 8, F(7)); Set(7, 8, F(8));
        for (int i = 9; i < 15; i++) Set(14 - i, 8, F(i));
        for (int i = 0; i < 8; i++) Set(Size - 1 - i, 8, F(i));
        for (int i = 8; i < 15; i++) Set(8, Size - 15 + i, F(i));
        Set(8, Size - 8, true);
        int bit = 0;
        for (int right = Size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            bool upward = ((right + 1) & 2) == 0;
            for (int vert = 0; vert < Size; vert++)
            {
                int y = upward ? Size - 1 - vert : vert;
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j;
                    if (fixedCells[x, y]) continue;
                    bool value = bit < 800 && ((code[bit / 8] >> (7 - bit % 8)) & 1) != 0;
                    modules[x, y] = value ^ ((x + y) % 2 == 0); bit++;
                }
            }
        }
        const int scale = 8, quiet = 4;
        int width = (Size + quiet * 2) * scale;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, width));
            for (int y = 0; y < Size; y++) for (int x = 0; x < Size; x++)
                if (modules[x, y]) dc.DrawRectangle(Brushes.Black, null, new Rect((x + quiet) * scale, (y + quiet) * scale, scale, scale));
        }
        var image = new RenderTargetBitmap(width, width, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual); image.Freeze(); return image;
    }
}
