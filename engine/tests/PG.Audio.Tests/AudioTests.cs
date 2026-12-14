using System.Numerics;
using System.Text.Json;
using PG.Core;
using Xunit;

namespace PG.Sounds.Tests;

/// <summary>Настоящий звук, но без колонок: считаем и смотрим, что получилось.</summary>
public sealed class AudioTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("pg звук ").FullName;      // с кириллицей и пробелом
    private readonly World world;
    private readonly AudioPlayer player;
    private readonly SceneRecords scene = new();
    private readonly List<string> missing = [];

    public AudioTests()
    {
        Wave("tone.wav", 440, 4);
        Wave("low.wav", 110, 4);
        Wave("high.wav", 8000, 4);
        Wave("short.wav", 440, .1f);
        var code = new GameCode();
        AudioComponents.AddTo(code);
        world = World.Current = new World(code);
        player = new AudioPlayer(world, name => File.Exists(Path.Combine(folder, name)) ? Path.Combine(folder, name) : null, Where, silent: true);
        player.Missing += missing.Add;
        world.Sound = player;
    }

    public void Dispose()
    {
        player.Dispose();
        world.Dispose();
        Directory.Delete(folder, true);
    }

    private Matrix4x4? Where(string id)
    {
        if (world.Find(id) is not { } e) return null;
        var t = e.GetComponent<Transform>();
        return Matrix4x4.CreateScale(t.Scale) * Matrix4x4.CreateFromQuaternion(t.Rotation) * Matrix4x4.CreateTranslation(t.Position);
    }

    private void Wave(string name, float hz, float seconds)
    {
        int n = (int)(48000 * seconds);
        using var w = new BinaryWriter(File.Create(Path.Combine(folder, name)));
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(48000); w.Write(96000); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
        for (int i = 0; i < n; i++) w.Write((short)(MathF.Sin(i * MathF.Tau * hz / 48000) * 16000));
    }

    private void Put(string id, string components, string at = "0,0,0", string scale = "1,1,1")
    {
        scene.Apply(JsonDocument.Parse($"{{\"{id}\":{{\"components\":{{\"Transform\":{{\"Position\":[{at}],\"Scale\":[{scale}]}},{components}}}}}}}").RootElement);
        world.Put(id, scene.All[id]);
    }

    /// <summary>Сколько громкости в левом и правом ухе за последние мгновения. Уши в нуле, смотрят в −Z.</summary>
    private (float Left, float Right) Hear(float seconds = .3f, Vector3 ears = default, bool run = true, Vector3? right = null)
    {
        for (float t = 0; t < seconds; t += 1f / 60) player.Step(new Listener(ears, right ?? Vector3.UnitX), 1f / 60, run);
        var (l, r) = (0f, 0f);
        var all = player.Device?.Heard ?? [];
        for (int i = 0; i < all.Length; i += 2) (l, r) = (l + all[i] * all[i], r + all[i + 1] * all[i + 1]);
        return (MathF.Sqrt(l / Math.Max(1, all.Length / 2)), MathF.Sqrt(r / Math.Max(1, all.Length / 2)));
    }

    private float Loud(float seconds = .3f, Vector3 ears = default) => Hear(seconds, ears) is var (l, r) ? l + r : 0;

    private ref AudioSource Source(string id) => ref world.Find(id)!.Value.GetComponent<AudioSource>();

    private const string Flat = "\"Spatial\":false";

    [Fact]
    public void NothingToPlayMeansNoDevice()
    {
        Hear();
        Assert.Null(player.Device);
    }

    [Fact]
    public void StartsStopsPausesAndLoops()
    {
        Put("a", "\"AudioSource\":{\"Clip\":\"tone.wav\",\"Spatial\":false}");
        Assert.True(Loud() > .2f);
        Assert.True(Source("a").IsPlaying && Source("a").Time > .2f);
        Source("a").Pause();
        Assert.True(Loud() < .01f);
        float at = Source("a").Time;
        Source("a").UnPause();
        Assert.True(Loud(.1f) > .2f && Source("a").Time > at);
        Source("a").Stop();
        Assert.True(Loud() < .01f && Source("a").Time < .05f);
        Put("a", "\"AudioSource\":{\"Clip\":\"short.wav\",\"Spatial\":false}");
        Source("a").Play();
        Loud(.5f);
        Assert.False(Source("a").IsPlaying);             // короткий кончился
        Put("a", "\"AudioSource\":{\"Clip\":\"short.wav\",\"Loop\":true,\"Spatial\":false}");
        Source("a").Play();
        Assert.True(Loud(1) > .2f);
        world.Put("a", null);
        Assert.True(Loud() < .01f && player.Playing == 0);
    }

    [Fact]
    public void VolumeEditDoesNotRestart()
    {
        Put("a", "\"AudioSource\":{\"Clip\":\"tone.wav\",\"Spatial\":false}");
        float full = Loud(1);
        Put("a", "\"AudioSource\":{\"Clip\":\"tone.wav\",\"Spatial\":false,\"Volume\":0.25}");
        float quiet = Loud();
        Assert.InRange(quiet / full, .2f, .3f);
        Assert.True(Source("a").Time > 1);
    }

    [Fact]
    public void PlayOnStartIsObeyed()
    {
        Put("a", "\"AudioSource\":{\"Clip\":\"tone.wav\",\"Spatial\":false,\"PlayOnStart\":false}");
        Assert.True(Loud() < .01f);
        Source("a").Play();
        Assert.True(Loud() > .2f);
    }

    [Fact]
    public void SideAndDistance()
    {
        Put("a", "\"AudioSource\":{\"Clip\":\"tone.wav\",\"Loop\":true,\"MaxDistance\":20}", "5,0,0");
        var (l, r) = Hear();
        Assert.True(r > l * 1.5f, $"{l} {r}");
        float near = l + r;
        world.Find("a")!.Value.GetComponent<Transform>().Position = new(-5, 0, 0);
        (l, r) = Hear();
        Assert.True(l > r * 1.5f, $"{l} {r}");
        world.Find("a")!.Value.GetComponent<Transform>().Position = new(10, 0, 0);
        Assert.True(Loud(.6f) < near * .7f);
        world.Find("a")!.Value.GetComponent<Transform>().Position = new(21, 0, 0);
        Assert.True(Loud() < .001f);
    }

    [Theory]
    [InlineData(.5f, 1, AudioRolloff.Smooth)]
    [InlineData(1, 1, AudioRolloff.Smooth)]
    [InlineData(11, .25f, AudioRolloff.Smooth)]
    [InlineData(21, 0, AudioRolloff.Smooth)]
    [InlineData(11, .5f, AudioRolloff.Linear)]
    [InlineData(2, .5f, AudioRolloff.Realistic)]
    public void DistanceCurve(float distance, float want, AudioRolloff rolloff) => Assert.Equal(want, Voice.Distance(distance, 1, 21, rolloff), 3);

    /// <summary>Её жалоба 08.12: крутишь камеру — звук то тише, то громче.</summary>
    [Theory]
    [InlineData(3, 1, 30)]
    [InlineData(20, 50, 500)]
    [InlineData(100, 50, 500)]
    public void TurningCameraDoesNotChangeLoudness(float distance, float near, float far)
    {
        Put("a", FormattableString.Invariant($"\"AudioSource\":{{\"Clip\":\"tone.wav\",\"Loop\":true,\"MinDistance\":{near},\"MaxDistance\":{far}}}"), FormattableString.Invariant($"{distance},0,0"));
        var all = new List<float>();
        for (int i = 0; i < 12; i++)
        {
            var (l, r) = Hear(.5f, right: new Vector3(MathF.Cos(i * .52f), 0, MathF.Sin(i * .52f)));
            all.Add(MathF.Sqrt(l * l + r * r));
        }
        Assert.True(all.Max() / all.Min() < 1.06f, string.Join(' ', all));
    }

    [Fact]
    public void InsideMinDistanceVolumeIsSteadyEverywhere()
    {
        Put("a", "\"AudioSource\":{\"Clip\":\"tone.wav\",\"Loop\":true,\"MinDistance\":50,\"MaxDistance\":500}");
        var all = new List<float>();
        foreach (float x in new[] { 0f, 1, 5, 20, 45, 49 })
        {
            var (l, r) = Hear(1f, new(x, 0, 3));
            all.Add(MathF.Sqrt(l * l + r * r));
        }
        Assert.True(all.Max() / all.Min() < 1.06f, string.Join(' ', all));
        var (nearLeft, nearRight) = Hear(1, new(-2, 0, 0));
        Assert.InRange(nearRight / nearLeft, .95f, 1.1f);            // вплотную звук вокруг, а не в одном ухе
    }

    [Fact]
    public void WalkingAwayIsSmoothAndOnlyQuieter()
    {
        Put("a", "\"AudioSource\":{\"Clip\":\"tone.wav\",\"Loop\":true,\"MinDistance\":2,\"MaxDistance\":20}");
        float last = float.MaxValue, biggest = 0;
        for (float x = 0; x <= 21; x += .5f)
        {
            var (l, r) = Hear(.5f, new(x, 0, 0));
            float now = MathF.Sqrt(l * l + r * r);
            Assert.True(now <= last + .01f, $"на {x} м стало громче: {last} -> {now}");
            if (last < 100) biggest = Math.Max(biggest, last - now);
            last = now;
        }
        Assert.True(last < .001f && biggest < .05f, $"рывок {biggest}");
    }

    [Fact]
    public void OneShotsFromCode()
    {
        Audio.Play(new AudioClipLink("short.wav"));
        Assert.True(Loud(.05f) > .1f);
        Loud(.5f);
        Assert.Equal(0, player.Playing);
        Audio.Play(new AudioClipLink("short.wav"), new Vector3(500, 0, 0));        // не слышно — и не тратим
        Hear(.02f);
        Assert.Equal(0, player.Playing);
        for (int i = 0; i < 500; i++) Audio.Play(new AudioClipLink("tone.wav"), volume: .01f);
        Hear(.02f);
        Assert.True(player.Playing <= 64);
    }

    [Fact]
    public void ManyVoicesDoNotCrackle()
    {
        for (int i = 0; i < 60; i++) Audio.Play(new AudioClipLink("tone.wav"));
        Hear(.3f);
        Assert.All(player.Device!.Heard, v => Assert.InRange(v, -1.001f, 1.001f));
    }

    [Fact]
    public void MusicCrossfadesAndIsNotRestarted()
    {
        Audio.PlayMusic(new AudioClipLink("tone.wav"), fade: .5f);
        float start = Loud(.05f), full = Loud(1);
        Assert.True(start < full * .5f);
        Audio.PlayMusic(new AudioClipLink("tone.wav"));
        Assert.True(Loud(.05f) > full * .8f);
        Audio.PlayMusic(new AudioClipLink("low.wav"), fade: .4f);
        Loud(1);
        Assert.Equal(1, player.Playing);
        Audio.StopMusic(.2f);
        Assert.True(Loud(1) < .01f);
    }

    [Fact]
    public void GroupsVolumeMuteSolo()
    {
        Put("a", "\"AudioSource\":{\"Clip\":\"tone.wav\",\"Loop\":true,\"Spatial\":false,\"Group\":\"Music\"}");
        float full = Loud();
        Audio.SetVolume("Music", .5f);
        Assert.InRange(Loud(.5f) / full, .45f, .55f);
        Audio.SetVolume("Master", 0);
        Assert.True(Loud(.5f) < .01f);
        Audio.SetVolume("Master", 1);
        Audio.SetVolume("Music", 1);
        player.Use([.. Mixer.Standard.Select(g => g.Name == "Music" ? g with { Mute = true } : g)]);
        Assert.True(Loud(.5f) < .01f);
        player.Use([.. Mixer.Standard.Select(g => g.Name == "Voice" ? g with { Solo = true } : g)]);
        Assert.True(Loud(.5f) < .01f);
        player.Use([.. Mixer.Standard.Select(g => g.Name == "Music" ? g with { Solo = true } : g)]);
        Assert.True(Loud(.5f) > full * .9f);
        player.Muted = true;
        Assert.True(Loud(.5f) < .01f);
    }

    [Fact]
    public void VoiceDucksMusic()
    {
        Put("m", "\"AudioSource\":{\"Clip\":\"tone.wav\",\"Loop\":true,\"Spatial\":false,\"Group\":\"Music\"}");
        Loud(.5f);
        float before = player.Mixer!.Level("Music");
        Put("v", "\"AudioSource\":{\"Clip\":\"low.wav\",\"Loop\":true,\"Spatial\":false,\"Group\":\"Voice\"}");
        Loud(2);
        Assert.InRange(player.Mixer.Level("Music") / before, .4f, .65f);
        Source("v").Stop();
        Loud(4);
        Assert.True(player.Mixer.Level("Music") > before * .9f);
    }

    [Theory]
    [InlineData("high.wav", 500, 0, .1f)]
    [InlineData("low.wav", 2000, 0, 2f)]
    [InlineData("low.wav", 0, 2000, .1f)]
    public void FiltersCutTheirFrequencies(string clip, float low, float high, float most)
    {
        Put("a", $"\"AudioSource\":{{\"Clip\":\"{clip}\",\"Loop\":true,{Flat}}}");
        float before = Loud();
        player.Use([.. Mixer.Standard.Select(g => g.Name == "Effects" ? g with { Lowpass = low, Highpass = high } : g)]);
        float after = Loud(.5f);
        if (most < 1) Assert.True(after < before * most, $"{before} {after}");
        else Assert.True(after > before * .9f, $"{before} {after}");
    }

    [Theory]
    [InlineData("echo")]
    [InlineData("reverb")]
    public void TailIsHeardAfterSound(string what)
    {
        Put("a", $"\"AudioSource\":{{\"Clip\":\"short.wav\",{Flat},\"PlayOnStart\":false}}");
        Source("a").Play();
        Loud(.25f);
        Assert.True(Loud(.2f) < .001f);                 // без эффекта — тишина
        player.Use([.. Mixer.Standard.Select(g => g.Name == "Effects" ? what == "echo" ? g with { Echo = .6f, EchoTime = .3f } : g with { Reverb = .8f, RoomSize = .9f } : g)]);
        Hear(.5f);
        Source("a").Play();
        Hear(.2f);
        float tail = 0;
        for (int i = 0; i < 12; i++) tail = Math.Max(tail, Loud(.03f));
        Assert.True(tail > .003f, $"{tail}");
        Assert.True(Loud(12) < .02f);                   // и затихает, а не заводится
    }

    [Fact]
    public void ReverbZoneWorksOnlyInside()
    {
        Put("z", "\"ReverbZone\":{\"Lowpass\":300,\"Reverb\":0,\"Blend\":2}", "0,0,0", "10,10,10");
        Put("a", $"\"AudioSource\":{{\"Clip\":\"high.wav\",\"Loop\":true,{Flat}}}");
        float inside = Loud(.5f), outside = Loud(.5f, new(50, 0, 0));
        Assert.True(inside < outside * .2f, $"{inside} {outside}");
    }

    [Fact]
    public void MusicZoneChangesMusic()
    {
        Put("z", "\"MusicZone\":{\"Clip\":\"tone.wav\",\"Fade\":0.1}", "0,0,0", "10,10,10");
        Assert.True(Loud(.5f, new(50, 0, 0)) < .01f);
        Assert.True(Loud(.5f) > .1f);
    }

    private sealed class Wall : IPhysics
    {
        public bool On;
        public float At = .5f;
        public void Step(float delta) { }
        public void Remove(Friflo.Engine.ECS.Entity entity) { }
        public IReadOnlyList<ContactEvent> Contacts(ContactKind kind, bool trigger) => [];
        public IReadOnlyList<Friflo.Engine.ECS.Entity> Inside(Vector3 center, float radius, ulong layers) => [];
        public void Slide(Friflo.Engine.ECS.Entity self, ref Vector3 position, ref Vector3 velocity, in Capsule shape, float force, float delta) { }
        public SweepHit? Sweep(Friflo.Engine.ECS.Entity self, Vector3 from, Vector3 way, float radius, ulong layers = ulong.MaxValue) => On ? new SweepHit(from, Vector3.UnitY, At, default) : null;
        public void Dispose() { }
    }

    [Fact]
    public void WallMuffles()
    {
        var wall = new Wall();
        world.Physics = wall;
        Put("a", "\"AudioSource\":{\"Clip\":\"high.wav\",\"Loop\":true,\"Occlusion\":1,\"MinDistance\":1}", "0,0,-5");
        float clear = Loud(.5f);
        wall.On = true;
        Assert.True(Loud(3) < clear * .5f);
        wall.At = .95f;             // пол под самим источником — не стена
        Assert.True(Loud(3) > clear * .9f);
        wall.At = .5f;
        wall.On = false;
        Assert.True(Loud(3) > clear * .9f);
        world.Physics = null;
    }

    [Fact]
    public void PauseStopsAllButMenu()
    {
        Put("a", $"\"AudioSource\":{{\"Clip\":\"tone.wav\",\"Loop\":true,{Flat}}}");
        Loud();
        Audio.Paused = true;
        Assert.True(Loud() < .01f);
        Audio.Play(new AudioClipLink("tone.wav"));
        Assert.True(Loud() > .1f);
        Audio.Paused = false;
        Assert.True(Source("a").Time > 0);
        // пауза редактора: стоит вообще всё
        float at = Source("a").Time;
        Hear(.5f, run: false);
        Assert.Equal(at, Source("a").Time);
    }

    [Fact]
    public void MissingAndBrokenFilesAreToldOnce()
    {
        File.WriteAllText(Path.Combine(folder, "bad.wav"), "это не звук");
        Put("a", "\"AudioSource\":{\"Clip\":\"none.wav\"}");
        Put("b", "\"AudioSource\":{\"Clip\":\"bad.wav\"}");
        for (int i = 0; i < 5; i++) Audio.Play(new AudioClipLink("none.wav"));
        Hear(1);
        Assert.Equal(["bad.wav", "none.wav"], missing.Order());
    }

    [Fact]
    public void EventsCallIt()
    {
        Put("a", $"\"AudioSource\":{{\"Clip\":\"tone.wav\",{Flat},\"PlayOnStart\":false}}");
        Assert.True(Loud() < .01f);
        world.Call(new EventCall(new ObjectLink("a"), "AudioSource.Play", default));
        world.Step(1f / 60);
        Assert.True(Loud() > .2f);
    }

    /// <summary>Сколько раз в секунду волна пересекает ноль: по этому видно, какая часть файла звучит.</summary>
    private float Pitch(float seconds)
    {
        Hear(seconds);
        var all = player.Device!.Heard;
        int crossings = 0;
        for (int i = 2; i < all.Length; i += 2)
            if (all[i - 2] <= 0 && all[i] > 0) crossings++;
        return crossings / (all.Length / 2 / 48000f);
    }

    [Theory]
    [InlineData("tune.wav", false)]
    [InlineData("long.wav", true)]          // такой читается с диска по ходу
    public void IntroPlaysOnceThenOnlyTheLoop(string name, bool isLong)
    {
        float intro = isLong ? 20 : 1, loop = 1;
        using (var w = new BinaryWriter(File.Create(Path.Combine(folder, name))))
        {
            int n = (int)(48000 * (intro + loop + 1));       // вступление 300 Гц, петля 900 Гц, хвост 2400 Гц, его слышно быть не должно
            w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(48000); w.Write(96000); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
            for (int i = 0; i < n; i++)
            {
                float t = i / 48000f, hz = t < intro ? 300 : t < intro + loop ? 900 : 2400;
                w.Write((short)(MathF.Sin(t * MathF.Tau * hz) * 16000));
            }
        }
        File.WriteAllText(Path.Combine(folder, name + ".meta"), FormattableString.Invariant($"{{\"loop_start\":{intro},\"loop_end\":{intro + loop}}}"));
        Put("a", $"\"AudioSource\":{{\"Clip\":\"{name}\",\"Loop\":true,{Flat}}}");
        Assert.InRange(Pitch(.5f), 200, 400);
        Hear(intro - .3f);
        for (int i = 0; i < 8; i++)
        {
            float hz = Pitch(.45f);
            Assert.True(hz is > 750 and < 1050, $"через {i * .45f} с слышно {hz} Гц");
        }
    }

    [Fact]
    public void PictureOfSound()
    {
        var look = AudioDevice.Look(Path.Combine(folder, "short.wav"), 50)!.Value;
        Assert.Equal((.1f, 48000, 1), (MathF.Round(look.Length, 3), look.Rate, look.Channels));
        Assert.All(look.Peaks, p => Assert.InRange(p, .4f, .5f));
        Assert.Null(AudioDevice.Look(Path.Combine(folder, "none.wav"), 50));
    }
}
