using System.Collections.Concurrent;
using System.Numerics;
using Friflo.Engine.ECS;

namespace PG.Sounds;

/// <summary>Кто слушает. Position — место ушей: у героя, а не у камеры, иначе поворот камеры менял бы громкость. Right — право на экране. Self — тело, которое звук не загораживает.</summary>
public readonly record struct Listener(Vector3 Position, Vector3 Right, Entity Self = default);

/// <summary>Звук одного мира: источники на объектах, разовые звуки, музыка и зоны. Зовётся раз в кадр из главного потока.</summary>
public sealed unsafe partial class AudioPlayer : IAudio, IDisposable
{
    private const int MostShots = 64, MostKept = 128;

    private readonly World world;
    private readonly Func<string, string?> find;
    private readonly Func<string, Matrix4x4?> where;
    private readonly bool silent;
    private readonly ArchetypeQuery<AudioSource> sources;
    private readonly ConcurrentQueue<SoundOrder> asked = new();
    private readonly Dictionary<int, (Voice? Voice, string Clip, string Group, Entity Owner)> owned = [];
    private readonly List<(Voice Voice, string Group)> shots = [];
    private readonly Dictionary<string, Voice> kept = [];       // держат файл в памяти, сами не играют
    private readonly HashSet<string> missing = [];
    private readonly System.Random random = new();
    private readonly AudioZones zones;
    private readonly AudioWalls walls;
    private AudioDevice? device;
    private Mixer? mixer;
    private IReadOnlyList<MixGroup> groups = Mixer.Standard;
    private readonly ConcurrentDictionary<string, float> volumes = new();
    private Ears? ears;
    private bool held;

    private (string Clip, float Volume, float Fade)? music;
    private string playing = "";
    private Voice? song;
    private readonly List<Voice> leaving = [];

    /// <summary>find — полный путь файла проекта; where — место объекта в мире по его id.</summary>
    public AudioPlayer(World world, Func<string, string?> find, Func<string, Matrix4x4?> where, bool silent)
    {
        (this.world, this.find, this.where, this.silent) = (world, find, where, silent);
        sources = world.Store.Query<AudioSource>();
        zones = new AudioZones(world, where);
        walls = new AudioWalls(world);
    }

    /// <summary>Файла нет или он не читается.</summary>
    public event Action<string>? Missing;

    public Mixer? Mixer => mixer;
    public AudioDevice? Device => device;
    public int Playing => shots.Count + owned.Values.Count(o => o.Voice is { Playing: true }) + (song is null ? 0 : 1);

    public bool Paused { get; set; }

    public bool Muted { get; set; }

    public void Use(IReadOnlyList<MixGroup> list)
    {
        groups = list;
        mixer?.Use(list);
    }

    // --- просьбы: из любого потока -------------------------------------------------------------------
    public void Play(SoundOrder order) => asked.Enqueue(order);

    public void Music(string clip, float volume, float fade) => music = (clip, volume, fade);

    public void SetVolume(string group, float volume) => volumes[group] = volume;

    public float GetVolume(string group) => volumes.GetValueOrDefault(group, 1);

    // --- кадр ------------------------------------------------------------------------------------------
    /// <summary>run — игра идёт; на паузе редактора всё замирает.</summary>
    public void Step(Listener listener, float delta, bool run)
    {
        if (!Wake()) return;
        device!.Run(run);
        if (!run) return;
        Hold(Paused);
        var now = Hear(listener, delta);
        if (zones.Music(listener.Position) is { } zone && zone.Clip.Path != playing && music is null)
            music = (zone.Clip.Path, zone.Volume, zone.Fade);
        mixer!.Muted = Muted;
        mixer.Room = zones.Room(listener.Position);
        foreach (var (group, volume) in volumes) mixer.SetVolume(group, volume);
        Sources(now, delta);
        Shots(now, delta);
        TimedVoices(now, delta);
        Songs(now, delta);
        mixer.Step(delta);
        device.Advance(delta);
    }

