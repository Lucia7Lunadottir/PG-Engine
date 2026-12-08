using System.Text;
using Xunit;

namespace PG.Core.Tests;

public sealed class PackTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("pg пакет ").FullName;
    private readonly byte[] key = Enumerable.Range(1, 32).Select(i => (byte)(i * 7)).ToArray();

    public void Dispose()
    {
        GameFiles.Mount(null);
        Directory.Delete(folder, true);
    }

    /// <summary>Пример из самого стандарта: шифр настоящий, а не похожий.</summary>
    [Fact]
    public void CipherMatchesRfc8439()
    {
        var data = Encoding.ASCII.GetBytes("Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.");
        ChaCha.Apply(data, Enumerable.Range(0, 32).Select(i => (byte)i).ToArray(), Convert.FromHexString("000000000000004a00000000"));
        Assert.StartsWith("6E2E359A2568F98041BA0728DD0D6981E97E7AEC1D4360C20A27AFCCFD9FAE0BF91B65C5524733AB8F593DABCD62B357", Convert.ToHexString(data));
    }

    private string Make()
    {
        var path = Path.Combine(folder, "g.pgpack");
        GamePack.Write(path, key, [("Game.json", Encoding.UTF8.GetBytes("{\"секрет\":1}")), ("Assets/Art/пони.txt", Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("сожмётся ", 500)))), ("Assets/b.bin", [1, 2, 3]), ("Assets/empty", [])]);
        return path;
    }

    [Fact]
    public void NothingIsReadableOutside()
    {
        var raw = File.ReadAllBytes(Make());
        foreach (var word in new[] { "секрет", "пони", "Assets", "Game.json", "сожм" }) Assert.Equal(-1, raw.AsSpan().IndexOf(Encoding.UTF8.GetBytes(word)));
        Assert.True(raw.Length < 900);      // и сжато
    }

    [Fact]
    public void RightKeyOpensWrongDoesNot()
    {
        var path = Make();
        var pack = GamePack.Open(path, key);
        Assert.Equal("{\"секрет\":1}", Encoding.UTF8.GetString(pack.Read("Game.json")));
        Assert.Equal([1, 2, 3], pack.Read("Assets/b.bin"));
        Assert.Empty(pack.Read("Assets/empty"));
        var wrong = (byte[])key.Clone();
        wrong[5] ^= 1;
        Assert.Throws<InvalidDataException>(() => GamePack.Open(path, wrong));
        File.WriteAllText(path, "мусор, но длинный, чтобы хватило на заголовок");
        Assert.Throws<InvalidDataException>(() => GamePack.Open(path, key));
    }

    [Fact]
    public void SameFilesLookDifferent()
    {
        var path = Path.Combine(folder, "same");
        var data = Enumerable.Range(0, 64).Select(i => (byte)(i * 37)).ToArray();
        GamePack.Write(path, key, [("a", data), ("b", data)]);
        var raw = File.ReadAllBytes(path);
        Assert.False(raw.AsSpan(20, 64).SequenceEqual(raw.AsSpan(84, 64)));
    }

    [Fact]
    public void GameReadsByUsualPaths()
    {
        var place = Path.Combine(folder, "Data", "Assets");
        GameFiles.Mount(GamePack.Open(Make(), key), place, "Assets/");
        var pony = Path.Combine(place, "Art", "пони.txt");
        Assert.True(GameFiles.Exists(pony) && GameFiles.IsPacked(pony) && !GameFiles.Exists(Path.Combine(place, "no")));
        Assert.StartsWith("сожмётся", GameFiles.ReadAllText(pony));
        Assert.Equal(3, GameFiles.Size(Path.Combine(place, "b.bin")));
        Assert.Equal([Path.Combine(place, "Art", "пони.txt"), Path.Combine(place, "b.bin"), Path.Combine(place, "empty")], GameFiles.All(place).Order(StringComparer.Ordinal));
        Assert.Single(GameFiles.All(Path.Combine(place, "Art")));
        Assert.False(GameFiles.Exists(Path.Combine(place, "..", "..", "Game.json")));
        File.WriteAllText(Path.Combine(folder, "disk.txt"), "с диска");
        Assert.Equal("с диска", GameFiles.ReadAllText(Path.Combine(folder, "disk.txt")));      // остальное — как обычно
    }
}
