using System.Numerics;

namespace PG;

/// <summary>Эффекты мира. Мир о том, как они устроены, ничего не знает.</summary>
public interface IVfxControl
{
    void Play(string id);

    void Stop(string id);

    void Send(string id, string name);

    void Set(string id, string name, Vector4 value);
}

/// <summary>VFX Graph из кода: <c>Vfx.Set(Fire, "Power", 3)</c>. Fire — ObjectLink на объект с VisualEffect.</summary>
public static class Vfx
{
    private static IVfxControl? Control => World.Current?.Vfx;

    /// <summary>Запустить сначала.</summary>
    public static void Play(ObjectLink effect) => Control?.Play(effect.Id);

    /// <summary>Новых частиц больше не будет; те, что есть, долетят.</summary>
    public static void Stop(ObjectLink effect) => Control?.Stop(effect.Id);

    /// <summary>Событие графа: сработают источники, у которых в поле Event это имя.</summary>
    public static void Send(ObjectLink effect, string name) => Control?.Send(effect.Id, name);

    /// <summary>Поменять число графа: узел Float с этим именем.</summary>
    public static void Set(ObjectLink effect, string name, float value) => Control?.Set(effect.Id, name, new Vector4(value));

    /// <summary>Поменять вектор или цвет графа: узел Vector3 или Color с этим именем. Цвет — от 0 до 1.</summary>
    public static void Set(ObjectLink effect, string name, Vector3 value) => Control?.Set(effect.Id, name, new Vector4(value, 1));

    internal static void AddTo(GameCode code)
    {
        const string component = "VisualEffect";
        code.AddCall(component, "Play", "", static (e, _) => Play(new ObjectLink(e)));
        code.AddCall(component, "Stop", "", static (e, _) => Stop(new ObjectLink(e)));
        code.AddCall(component, "Send", "str", static (e, a) => Send(new ObjectLink(e), a.Text));
    }
}
