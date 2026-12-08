using System.Numerics;

namespace PG;

/// <summary>Частицы мира. Мир о том, как они устроены, ничего не знает.</summary>
public interface IParticleControl
{
    void Play(string id);

    void Stop(string id);

    void Emit(string id, int count, Vector3? at);
}

/// <summary>Частицы из кода: <c>Particles.Emit(Sparks, 20, hit.Point)</c>. Sparks — ObjectLink на объект с ParticleSystem.</summary>
public static class Particles
{
    /// <summary>Запустить сначала.</summary>
    public static void Play(ObjectLink system) => World.Current?.Particles?.Play(system.Id);

    /// <summary>Новых больше не будет; те, что есть, долетят.</summary>
    public static void Stop(ObjectLink system) => World.Current?.Particles?.Stop(system.Id);

    /// <summary>Выпустить столько прямо сейчас. at — в этом месте мира.</summary>
    public static void Emit(ObjectLink system, int count, Vector3? at = null) => World.Current?.Particles?.Emit(system.Id, count, at);

    internal static void AddTo(GameCode code)
    {
        const string component = "ParticleSystem";
        code.AddCall(component, "Play", "", static (e, _) => Play(new ObjectLink(e)));
        code.AddCall(component, "Stop", "", static (e, _) => Stop(new ObjectLink(e)));
        code.AddCall(component, "Emit", "int", static (e, a) => Emit(new ObjectLink(e), a.Int));
    }
}
