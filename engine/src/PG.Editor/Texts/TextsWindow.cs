using System.Numerics;
using System.Text.Json;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Texts;

/// <summary>
/// Окно «Языки» на C#: таблицы переводов игры. Сверху — выбор таблицы, «Новая таблица», поиск, фильтр, «＋ Ключ»,
/// «＋ Язык» и язык, на котором редактор показывает игру; ниже таблица (<see cref="TextsTable"/>) и справа выбранный
/// ключ на всех языках (<see cref="TextsRowEditor"/>); внизу — сколько ключей и сколько не переведено.
/// <para>
/// Таблицы лежат в документе редактора: окно спрашивает их командой texts_state, а правки просит командами texts_… —
/// поэтому Ctrl+Z их отменяет. Поиск и фильтр окно делает само.
/// </para>
/// </summary>
public sealed class TextsWindow : EditorWindow
{
    private readonly TextsTable table = new();
    private readonly TextsRowEditor side = new();
    private readonly TextField search = new();
    private readonly TextField asked = new();
    private readonly Label status = new();
    private DropdownField tables = null!;
    private DropdownField filter = null!;
    private DropdownField preview = null!;
    private Button addKey = null!;
    private Button addLanguage = null!;
    private TextsState state = TextsState.Empty;
    private TextsFilter shownFilter = TextsFilter.All;
    private PopupMenu? menu;
    private string shape = "";
    private string wanted = "";
    private int revealed;

    public TextsTable Table => table;

    public TextsRowEditor Side => side;

    public TextsState State => state;

    /// <summary>Меню строки или языка, которое сейчас показано (или показывалось последним).</summary>
    public PopupMenu? Menu => menu;

    private static readonly string[] FilterNames = ["texts.all", "texts.missing", "texts.repeated"];

    private static JsonElement Call(string name, Dictionary<string, object?>? with = null) => ExtensionHost.Current.Bridge.Call(name, with);

    public override void CreateGUI()
    {
        titleContent = "Languages";
        EditorWords.Load(["texts.key", "texts.search", "texts.preview", "texts.preview_tip", "texts.new_table", "texts.table_name", "texts.new_key",
            "texts.key_name", "texts.new_language", "texts.language_name", "texts.remove_key", "texts.remove_language", "texts.status", "texts.none", .. FilterNames]);
        var root = rootVisualElement;
        root.AddToClassList("tx-window");
        root.Add(Bar());
        var body = new Row();
        body.AddToClassList("tx-body");
        body.style.alignItems = Align.Stretch;
        body.Add(table);
        body.Add(side);
        root.Add(body);
        status.AddToClassList("tx-status");
        root.Add(status);
        table.Picked += row => Do("texts_pick", new() { ["row"] = row });
        table.Edited += (row, column, value) => Do("texts_put", new() { ["row"] = row, ["column"] = column, ["value"] = value });
        table.RowMenu += (rows, at) => ShowMenu(RowMenu(rows), at);
        table.LanguageMenu += (name, at) => ShowMenu(LanguageMenu(name), at);
        side.Edited += Typed;
        Load();
    }

    public override void OnHierarchyChange() => Load();

    /// <summary>Полоска сверху.</summary>
    private VisualElement Bar()
    {
        var bar = new Row();
        bar.AddToClassList("tx-bar");
        tables = new DropdownField(null, [""], 0) { formatListItemCallback = file => state.Tables.FirstOrDefault(t => t.File == file).Title ?? file };
        tables.AddToClassList("tx-tables");
        tables.RegisterValueChangedCallback(e => Do("texts_open", new() { ["file"] = e.newValue }));
        search.placeholder = EditorWords.Of("texts.search");
        search.AddToClassList("tx-search");
        search.RegisterValueChangedCallback(_ => Refilter());
        filter = new DropdownField(null, [.. FilterNames], 0) { formatListItemCallback = name => EditorWords.Of(name) };
        filter.RegisterValueChangedCallback(e =>
        {
            shownFilter = (TextsFilter)Math.Max(0, Array.IndexOf(FilterNames, e.newValue));
            Refilter();
        });
        preview = new DropdownField(null, [""], 0)
        {
            formatListItemCallback = name => name.Length == 0 ? EditorWords.Of("texts.preview") : name,
            tooltip = EditorWords.Of("texts.preview_tip"),
        };
        preview.RegisterValueChangedCallback(e => Do("texts_preview", new() { ["language"] = e.newValue }));
        addKey = new Button(() => Ask("texts.key_name", "texts_new_key")) { text = EditorWords.Of("texts.new_key") };
        addLanguage = new Button(() => Ask("texts.language_name", "texts_new_language")) { text = EditorWords.Of("texts.new_language") };
        asked.AddToClassList("tx-asked");
        asked.style.display = DisplayStyle.None;
        asked.RegisterCallback<FocusOutEvent>(e => Answered(!e.cancelled));
        bar.Add(tables);
        bar.Add(new Button(() => Ask("texts.table_name", "texts_new_table")) { text = EditorWords.Of("texts.new_table") });
        bar.Add(search);
        bar.Add(filter);
        bar.Add(addKey);
        bar.Add(addLanguage);
        bar.Add(asked);
        bar.Add(preview);
        return bar;
    }

