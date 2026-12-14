using System.Text.Json.Nodes;
using PG.Editor.Timeline;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Окно Timeline на C#: документ с отменой, правки клипов и дорожек, переходы (Blend) для рисования.</summary>
public sealed class TimelineDocumentTests
{
    private static TimelineDocument WithAnimation(out int track)
    {
        var doc = new TimelineDocument();
        track = TimelineEdits.AddTrack(doc, "Animation", "hero");
        return doc;
    }

    private static double[] Starts(TimelineDocument doc, int track) =>
        [.. TimelineDocument.Spots(doc.Track(track)).Select(c => TimelineDocument.Number(c, "start")).Order()];

    [Fact]
    public void NewClipGetsTheFieldsOfItsTrackKind()
    {
        var doc = WithAnimation(out int track);
        Assert.Equal("hero", doc.Track(track)["target"]!.GetValue<string>());
        int clip = TimelineEdits.AddItem(doc, track, 1.23456);
        var made = TimelineDocument.Spots(doc.Track(track))[clip]!;
        Assert.Equal(1.235, TimelineDocument.Number(made, "start"));
        Assert.Equal(ClipDefaults.Length, TimelineDocument.Number(made, "length"));
        Assert.Equal(1, TimelineDocument.Number(made, "speed"));
        Assert.Equal(ClipDefaults.AutoCurve, made["blendInCurve"]!.GetValue<string>());

        int keys = TimelineEdits.AddTrack(doc, "Property", "lamp");
        TimelineEdits.AddItem(doc, keys, 2);
        Assert.NotNull(doc.Track(keys)["keys"]);                          // у ключей свой список, длины у них нет
        Assert.Equal(2, TimelineDocument.Number(TimelineDocument.Spots(doc.Track(keys))[0], "time"));

        int signals = TimelineEdits.AddTrack(doc, "Signal", "door");
        Assert.Null(doc.Track(signals)["target"]);                        // у сигналов объект — у каждого сигнала свой
        int nested = TimelineEdits.AddTrack(doc, "Timeline");
        TimelineEdits.AddItem(doc, nested, 0);
        Assert.Equal("", TimelineDocument.Spots(doc.Track(nested))[0]!["timeline"]!.GetValue<string>());
    }

    [Fact]
    public void EveryEditIsOneUndoStep()
    {
        var doc = WithAnimation(out int track);
        TimelineEdits.AddItem(doc, track, 1);
        TimelineEdits.SetItem(doc, track, 0, "clip", "Hero.glb#Walk");
        TimelineEdits.Remove(doc, track, 0);
        Assert.Empty(TimelineDocument.Spots(doc.Track(track)));
        Assert.True(doc.Undo());
        Assert.Equal("Hero.glb#Walk", TimelineDocument.Spots(doc.Track(track))[0]!["clip"]!.GetValue<string>());
        Assert.True(doc.Undo());
        Assert.Equal("", TimelineDocument.Spots(doc.Track(track))[0]!["clip"]!.GetValue<string>());
        Assert.True(doc.Redo());
        Assert.Equal("Hero.glb#Walk", TimelineDocument.Spots(doc.Track(track))[0]!["clip"]!.GetValue<string>());
        // перетаскивание: шаг запоминают один раз, а двигают много — отмена возвращает к началу движения
        doc.Remember();
        TimelineEdits.Place(doc, track, 0, start: 3);
        TimelineEdits.Place(doc, track, 0, start: 4, length: .001);
        Assert.Equal(4, TimelineDocument.Number(TimelineDocument.Spots(doc.Track(track))[0], "start"));
        Assert.Equal(TimelineEdits.Shortest, TimelineDocument.Number(TimelineDocument.Spots(doc.Track(track))[0], "length"));
        doc.Undo();
        Assert.Equal(1, TimelineDocument.Number(TimelineDocument.Spots(doc.Track(track))[0], "start"));
    }