    /// <summary>Колонки открываем, только когда есть что играть.</summary>
    private bool Wake()
    {
        if (device is not null) return true;
        if (asked.IsEmpty && music is null && sources.Count == 0 && !zones.Any && timed.IsEmpty) return false;
        device = new AudioDevice(silent);
        mixer = new Mixer();
        mixer.Use(groups);
        return true;
    }

    private const float Follow = .08f, Jump = 12;

    /// <summary>Уши едут за слушателем плавно; перескочил далеко (другая сцена, катсцена) — сразу там.</summary>
    private Ears Hear(Listener l, float delta)
    {
        if (ears is not { } before || Vector3.Distance(before.Position, l.Position) > Jump)
            ears = new Ears(l.Position, l.Right, default);
        else
        {
            var at = Vector3.Lerp(before.Position, l.Position, 1 - MathF.Exp(-delta / Follow));
            ears = new Ears(at, l.Right, delta > 0 ? (at - before.Position) / delta : default);
        }
        self = l.Self;
        return ears.Value;
    }

    private Entity self;

    private void Hold(bool on)
    {
        if (on == held) return;
        held = on;
        foreach (var o in owned.Values)
            if (o.Group != "UI") o.Voice?.Hold(on);
        foreach (var (voice, group) in shots)
            if (group != "UI") voice.Hold(on);
        song?.Hold(on);
    }

    private Voice? Open(string clip, string group)
    {
        if (clip.Length == 0) return null;
        if (find(clip) is { } path)
            try
            {
                if (Voice.Open_(path, mixer!.Number(group)) is { } made) return made;
            }
            catch (IOException)
            {
                // ниже скажем, что файла нет
            }
        if (missing.Add(clip)) Missing?.Invoke(clip);
        return null;
    }

    // --- источники на объектах ---------------------------------------------------------------------------
    private void Sources(Ears listener, float delta)
    {
        foreach (var entity in sources.Entities)
        {
            ref var s = ref entity.GetComponent<AudioSource>();
            var clip = s.Clip.Path;
            var group = string.IsNullOrEmpty(s.Group) ? Mixer.Usual : s.Group;
            bool known = owned.TryGetValue(entity.Id, out var o) && o.Owner == entity;
            if (!known || o.Clip != clip || o.Group != group)
            {
                bool again = known && o.Voice is { Playing: true };
                o.Voice?.Dispose();
                owned[entity.Id] = o = (Open(clip, group), clip, group, entity);
                if (again && s.Wish == AudioSource.Ask.None) s.Play();
            }
            if (!s.Started)
            {
                s.Started = true;
                if (s.PlayOnStart && s.Wish == AudioSource.Ask.None) s.Play();
            }
            if (o.Voice is null)
            {
                s.Take();
                s.Tell(false, 0);
                continue;
            }
            Obey(ref s, o.Voice);
            Place(entity, s, o.Voice, listener, delta);
            s.Tell(o.Voice.Playing, o.Voice.Time);
        }
        foreach (var (id, o) in owned)
        {
            if (!o.Owner.IsNull && o.Owner.Enabled && o.Owner.HasComponent<AudioSource>()) continue;
            if (!o.Owner.IsNull && o.Owner.HasComponent<AudioSource>()) o.Owner.GetComponent<AudioSource>().Started = false;        // включат — начнёт заново
            o.Voice?.Dispose();
            owned.Remove(id);
        }
    }

    private void Obey(ref AudioSource s, Voice voice)
    {
        switch (s.Take())
        {
            case AudioSource.Ask.Play:
                if (s.SeekTo >= 0)
                {
                    voice.Seek(s.SeekTo);
                    voice.Pitch = Math.Max(.01f, s.Pitch + s.RandomPitch * (random.NextSingle() * 2 - 1));
                }
                voice.Play();
                break;
            case AudioSource.Ask.Pause: voice.Pause(); break;
            case AudioSource.Ask.Stop: voice.Stop(); break;
        }
    }

