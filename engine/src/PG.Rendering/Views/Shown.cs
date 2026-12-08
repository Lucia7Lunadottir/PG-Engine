using Stride.Engine;

namespace PG.Rendering.Views;

public static class Shown
{
    /// <summary>Объект включён: сам он или кто-то из его родителей стоит в сцене.</summary>
    public static bool InScene(this Entity entity)
    {
        for (var e = entity; e is not null; e = e.Transform.Parent?.Entity)
            if (e.Scene is not null) return true;
        return false;
    }
}
