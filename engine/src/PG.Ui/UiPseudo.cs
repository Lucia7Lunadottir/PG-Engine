namespace PG.Pages;

/// <summary>Украшения из CSS: .card:before и .card:after становятся настоящими детьми с именами before и after.</summary>
internal static class UiPseudo
{
    public static void Add(UiElement root, IReadOnlyList<CssRule> rules)
    {
        var wanted = rules.Where(r => r.Selector.Pseudo is not null).ToList();
        if (wanted.Count == 0) return;
        foreach (var e in root.Everyone().ToList())
            foreach (var kind in new[] { "before", "after" })
                if (wanted.Any(r => r.Selector.Pseudo == kind && r.Selector.FitsOwner(e))) Put(e, kind);
    }

    private static void Put(UiElement e, string kind)
    {
        if (e.Text.Length > 0)          // рядом с украшением текст — тоже часть
        {
            var words = new UiElement("span") { Text = e.Text, Source = e.TextSource };
            e.Text = "";
            e.Add(words);
        }
        e.Insert(kind == "before" ? 0 : e.Children.Count, new UiElement(kind));
    }
}
