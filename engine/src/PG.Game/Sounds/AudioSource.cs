using PG.Core;

namespace PG;

/// <summary>Как слабеет от Min до Max: Smooth — плавно, Linear — ровно, Realistic — как в жизни: сначала быстро, потом долго тихо.</summary>
public enum AudioRolloff { Smooth, Linear, Realistic }

/// <summary>Звук на объекте: костёр, шаги, голос. В своей системе: <c>ref AudioSource sound</c>, затем <c>sound.Play()</c>.</summary>
public struct AudioSource : IComponent
{
    /// <summary>Файл звука: wav, mp3, ogg, flac.</summary>
    public string Clip;

    /// <summary>Группа микшера: Effects, Music, Voice, UI.</summary>
    public string Group;

    public float Volume, Pitch;

    /// <summary>Каждый раз высота чуть другая: шаги не звучат как пулемёт. 0,1 — плюс-минус десятая.</summary>
    public float RandomPitch;

    public bool Loop, PlayOnStart;

    /// <summary>true — слышно, где он: слева, справа, вдали. false — одинаково везде.</summary>
    public bool Spatial;

    /// <summary>До Min — полная громкость, за Max — не слышно.</summary>
    public float MinDistance, MaxDistance;
    public AudioRolloff Rolloff;

    /// <summary>Насколько глуше за стеной: 0 — всё равно, 1 — сильно.</summary>
    public float Occlusion;

    /// <summary>Высота тона меняется, когда он проносится мимо.</summary>
    public float Doppler;

    /// <summary>Играет сейчас.</summary>
    public bool IsPlaying { get; private set; }

    /// <summary>Сколько секунд уже проиграно.</summary>
    public float Time { get; private set; }

    internal enum Ask { None, Play, Pause, Stop }

    internal Ask Wish;
    internal float SeekTo;
    internal bool Started;

    /// <summary>С начала.</summary>
    public void Play() => (Wish, SeekTo) = (Ask.Play, 0);

    public void Play(string clip)
    {
        Clip = clip;
        Play();
    }

    /// <summary>Замереть. Продолжит UnPause.</summary>
    public void Pause() => Wish = Ask.Pause;

    public void UnPause() => (Wish, SeekTo) = (Ask.Play, -1);

    public void Stop() => Wish = Ask.Stop;

    /// <summary>С этой секунды.</summary>
    public void PlayFrom(float seconds) => (Wish, SeekTo) = (Ask.Play, Math.Max(0, seconds));

    internal void Tell(bool playing, float time) => (IsPlaying, Time) = (playing, time);

    internal Ask Take()
    {
        var wish = Wish;
        Wish = Ask.None;
        return wish;
    }

    internal void Read(ComponentReader c)
    {
        Clip = c.Text("Clip", "");
        Group = c.Text("Group", "Effects");
        Volume = c.Float("Volume", 1);
        Pitch = c.Float("Pitch", 1);
        RandomPitch = c.Float("RandomPitch", 0);
        Loop = c.Bool("Loop", false);
        PlayOnStart = c.Bool("PlayOnStart", true);
        Spatial = c.Bool("Spatial", true);
        MinDistance = c.Float("MinDistance", 1);
        MaxDistance = c.Float("MaxDistance", 30);
        Rolloff = Enum.TryParse<AudioRolloff>(c.Text("Rolloff", ""), out var rolloff) ? rolloff : AudioRolloff.Smooth;
        Occlusion = c.Float("Occlusion", 0);
        Doppler = c.Float("Doppler", 0);
    }
}

/// <summary>Зона с музыкой: вошли в коробку — заиграла, плавно сменив прежнюю. Размер — Scale объекта.</summary>
public struct MusicZone : IComponent
{
    public string Clip;
    public float Volume, Fade;

    internal static MusicZone Read(ComponentReader c) => new() { Clip = c.Text("Clip", ""), Volume = c.Float("Volume", 1), Fade = c.Float("Fade", 2) };
}

/// <summary>Зона с эхом: пещера, зал, под водой. Размер — Scale объекта; Blend — на сколько метров снаружи она чувствуется.</summary>
public struct ReverbZone : IComponent
{
    public float Reverb, RoomSize, Lowpass, Blend;

    internal static ReverbZone Read(ComponentReader c) => new() { Reverb = c.Float("Reverb", .5f), RoomSize = c.Float("RoomSize", .7f), Lowpass = c.Float("Lowpass", 0), Blend = c.Float("Blend", 3) };
}
