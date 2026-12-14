using System.Text.Json;
using PG.Editor.Profiling;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Профайлер на C#: во что упирается кадр, строка «остальное», порядок строк, модели внутри «непрозрачного».</summary>
public sealed class ProfilerTests
{
    private static Dictionary<string, (double Average, double Worst)> Parts(params (string Name, double Average, double Worst)[] parts) =>
        parts.ToDictionary(p => p.Name, p => (p.Average, p.Worst));

    [Fact]
    public void FrameIsBoundByTheGpuOrTheCpu()
    {
        // Steam Deck: видеокарта занята, процессор стоит — профайлер так и говорит
        var deck = Parts(("physics", 1, 1), ("Mover.Update", 1, 2), ("gpu", 12, 13), ("gpu/total", 14, 15), ("gpu/shadows", 6, 7), ("gpu/grass", 5, 5.5));
        Assert.Equal((14, 2, "gpu"), ProfileMath.Verdict(deck));                   // ожидание видеокарты (gpu) — не работа процессора
        Assert.Equal("cpu", ProfileMath.Verdict(Parts(("Mover.Update", 20, 20), ("gpu/total", 3, 3)))!.Value.Side);
        Assert.Equal("both", ProfileMath.Verdict(Parts(("Mover.Update", 10, 10), ("gpu/total", 10.5, 11)))!.Value.Side);
        Assert.Null(ProfileMath.Verdict(Parts(("physics", 1, 1))));                // замеров видеокарты ещё нет
    }

    [Fact]
    public void ListAddsUpWithRestAndModelsSitInsideOpaque()
    {
        // её 11.12: «что значит непрозрачное? профайлер неполный» — внутри строки видно, какие модели его едят
        var rows = new ProfileRows();
        rows.Show(Parts(("gpu/total", 20, 21), ("gpu/opaque", 10, 11), ("gpu/shadows", 3, 3),
            ("gpu/opaque/Pine_Tree_2", 2, 3), ("gpu/opaque/Grass_2C", 6, 7), ("gpu/opaque/land", 1, 1)));
        Assert.Equal(["gpu/opaque", "gpu/rest", "gpu/shadows"], rows.Top.Select(r => r.Name));
        Assert.Equal(7, rows.Find("gpu/rest")!.Average);                           // 20 − 10 − 3: модели внутри непрозрачного второй раз не считаются
        Assert.Null(rows.Find("gpu/total"));                                       // весь кадр видеокарты — в заголовке, не строкой
        Assert.Equal(["gpu/opaque/Grass_2C", "gpu/opaque/Pine_Tree_2", "gpu/opaque/land"], rows.Find("gpu/opaque")!.Inside.Select(r => r.Name));
        Assert.Equal("Pine_Tree_2", ProfileMath.Title("gpu/opaque/Pine_Tree_2"));
    }

    [Fact]
    public void SlowestIsFirstAndAGonePartStaysAsZero()
    {
        var rows = new ProfileRows();
        rows.Show(Parts(("physics", 2, 3), ("MySystem", 20, 40)));
        Assert.Equal(["MySystem", "physics"], rows.Top.Select(r => r.Name));
        rows.Show(Parts(("physics", 30, 30)));                                     // системы больше нет
        Assert.Equal(["physics", "MySystem"], rows.Top.Select(r => r.Name));
        Assert.Equal(0, rows.Find("MySystem")!.Average);
        rows.Clear();
        Assert.Empty(rows.Top);
    }

    [Fact]
    public void ReportIsReadAndTheGraphKeepsTheLastFrames()
    {
        using var json = JsonDocument.Parse("""{"frames": [8.0, 12.0], "parts": {"physics": [2.0, 3.0]}, "garbage": 2048, "heap": 5242880, "memory": 314572800, "collections": [1, 0, 0], "objects": 7, "draws": 11, "triangles": 12345, "buffers": 1048576, "textures": 2097152}""");
        var report = ProfileReport.Read(json.RootElement);
        Assert.Equal([8.0, 12.0], report.Frames);
        Assert.Equal((2.0, 3.0), report.Parts["physics"]);
        var graph = new FrameGraph();
        graph.Add(Enumerable.Range(0, FrameGraph.History + 50).Select(n => (double)n));
        Assert.Equal(FrameGraph.History, graph.Frames.Count);
        Assert.Equal(50, graph.Frames.First());                                    // старые кадры ушли
        graph.Forget();
        Assert.Empty(graph.Frames);
    }
}
