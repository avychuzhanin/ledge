using Ledge.Core;
using Xunit;

namespace Ledge.Tests;

public sealed class StoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ledge-store-" + Guid.NewGuid());
    private int _limit = 3;

    private ShelfStore NewStore() => new(_dir, () => _limit);

    private string MakeFile(string name, string content = "x")
    {
        Directory.CreateDirectory(Path.Combine(_dir, "src"));
        var p = Path.Combine(_dir, "src", name);
        File.WriteAllText(p, content);
        return p;
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void AddsOnTopAndSkipsDuplicates()
    {
        var s = NewStore();
        var a = MakeFile("a.txt");
        s.Add(new[] { ShelfItem.FromFile(a, false) });
        s.Add(new[] { ShelfItem.FromText("привет") });
        s.Add(new[] { ShelfItem.FromFile(a, false), ShelfItem.FromText("привет") });
        Assert.Equal(2, s.Items.Count);
        Assert.True(s.Items[0].IsText);
    }

    [Fact]
    public void ClipboardHistoryDoesNotPushOutDropsOrBoards()
    {
        var s = NewStore();
        var dropped = ShelfItem.FromFile(MakeFile("keep.txt"), false);
        s.Add(new[] { dropped });
        var boarded = ShelfItem.FromText("в стопке", ShelfSource.Clip);
        s.Add(new[] { boarded });
        s.SetBoard(new[] { boarded.Id }, Guid.NewGuid());
        for (int i = 0; i < 10; i++)
            s.Add(new[] { ShelfItem.FromText("клип " + i, ShelfSource.Clip) });

        Assert.Contains(s.Items, i => i.Id == dropped.Id);
        Assert.Contains(s.Items, i => i.Id == boarded.Id);
        Assert.Equal(3, s.Items.Count(i => i.Source == ShelfSource.Clip && i.Board == null));
        Assert.Equal("клип 9", s.Items[0].Text);
    }

    [Fact]
    public void TrimmingDeletesOnlyOwnedFiles()
    {
        _limit = 1;
        var s = NewStore();
        var blob = s.BlobPath("Картинка", "png");
        File.WriteAllBytes(blob, new byte[] { 1, 2, 3 });
        s.Add(new[] { ShelfItem.FromFile(blob, true, ShelfSource.Clip) });
        var foreign = MakeFile("чужой.txt");
        s.Add(new[] { ShelfItem.FromFile(foreign, false, ShelfSource.Clip) });
        Assert.False(File.Exists(blob));
        Assert.True(File.Exists(foreign));
        s.RemoveAll();
        Assert.True(File.Exists(foreign));
    }

    [Fact]
    public void SurvivesRestart()
    {
        var s = NewStore();
        var board = Guid.NewGuid();
        var t = ShelfItem.FromText("строка 1\nстрока 2", ShelfSource.Clip, @"C:\app.exe");
        s.Add(new[] { t });
        s.SetBoard(new[] { t.Id }, board);
        var again = NewStore();
        var back = Assert.Single(again.Items);
        Assert.Equal(t.Id, back.Id);
        Assert.Equal(board, back.Board);
        Assert.Equal(ShelfSource.Clip, back.Source);
        Assert.Equal(@"C:\app.exe", back.AppId);
        Assert.Equal("строка 1", back.Name);
    }

    [Fact]
    public void DropsMissingFilesOnLoad()
    {
        var s = NewStore();
        var f = MakeFile("gone.txt");
        s.Add(new[] { ShelfItem.FromFile(f, false) });
        File.Delete(f);
        Assert.Empty(NewStore().Items);
    }

    [Fact]
    public void RemoveHistoryKeepsHandmade()
    {
        var s = NewStore();
        s.Add(new[] { ShelfItem.FromText("руками") });
        s.Add(new[] { ShelfItem.FromText("буфер", ShelfSource.Clip) });
        s.RemoveHistory();
        Assert.Equal("руками", Assert.Single(s.Items).Text);
    }

    [Fact]
    public void ForgetBoardReturnsItems()
    {
        var s = NewStore();
        var b = Guid.NewGuid();
        var t = ShelfItem.FromText("x");
        s.Add(new[] { t });
        s.SetBoard(new[] { t.Id }, b);
        Assert.Equal(1, s.CountIn(b));
        s.ForgetBoard(b);
        Assert.Equal(0, s.CountIn(b));
        Assert.Null(s.Items[0].Board);
    }

    [Fact]
    public void BlobNamesAreUniqueAndClean()
    {
        var s = NewStore();
        var a = s.BlobPath("a/b:c*?", "svg");
        File.WriteAllText(a, "");
        var b = s.BlobPath("a/b:c*?", "svg");
        Assert.NotEqual(a, b);
        Assert.EndsWith("a-b-c-- 2.svg", b);
        Assert.EndsWith("Без имени.png", s.BlobPath("   ", "png"));
    }

    [Fact]
    public void ChangedFires()
    {
        var s = NewStore();
        int n = 0;
        s.Changed += () => n++;
        s.Add(new[] { ShelfItem.FromText("x") });
        s.RemoveAll();
        Assert.Equal(2, n);
    }

    [Fact]
    public void BoardsPersist()
    {
        var b = new BoardStore(_dir);
        var first = b.Add();
        Assert.Equal("Стопка 1", first.Name);
        b.Rename(first.Id, "  Работа  ");
        b.Recolor(first.Id, 5);
        var again = new BoardStore(_dir);
        var back = Assert.Single(again.Boards);
        Assert.Equal("Работа", back.Name);
        Assert.Equal(Spine.Color(5), again.ColorOf(back.Id));
    }
}
