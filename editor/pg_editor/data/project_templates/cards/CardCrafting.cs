using System.Collections.Generic;
using System.Numerics;
using PG;

/// <summary>
/// Крафт в обе стороны. Рецепт — поле Parts у карты-итога: «Дом» = Window, Door, Walls, Furniture.
/// Разобрать (Split): карта уходит, её части ложатся рядом. Собрать: в стопке есть все части рецепта из
/// CardTableRules.Recipes — они уходят, на их месте появляется итог. Части сравниваются по Kind (имя файла префаба части).
/// </summary>
public static class CardCrafting
{
    private const float Spacing = 1.6f;
    private static readonly Dictionary<string, string[]> recipes = new();      // префаб итога → Kind частей

    public static void Forget() => recipes.Clear();

    /// <summary>Разобрать карту на её Parts. Частей нет — ничего не случится.</summary>
    public static void Split(CardState card)
    {
        var data = card.Data;
        var parts = data.Parts ?? [];
        if (parts.Length == 0)
            return;
        var origin = card.Position;
        float y = card.Place == CardPlace.Table ? card.Rest.Y : MathF.Max(origin.Y, 1.2f);     // из руки — на стол
        for (int index = 0; index < parts.Length; index++)
        {
            float x = card.Rest.X + (index - (parts.Length - 1) / 2f) * Spacing;
            if (card.Place != CardPlace.Table)
                x = (index - (parts.Length - 1) / 2f) * Spacing;
            CardTable.Place(parts[index], origin, new Vector3(System.Math.Clamp(x, -7.5f, 7.5f), y, 0));
        }
        data.OnSplit.Invoke();
        CardTable.Leave(card);
        card.Link.Destroy();
    }

    /// <summary>Есть ли в стопке все части какого-нибудь рецепта — собрать.</summary>
    public static void TryCraft(int pile, in CardTableRules rules)
    {
        var inPile = new List<CardState>();
        foreach (var card in CardTable.All)
            if (card.Pile == pile)
                inPile.Add(card);
        foreach (var recipe in rules.Recipes ?? [])
            if (Take(PartsOf(recipe), inPile) is { } used)
            {
                var place = used[0].Rest;
                foreach (var part in used)
                {
                    CardTable.Leave(part);
                    part.Link.Destroy();
                }
                var made = CardTable.Place(recipe, place, place);
                rules.OnCrafted.Invoke(made);
                return;
            }
    }

    /// <summary>Kind частей рецепта: имена файлов префабов из Parts итога (файл читается раз за игру).</summary>
    private static string[] PartsOf(PrefabLink recipe)
    {
        if (recipes.TryGetValue(recipe.Path, out var known))
            return known;
        var parts = recipe.Prefabs("Card", "Parts");
        known = new string[parts.Length];
        for (int index = 0; index < parts.Length; index++)
            known[index] = parts[index].Name;
        return recipes[recipe.Path] = known;
    }

    /// <summary>Карты стопки на каждую часть рецепта; не хватает хоть одной — null.</summary>
    private static List<CardState>? Take(string[] needed, List<CardState> pile)
    {
        if (needed.Length == 0)
            return null;
        var free = new List<CardState>(pile);
        var used = new List<CardState>();
        foreach (var kind in needed)
        {
            int index = free.FindIndex(card => card.Kind == kind);
            if (index < 0)
                return null;
            used.Add(free[index]);
            free.RemoveAt(index);
        }
        return used;
    }
}
