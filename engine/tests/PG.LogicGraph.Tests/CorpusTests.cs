using System.Text.Json.Nodes;
using PG.LogicGraph;
using Xunit;

namespace PG.LogicGraph.Tests;

/// <summary>
/// Переезд сборщика «Логики» на C# (её решение 14.12): на каждом образце — графы из тестов редактора и её проекта, с тем,
/// что знал о проекте прежний сборщик на Python, — новый пишет тот же C# до символа и те же ошибки графа.
/// <para>
/// Одно правленое отличие (19.12, общее чтение графа <c>GraphFile</c>): перегиб провода (Reroute) — только для глаз, как во
/// всех графах. В образцах <c>d605fdc46bbfd4df</c> и <c>caf1a7f48ef9c94e</c> перегиб больше не отмечается в отладке как узел,
/// и у белого провода до перегиба нет значения <c>default</c>. Код игры тот же.
/// </para>
/// </summary>
public class CorpusTests
{
    public static TheoryData<string> Cases()
    {
        var data = new TheoryData<string>();
        foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Corpus"), "*.json").Order())
            data.Add(Path.GetFileName(path));
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void SameCodeAsBefore(string file)
    {
        var request = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Corpus", file)))!.AsObject();
        var (code, problems) = Compiler.Compile(request);
        string expected = request["code"]!.GetValue<string>();
        if (code != expected)
        {
            var a = expected.Split('\n');
            var b = code.Split('\n');
            int at = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(i => a[i] != b[i], Math.Min(a.Length, b.Length));
            Assert.Fail($"строка {at + 1}:\n было: {(at < a.Length ? a[at] : "(конец)")}\nстало: {(at < b.Length ? b[at] : "(конец)")}");
        }
        Assert.Equal(request["problems"]!.AsArray().Select(p => p!.GetValue<string>()), problems);
    }
}
