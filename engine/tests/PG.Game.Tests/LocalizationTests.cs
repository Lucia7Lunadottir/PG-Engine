using Xunit;

namespace PG.Game.Tests;

public sealed class LocalizationTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("pg").FullName;

    public void Dispose()
    {
        Prefs.Open(null);
        Localization.Load([], static _ => false);
        Directory.Delete(folder, true);
    }

    private static void Load(string csv, string wanted = "Russian", Func<string, bool>? exists = null) => Localization.Load([LocalizationTable.Parse(csv)!], exists ?? (static _ => false), wanted);

    [Fact]
    public void SwitchesAndFallsBack()
    {
        Load("key,Russian,English\nplay,Играть,Play\nonly,Только,\n\n");
        Assert.Equal("Играть", Localization.Get("play"));
        Localization.SetLanguage("English");
        Assert.Equal(("Play", "Только", "nothing", "запас"), (Localization.Get("play"), Localization.Get("only"), Localization.Get("nothing"), Localization.Get("nothing", "запас")));
        int version = Localization.Version;
        Localization.SetLanguage("Klingon");
        Assert.Equal(("English", version), (Localization.Language, Localization.Version));
    }

    [Theory]
    [InlineData("key,Russian\na,Привет, мир\nb,x", "Привет, мир")]
    [InlineData("﻿key,Russian\r\na,\"раз, два,\"\"три\"\"\"\r\nb,x", "раз, два,\"три\"")]
    [InlineData("Key,Russian\na,\"две\nстроки\"\nb,x", "две\nстроки")]
    [InlineData("key\tRussian\na\tПривет,мир\nb\tx", "Привет,мир")]
    public void ReadsHerTables(string csv, string expected)
    {
        Load(csv);
        Assert.Equal((expected, "x"), (Localization.Get("a"), Localization.Get("b")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("name,age\nx,1")]
    public void OtherTablesAreIgnored(string csv) => Assert.Null(LocalizationTable.Parse(csv));

    [Fact]
    public void LanguageIsRemembered()
    {
        var file = Path.Combine(folder, "Library", "Prefs.json");
        Prefs.Open(file);
        Load("key,Russian,English\na,б,b", "");
        Localization.SetLanguage("Russian");
        Localization.SetLanguage("English");
        Prefs.Open(file);
        Load("key,Russian,English\na,б,b", "");
        Assert.Equal("English", Localization.Language);
        Prefs.SetFloat("volume", .5f);
        Prefs.Open(file);
        Assert.Equal(.5f, Prefs.GetFloat("volume"));
        File.WriteAllText(file, "{сломано");
        Prefs.Open(file);
        Assert.Equal(7, Prefs.GetInt("volume", 7));
    }

    [Fact]
    public void NumbersAndFiles()
    {
        Load("key,Russian\ncoins,Осталось {0}\nbad,{oops", exists: static f => f == "Art/Logo.Russian.png");
        Assert.Equal(("Осталось 5", "{oops"), (Localization.Format("coins", 5), Localization.Format("bad", 5)));
        Assert.Equal(("Art/Logo.Russian.png", "Art/Other.png"), (Localization.FileFor("Art/Logo.png"), Localization.FileFor("Art/Other.png")));
    }

    [Fact]
    public void ObjectOfOneLanguage()
    {
        Assert.True(new LanguageOnly { Languages = "Russian, English" }.Fits("English") && new LanguageOnly { Languages = "" }.Fits("English"));
        Assert.False(new LanguageOnly { Languages = "Russian" }.Fits("English"));
    }
}