    // --- имя новой таблицы, ключа, языка --------------------------------------------------------------

    /// <summary>Спросить имя в поле на полоске: hint — серая подсказка, command — что сделать с именем. Enter — да, Escape — нет.</summary>
    private void Ask(string hint, string command)
    {
        wanted = command;
        asked.placeholder = EditorWords.Of(hint);
        asked.SetValueWithoutNotify("");
        asked.style.display = DisplayStyle.Flex;
        asked.Focus();
    }

    private void Answered(bool accept)
    {
        string name = asked.value.Trim();
        asked.style.display = DisplayStyle.None;
        if (accept && name.Length > 0 && wanted.Length > 0) Do(wanted, new() { ["name"] = name });
    }

    // --- что показывать -------------------------------------------------------------------------------

    private void Load()
    {
        JsonElement answer;
        try
        {
            answer = Call("texts_state");
        }
        catch (EditorException)
        {
            return;
        }
        string raw = answer.GetRawText();
        if (raw == shape) return;
        shape = raw;
        state = TextsState.Read(answer);
        tables.choices = state.Tables.Count > 0 ? [.. state.Tables.Select(t => t.File)] : [""];
        tables.SetValueWithoutNotify(state.File);
        preview.choices = [.. state.Preview];
        preview.SetValueWithoutNotify(state.Language);
        addKey.SetEnabled(state.Tables.Count > 0);
        addLanguage.SetEnabled(state.Tables.Count > 0);
        if (state.Revealed != revealed)                 // ключ просили показать: поиск и фильтр могли его прятать
        {
            revealed = state.Revealed;
            search.SetValueWithoutNotify("");
            shownFilter = TextsFilter.All;
            filter.SetValueWithoutNotify(FilterNames[0]);
            Refilter();
            table.Reveal(state.Row);
            return;
        }
        Refilter();
    }

    /// <summary>Показать строки, которые подходят под фильтр и поиск; справа — выбранную; внизу — счёт.</summary>
    private void Refilter()
    {
        table.Show(state, TextsRows.Shown(state, shownFilter, search.value));
        side.Show(state.Languages, state.Row >= 0 && state.Row < state.Rows.Count ? state.Rows[state.Row] : null);
        status.text = state.Tables.Count > 0 ? EditorWords.Format("texts.status", state.Rows.Count, state.Missing) : EditorWords.Of("texts.none");
    }

    // --- правки ---------------------------------------------------------------------------------------

    private void Do(string name, Dictionary<string, object?> with)
    {
        try
        {
            Call(name, with);
        }
        catch (EditorException)
        {
        }
        Load();
    }

    /// <summary>
    /// В поле справа печатают: каждая буква — правка, но одна отмена на всё поле (merge). Таблицу целиком на каждую букву
    /// не перечитываем: редактор сам скажет, что она поменялась.
    /// </summary>
    private void Typed(int column, string value)
    {
        int row = state.Row;
        if (row < 0 || row >= state.Rows.Count) return;
        try
        {
            Call("texts_put", new() { ["row"] = row, ["column"] = column, ["value"] = value, ["merge"] = $"text{row}.{column}" });
        }
        catch (EditorException)
        {
        }
    }

    private PopupMenu RowMenu(IReadOnlyList<int> rows)
    {
        var built = new PopupMenu();
        built.Add(EditorWords.Of("texts.remove_key"), () => Do("texts_remove", new() { ["rows"] = rows }));
        return built;
    }

    private PopupMenu LanguageMenu(string name)
    {
        var built = new PopupMenu();
        built.Add($"{EditorWords.Of("texts.remove_language")} {name}", () => Do("texts_remove_language", new() { ["name"] = name }));
        return built;
    }

    private void ShowMenu(PopupMenu built, Vector2 at)
    {
        menu?.Close();
        menu = built;
        built.Show(rootVisualElement, at);
    }
}
