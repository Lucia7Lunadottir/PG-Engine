using System.Numerics;
using PG.Emitters;
using PG.Rendering;
using PG.Rendering.Views;

namespace PG.EditorHost;

/// <summary>Частицы идущей игры: слушаются кода и ударяются о мир.</summary>
public sealed class PlayParticles : IParticleControl
{
    private readonly World world;
    private readonly SceneView view;

    /// <summary>inGame = false — режим редактирования: системы, которым не велено начинать сами, всё равно видны.</summary>
    public PlayParticles(World world, SceneView view, ParticleView particles, bool inGame = true)
    {
        (this.world, this.view) = (world, view);
        world.Particles = this;
        particles.InGame = inGame;
        particles.Hit = Hit;
    }

    private (Vector3, Vector3)? Hit(Vector3 from, Vector3 way) => world.Physics?.Sweep(default, from, way, 0) is { } hit && hit.Normal != Vector3.Zero ? (hit.Point, hit.Normal) : null;

    private Emitter? Of(string id) => ParticleView.EmitterOf(view.Find(id));

    public void Play(string id)
    {
        if (Of(id) is { } emitter) emitter.Play();
        else if (view.Find(id) is { } entity) ParticleView.Restart(entity);
    }

    public void Stop(string id) => Of(id)?.Stop();

    public void Emit(string id, int count, Vector3? at)
    {
        if (Of(id) is not { } emitter) return;
        if (at is { } place) emitter.Emit(Math.Clamp(count, 0, ParticleSettings.Most), place);
        else emitter.Emit(Math.Clamp(count, 0, ParticleSettings.Most));
    }
}
