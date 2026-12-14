using Ledge.Core;
using Xunit;

namespace Ledge.Tests;

public sealed class ItemTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ledge-item-" + Guid.NewGuid());

    public ItemTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Theory]
    [InlineData(1, "знак")]
    [InlineData(2, "знака")]
    [InlineData(5, "знаков")]
    [InlineData(11, "знаков")]
    [InlineData(21, "знак")]
    [InlineData(112, "знаков")]
    [InlineData(1004, "знака")]
    public void RussianPlurals(int n, string word) =>
        Assert.Equal(word, Plural.Ru(n, "знак", "знака", "знаков"));

    [Fact]
    public void BytesLikeExplorer()
    {
        Assert.Equal("0 байт", Bytes.Str(0));
        Assert.Equal("442 байта", Bytes.Str(442));
        Assert.Equal("12 КБ", Bytes.Str(12 * 1024));
        Assert.Equal("1,2 МБ", Bytes.Str((long)(1.2 * 1024 * 1024)));
        Assert.Equal("2,5 ГБ", Bytes.Str((long)(2.5 * 1024 * 1024 * 1024)));
    }

    [Fact]
    public void WhenLabels()
    {
        var now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal("только что", When.Label(now.AddSeconds(-20), now));
        Assert.Equal("5 минут назад", When.Label(now.AddMinutes(-5), now));
        Assert.Equal("1 час назад", When.Label(now.AddHours(-1), now));
        Assert.Equal("3 дня назад", When.Label(now.AddDays(-3), now));
        Assert.Contains("ноября", When.Label(new DateTime(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc), now));
    }

    [Fact]
    public void TextTitleIsFirstLine()
    {
        var t = ShelfItem.FromText("\n\n   Привет, мир   \nдальше");
        Assert.Equal("Привет, мир", t.Name);
        var long_ = ShelfItem.FromText(new string('а', 100));
        Assert.Equal(45, long_.Name.Length);
        Assert.Equal(ShelfKind.Text, t.Kind);
        Assert.Equal("текст · 26 знаков", t.Subtitle);
    }

    [Fact]
    public void KindsByFile()
    {
        var png = Path.Combine(_dir, "a.PNG");
        File.WriteAllBytes(png, Png(3, 2));
        var url = Path.Combine(_dir, "site.url");
        File.WriteAllText(url, Links.UrlFile("https://example.com/x"));
        var folder = Path.Combine(_dir, "папка");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "1.txt"), "1");
        var svg = Path.Combine(_dir, "v.svg");
        File.WriteAllText(svg, "<svg/>");

        Assert.Equal(ShelfKind.Image, ShelfItem.FromFile(png, false).Kind);
        Assert.Equal("3 × 2", ShelfItem.FromFile(png, false).Measure);
        var link = ShelfItem.FromFile(url, true);
        Assert.Equal(ShelfKind.Link, link.Kind);
        Assert.Equal("https://example.com/x", link.LinkAddress);
        var f = ShelfItem.FromFile(folder, false);
        Assert.Equal(ShelfKind.Folder, f.Kind);
        Assert.Equal("папка · 1", f.Subtitle);
        Assert.Equal("папка", f.Name);
        Assert.Equal(ShelfKind.File, ShelfItem.FromFile(svg, false).Kind);
    }

    [Fact]
    public void SearchHaystack()
    {
        var t = ShelfItem.FromText("Счёт за декабрь", ShelfSource.Clip, @"C:\Telegram.exe");
        var hay = t.Haystack(_ => "Telegram Desktop");
        Assert.Contains("счёт", hay);
        Assert.Contains("telegram desktop", hay);
        var visible = KindFilterExt.Visible(new[] { t, ShelfItem.FromText("другое") }, null,
                                            KindFilter.All, " ДЕКАБРЬ ", _ => null);
        Assert.Single(visible);
        Assert.Empty(KindFilterExt.Visible(new[] { t }, null, KindFilter.Image, "", null));
        Assert.Empty(KindFilterExt.Visible(new[] { t }, Guid.NewGuid(), KindFilter.All, "", null));
    }

    [Fact]
    public void LinksAndSvg()
    {
        Assert.True(Links.IsBareLink(" https://ya.ru/search?q=1 ", out var u));
        Assert.Equal("ya.ru", u!.Host);
        Assert.False(Links.IsBareLink("смотри https://ya.ru", out _));
        Assert.False(Links.IsBareLink("ftp://x.org", out _));
        Assert.False(Links.IsBareLink("C:\\file.txt", out _));
        Assert.True(Links.LooksLikeSvg("  <svg xmlns='…'></svg>"));
        Assert.True(Links.LooksLikeSvg("<?xml version=\"1.0\"?>\n<svg></svg>"));
        Assert.False(Links.LooksLikeSvg("<div>"));
        Assert.Equal("github.com", Links.HostName("https://www.github.com/a"));
    }

    [Fact]
    public void ImageHeaders()
    {
        Assert.True(ImageHeader.TryGetSize(new MemoryStream(Png(640, 480)), out var w, out var h));
        Assert.Equal((640, 480), (w, h));

        var gif = new byte[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a', 10, 0, 20, 0, 0, 0 };
        Assert.True(ImageHeader.TryGetSize(new MemoryStream(gif), out w, out h));
        Assert.Equal((10, 20), (w, h));

        // JPEG: SOI, APP0 длиной 16, SOF0 с размером 300×200
        var jpg = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        jpg.AddRange(new byte[14]);
        jpg.AddRange(new byte[] { 0xFF, 0xC0, 0x00, 0x11, 0x08, 0x00, 0xC8, 0x01, 0x2C });
        jpg.AddRange(new byte[12]);
        Assert.True(ImageHeader.TryGetSize(new MemoryStream(jpg.ToArray()), out w, out h));
        Assert.Equal((300, 200), (w, h));

        Assert.False(ImageHeader.TryGetSize(new MemoryStream(new byte[40]), out _, out _));
    }

    [Fact]
    public void MissingFileOnUnpluggedDriveIsKept()
    {
        var gone = ShelfItem.FromFile(Path.Combine(_dir, "нет.txt"), false);
        Assert.False(gone.Exists);
    }

    [Fact]
    public void KeepRule()
    {
        var s = new Settings(null);
        Assert.True(s.KeepAfterDrag);
        Assert.False(s.ShouldRemoveAfterDrag(moved: false));
        Assert.True(s.ShouldRemoveAfterDrag(moved: true));
        s.KeepAfterDrag = false;
        Assert.True(s.ShouldRemoveAfterDrag(moved: false));
        Assert.True(s.WideMode);
        Assert.Equal(200, s.HistoryLimit);
        s.WideMode = false;
        Assert.Equal(25, s.HistoryLimit);
    }

    /// <summary>Минимальный PNG: только подпись и IHDR — для чтения размера этого хватает.</summary>
    private static byte[] Png(int w, int h)
    {
        var b = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 }.CopyTo(b, 0);
        b[16] = (byte)(w >> 24); b[17] = (byte)(w >> 16); b[18] = (byte)(w >> 8); b[19] = (byte)w;
        b[20] = (byte)(h >> 24); b[21] = (byte)(h >> 16); b[22] = (byte)(h >> 8); b[23] = (byte)h;
        return b;
    }
}
