namespace Ledge.Core;

/// <summary>
/// Размер картинки в пикселях по заголовку файла — без загрузки самой картинки.
/// Нужен карточке («2400 × 2400») и сверке снимков экрана с буфером.
/// </summary>
public static class ImageHeader
{
    public static bool TryGetSize(string path, out int width, out int height)
    {
        width = height = 0;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                                          FileShare.ReadWrite | FileShare.Delete);
            return TryGetSize(fs, out width, out height);
        }
        catch { return false; }
    }

    public static bool TryGetSize(Stream s, out int width, out int height)
    {
        width = height = 0;
        var head = new byte[32];
        int got = ReadFull(s, head, 0, head.Length);
        if (got < 10) return false;

        // PNG: подпись и IHDR
        if (got >= 24 && head[0] == 0x89 && head[1] == 'P' && head[2] == 'N' && head[3] == 'G')
        {
            width = BE32(head, 16);
            height = BE32(head, 20);
            return width > 0 && height > 0;
        }
        // GIF
        if (head[0] == 'G' && head[1] == 'I' && head[2] == 'F')
        {
            width = head[6] | head[7] << 8;
            height = head[8] | head[9] << 8;
            return width > 0 && height > 0;
        }
        // BMP
        if (got >= 26 && head[0] == 'B' && head[1] == 'M')
        {
            width = LE32(head, 18);
            height = Math.Abs(LE32(head, 22));
            return width > 0 && height > 0;
        }
        // WebP
        if (got >= 30 && head[0] == 'R' && head[1] == 'I' && head[2] == 'F' && head[3] == 'F'
            && head[8] == 'W' && head[9] == 'E' && head[10] == 'B' && head[11] == 'P')
        {
            var kind = System.Text.Encoding.ASCII.GetString(head, 12, 4);
            switch (kind)
            {
                case "VP8X":
                    width = 1 + (head[24] | head[25] << 8 | head[26] << 16);
                    height = 1 + (head[27] | head[28] << 8 | head[29] << 16);
                    return true;
                case "VP8L":
                    int b0 = head[21], b1 = head[22], b2 = head[23], b3 = head[24];
                    width = 1 + (b0 | (b1 & 0x3F) << 8);
                    height = 1 + ((b1 >> 6) | b2 << 2 | (b3 & 0x0F) << 10);
                    return true;
                case "VP8 ":
                    width = (head[26] | head[27] << 8) & 0x3FFF;
                    height = (head[28] | head[29] << 8) & 0x3FFF;
                    return width > 0 && height > 0;
            }
            return false;
        }
        // JPEG: идём по сегментам до кадра SOFn
        if (head[0] == 0xFF && head[1] == 0xD8)
        {
            if (!s.CanSeek) return false;
            s.Position = 2;
            var buf = new byte[9];
            while (true)
            {
                int b;
                do { b = s.ReadByte(); } while (b == 0xFF);
                if (b < 0) return false;
                int marker = b;
                if (marker == 0xD8 || marker is >= 0xD0 and <= 0xD7 || marker == 0x01) continue;
                if (ReadFull(s, buf, 0, 2) < 2) return false;
                int len = buf[0] << 8 | buf[1];
                if (len < 2) return false;
                bool sof = marker is >= 0xC0 and <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
                if (sof)
                {
                    if (ReadFull(s, buf, 0, 5) < 5) return false;
                    height = buf[1] << 8 | buf[2];
                    width = buf[3] << 8 | buf[4];
                    return width > 0 && height > 0;
                }
                if (marker == 0xD9 || marker == 0xDA) return false;
                s.Seek(len - 2, SeekOrigin.Current);
            }
        }
        return false;
    }

    private static int ReadFull(Stream s, byte[] b, int off, int n)
    {
        int total = 0;
        while (total < n)
        {
            int r = s.Read(b, off + total, n - total);
            if (r <= 0) break;
            total += r;
        }
        return total;
    }

    private static int BE32(byte[] b, int i) => b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3];
    private static int LE32(byte[] b, int i) => b[i] | b[i + 1] << 8 | b[i + 2] << 16 | b[i + 3] << 24;
}