    private void Place(Entity entity, in AudioSource s, Voice voice, Ears listener, float delta)
    {
        var at = where(world.IdOf(entity)) is { } m ? m.Translation : entity.HasComponent<Transform>() ? entity.GetComponent<Transform>().Position : default;
        voice.Velocity = delta > 0 && s.Doppler > 0 && voice.Position != default ? (at - voice.Position) / delta : default;
        (voice.Position, voice.Volume, voice.Loop, voice.Spatial, voice.Near, voice.Far, voice.Doppler) = (at, Math.Max(0, s.Volume), s.Loop, s.Spatial, s.MinDistance, s.MaxDistance, s.Doppler);
        voice.Rolloff = s.Rolloff;
        if (s.RandomPitch == 0) voice.Pitch = s.Pitch;
        if (s is { Spatial: true, Occlusion: > 0 } && voice.Playing)
            voice.Open = 1 - s.Occlusion * walls.Between(entity, at, listener.Position, self, delta);
        else voice.Open = 1;
        voice.Update(listener, delta);
    }

    // --- разовые звуки ------------------------------------------------------------------------------------
    private void Shots(Ears listener, float delta)
    {
        while (asked.TryDequeue(out var order)) Shoot(order, listener);
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var (voice, _) = shots[i];
            voice.Update(listener, delta);
            if (!voice.Ended) continue;
            voice.Dispose();
            shots.RemoveAt(i);
        }
    }

    private void Shoot(SoundOrder order, Ears listener)
    {
        float loud = order.Volume * (order.At is { } at ? Voice.Distance(Vector3.Distance(at, listener.Position), order.MinDistance, order.MaxDistance, AudioRolloff.Smooth) : 1);
        if (loud <= .0005f) return;                     // всё равно не слышно
        if (shots.Count >= MostShots)
        {
            // места нет: уступает самый тихий
            int weakest = 0;
            for (int i = 1; i < shots.Count; i++)
                if (shots[i].Voice.Loudness < shots[weakest].Voice.Loudness) weakest = i;
            if (shots[weakest].Voice.Loudness >= loud) return;
            shots[weakest].Voice.Dispose();
            shots.RemoveAt(weakest);
        }
        if (!kept.ContainsKey(order.Clip) && kept.Count < MostKept && Open(order.Clip, order.Group) is { } keeper)
            kept[order.Clip] = keeper;
        if (Open(order.Clip, order.Group) is not { } voice) return;
        (voice.Volume, voice.Pitch, voice.Spatial, voice.Position, voice.Near, voice.Far) = (order.Volume, order.Pitch, order.At is not null, order.At ?? default, order.MinDistance, order.MaxDistance);
        voice.Update(listener, 0);
        voice.Play();
        shots.Add((voice, order.Group));
    }

    // --- музыка -------------------------------------------------------------------------------------------
    private void Songs(Ears listener, float delta)
    {
        if (music is { } wish)
        {
            music = null;
            if (wish.Clip != playing)
            {
                if (song is not null)
                {
                    (song.FadeTo, song.FadeTime) = (0, wish.Fade);
                    leaving.Add(song);
                }
                playing = wish.Clip;
                song = Open(wish.Clip, "Music");
                if (song is not null)
                {
                    (song.Volume, song.Loop, song.Fade, song.FadeTo, song.FadeTime) = (wish.Volume, true, wish.Fade > 0 ? 0 : 1, 1, wish.Fade);
                    song.Update(listener, 0);
                    song.Play();
                }
            }
            else if (song is not null) song.Volume = wish.Volume;
        }
        song?.Update(listener, delta);
        for (int i = leaving.Count - 1; i >= 0; i--)
        {
            leaving[i].Update(listener, delta);
            if (leaving[i].Fade > 0) continue;
            leaving[i].Dispose();
            leaving.RemoveAt(i);
        }
    }

    public void Dispose()
    {
        device?.Dispose();          // вместе со всеми голосами
        device = null;
    }
}