    [Fact]
    public void SplitAtThePlayheadKeepsTheAnimationGoing()
    {
        var doc = WithAnimation(out int track);
        TimelineEdits.AddItem(doc, track, 1);
        TimelineEdits.SetItem(doc, track, 0, "offset", .5);
        TimelineEdits.SetItem(doc, track, 0, "blendOut", .4);
        Assert.False(TimelineEdits.CanSplit(doc, track, 0, 1.01));         // у самого края не режем
        Assert.Equal(-1, TimelineEdits.SplitItem(doc, track, 0, 8));       // бегунок вне клипа
        int right = TimelineEdits.SplitItem(doc, track, 0, 1.8);
        var clips = TimelineDocument.Spots(doc.Track(track));
        Assert.Equal(.8, TimelineDocument.Number(clips[0], "length"), 3);
        Assert.Equal(1.8, TimelineDocument.Number(clips[right], "start"), 3);
        Assert.Equal(1.2, TimelineDocument.Number(clips[right], "length"), 3);
        Assert.Equal(1.3, TimelineDocument.Number(clips[right], "offset"), 3);   // правая часть — с того же места анимации
        Assert.Null(clips[0]!["blendOut"]);
        doc.Undo();
        Assert.Single(TimelineDocument.Spots(doc.Track(track)));           // разрез — один шаг отмены
    }

    [Fact]
    public void DuplicateOverrideAndTrackOrder()
    {
        var doc = WithAnimation(out int track);
        TimelineEdits.AddItem(doc, track, 1);
        TimelineEdits.DuplicateItem(doc, track, 0);                        // копия — сразу за клипом
        Assert.Equal([1, 3], Starts(doc, track));
        int over = TimelineEdits.AddOverride(doc, track);
        Assert.Equal(track + 1, over);
        Assert.True(doc.Track(over)["override"]!.GetValue<bool>());
        Assert.Equal("hero", doc.Track(over)["target"]!.GetValue<string>());
        int sound = TimelineEdits.AddTrack(doc, "Audio");
        Assert.Equal(sound - 1, TimelineEdits.MoveTrack(doc, sound, -1));
        Assert.Equal(0, TimelineEdits.MoveTrack(doc, 0, -1));              // выше первой некуда
        int copy = TimelineEdits.DuplicateTrack(doc, 0);
        Assert.NotEqual(doc.Track(0)["id"]!.GetValue<string>(), doc.Track(copy)["id"]!.GetValue<string>());
        Assert.Equal(2, TimelineDocument.Spots(doc.Track(copy)).Count);
        TimelineEdits.SetTrack(doc, 0, "target", "");
        Assert.Null(doc.Track(0)["target"]);                               // пустой объект — поля нет: играет на объекте Director
    }

    [Fact]
    public void BlendsAreSeenWhereClipsOverlap()
    {
        var track = (JsonObject)JsonNode.Parse("""
            {"id": "a", "type": "Animation", "clips": [
                {"start": 3.0, "length": 2.0},
                {"start": 0.0, "length": 4.0, "blendIn": 0.5},
                {"start": 6.0, "length": 1.0, "blendOut": 0.3, "blendOutCurve": "Linear"}]}
            """)!;
        var fades = TimelineBlends.Of(track);
        Assert.Equal((.5, 1.0), fades[1]);                                 // свой blendIn; уход — на перекрытие с соседом (3…4)
        Assert.Equal((1.0, 0.0), fades[0]);                                // сосед появляется на том же перекрытии
        Assert.Equal((0.0, .3), (fades[2].In, Math.Round(fades[2].Out, 3)));
        var clips = TimelineDocument.Spots(track);
        Assert.Equal(.25f, TimelineBlends.Weight(clips[2]!, "blendOutCurve", .25f), 4);     // своя кривая — прямая
        Assert.Equal(.15625f, TimelineBlends.Weight(clips[1]!, "blendInCurve", .25f), 4);   // без своей — плавная движка
        Assert.Empty(TimelineBlends.Of((JsonObject)JsonNode.Parse("""{"type": "Signal", "signals": [{"time": 1}]}""")!));
    }

