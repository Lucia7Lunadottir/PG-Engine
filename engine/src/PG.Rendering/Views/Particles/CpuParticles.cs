using PG.Emitters;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.Rendering.Views;

/// <summary>Источник частиц, который умеет показать себя.</summary>
public interface IParticles : IDisposable
{
    bool Over { get; }

    void Restart();

    /// <summary>Запустить сначала.</summary>
    void Play();

    /// <summary>Новых не рождать; те, что есть, долетят.</summary>
    void Stop();

    void Hide();

    void Step(in Matrix at, float delta);

    /// <summary>Лампы частиц: где, какого цвета с силой, докуда.</summary>
    void Lights(in Matrix at, List<(System.Numerics.Vector3 Place, System.Numerics.Vector3 Color, float Range)> into);
}

/// <summary>Частицы, которые считает процессор: ударяются о мир, оставляют следы, рождают другие.</summary>
public sealed class CpuParticles : IParticles
{
    private readonly ParticleRowsPart main;
    private readonly ParticleRowsPart? trails;
    private readonly Func<ParticleHit?> hit;
    private readonly Func<System.Numerics.Vector3> eye;
    private readonly bool sorted, hidden;

    /// <summary>hit — во что ударяются; null — пока не во что: игра стоит. eye — где камера.</summary>
    public CpuParticles(GraphicsDevice device, Scene scene, ParticleSettings look, ParticleStyle style, Mesh mesh, Material material, Func<ParticleHit?> hit, Func<System.Numerics.Vector3> eye)
    {
        (this.hit, this.eye, sorted, hidden) = (hit, eye, !look.Additive, look.Look == ParticleShape.None);
        Emitter = new Emitter(look);
        main = new ParticleRowsPart(device, scene, style, mesh, material);
        if (look.Trails)
            trails = new ParticleRowsPart(device, scene, ParticleStyle.Trail, ParticlePart.Square(device), ParticlePart.Paint(device, look.Additive, null, ParticleStyle.Trail));
    }

    public Emitter Emitter { get; }

    public bool Over => Emitter.Over;

    public void Restart() => Emitter.Restart();

    public void Play() => Emitter.Play();

    public void Stop() => Emitter.Stop();

    public void Hide()
    {
        main.Shown = false;
        if (trails is not null) trails.Shown = false;
    }

    public void Step(in Matrix at, float delta)
    {
        var place = at.ToNumerics();
        Emitter.Step(place, delta, hit());
        var (low, high) = Emitter.Write(main.Room(Emitter.Count), place);
        Vector3 a = new(low.X, low.Y, low.Z), b = new(high.X, high.Y, high.Z);
        if (sorted) main.Sort(eye());
        if (hidden) main.Shown = false;
        else main.Show(a, b);
        if (trails is null) return;
        Emitter.WriteTrails(trails.Room(Emitter.TrailCount), place);
        trails.Show(a - new Vector3(5), b + new Vector3(5));
    }

    public void Lights(in Matrix at, List<(System.Numerics.Vector3 Place, System.Numerics.Vector3 Color, float Range)> into) => Emitter.Lights(at.ToNumerics(), into);

    public void Dispose()
    {
        main.Dispose();
        trails?.Dispose();
    }
}
