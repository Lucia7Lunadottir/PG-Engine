using System.Numerics;

namespace PG;

/// <summary>Проходимые места мира. Мир о том, как они посчитаны, ничего не знает.</summary>
public interface INavigation
{
    /// <summary>Карта готова. Считается в фоне, пока игра уже идёт.</summary>
    bool Ready { get; }

    Vector3? Nearest(Vector3 at, float reach);

    bool Path(Vector3 from, Vector3 to, List<Vector3> into);

    Vector3? Random(Vector3 center, float radius);

    Vector3? Blocked(Vector3 from, Vector3 to);
}

/// <summary>Навигация из кода. Звать можно из любой системы, в том числе многопоточной.</summary>
public static class Nav
{
    private static INavigation? Now => World.Current?.Navigation;

    public static bool Ready => Now?.Ready ?? false;

    /// <summary>Ближайшее проходимое место, как NavMesh.SamplePosition. null — рядом такого нет.</summary>
    public static Vector3? Nearest(Vector3 at, float reach = 2) => Now?.Nearest(at, reach);

    /// <summary>Путь по точкам. false — дойти нельзя; тогда в into путь до самого близкого места.</summary>
    public static bool Path(Vector3 from, Vector3 to, List<Vector3> into)
    {
        into.Clear();
        return Now?.Path(from, to, into) ?? false;
    }

    /// <summary>Случайное место, куда отсюда можно дойти: для прогулок.</summary>
    public static Vector3? Random(Vector3 center, float radius) => Now?.Random(center, radius);

    /// <summary>Можно ли пройти напрямик. null — можно, иначе где упрётся.</summary>
    public static Vector3? Blocked(Vector3 from, Vector3 to) => Now?.Blocked(from, to);
}