    [Fact]
    public void FileIsReadWrittenAndABrokenOneIsEmpty()
    {
        string path = Path.Combine(Path.GetTempPath(), $"pg-timeline-{Guid.NewGuid():N}.pgtimeline");
        try
        {
            var doc = WithAnimation(out int track);
            Assert.False(doc.FixedLength);                                  // новый Timeline кончается с последним клипом
            Assert.Equal(1, doc.Length);                                    // пустой — секунда, как в игре
            TimelineEdits.AddItem(doc, track, 9);
            doc.Write(path);
            var again = TimelineDocument.Read(path);
            Assert.Equal(9 + ClipDefaults.Length, again.Length);            // по клипам: до конца последнего
            again.SetLength(fixedLength: true, 4);
            Assert.True(again.FixedLength);
            Assert.Equal(4, again.Length);                                  // заданная длина — ровно столько, хоть клип и длиннее: игра его обрежет
            again.Write(path);
            Assert.Equal(4, PG.Core.Timeline.TimelineFile.Read(System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)).RootElement).Length);      // игра читает так же
            again.SetLength(fixedLength: false, 4);
            again.Write(path);
            Assert.Equal((float)again.Length, PG.Core.Timeline.TimelineFile.Read(System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)).RootElement).Length);
            Assert.Equal("Animation", TimelineDocument.KindOf(again.Track(0)));
            File.WriteAllText(path, "{ не json");
            Assert.Empty(TimelineDocument.Read(path).Tracks);
            Assert.Empty(TimelineDocument.Read(path + ".нет").Tracks);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ClipFieldsFollowTheTrackKind()
    {
        var animation = ClipFields.Of("Animation").Select(f => f.Name).ToList();
        Assert.Equal(["start", "length", "clip", "offset", "speed", "loop", "blendIn", "blendInCurve", "blendOut", "blendOutCurve"], animation);
        Assert.Contains("OutCubic", ClipFields.Of("Animation").First(f => f.Name == "blendInCurve").Options);
        Assert.Equal(["time", "value", "ease"], ClipFields.Of("Property").Select(f => f.Name));
        Assert.Equal(["start", "length", "timeline", "offset"], ClipFields.Of("Timeline").Select(f => f.Name));
        Assert.DoesNotContain("target", ClipFields.OfTrack("Signal").Select(f => f.Name));         // у сигналов объект — у каждого свой
        Assert.Contains("mask", ClipFields.OfTrack("Animation").Select(f => f.Name));
    }

    [Fact]
    public void TweenKeepsWhereToInsideTo()
    {
        // у Tween «куда» лежит внутри to, а галочки move, turn, resize говорят, есть ли там место, поворот, размер
        var fields = ClipFields.Of("Tween");
        var clip = ClipDefaults.New("Tween", 1);
        Assert.True(ClipFields.Get(clip, "move")!.GetValue<bool>());
        Assert.False(ClipFields.Get(clip, "turn")!.GetValue<bool>());
        ClipFields.Put(clip, "turn", true, fields);
        Assert.Equal("[0,0,0]", clip["to"]!["rotation"]!.ToJsonString());
        ClipFields.Put(clip, "position", new JsonArray(0.0, 5.0, 0.0), fields);
        Assert.Equal(5, clip["to"]!["position"]![1]!.GetValue<double>());
        ClipFields.Put(clip, "move", false, fields);
        Assert.Null(clip["to"]!["position"]);
        ClipFields.Put(clip, "toObject", "gate", fields);
        Assert.Equal("gate", clip["toObject"]!.GetValue<string>());
        ClipFields.Put(clip, "toObject", "", fields);
        Assert.Null(clip["toObject"]);                                     // нет объекта — нет и поля
    }
}
