using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Hierarchy;

/// <summary>Куда бросают перетаскиваемые объекты: на объект (внутрь него), выше или ниже его.</summary>
public enum DropPlace { Into, Above, Below }

/// <summary>
/// Список «Иерархии» — элемент PG UI: строки объектов с отступом по вложенности, стрелкой, значком и именем.
/// Сам сцену не трогает: говорит событиями, что сделал человек, а окно (<see cref="HierarchyWindow"/>) просит редактор.
/// <para>
/// Щелчок выделяет, когда кнопку отпустили (иначе перетаскивание в поле «Свойств» успело бы их переключить);
/// Ctrl — добавить или убрать, Shift — от прошлой до этой. Двойной щелчок — показать в сцене. F2 — переименовать.
/// Стрелки ходят по строкам, влево и вправо — свернуть и раскрыть. Потянули строку — перенос: на объект, выше или ниже.
/// </para>
/// </summary>
public sealed class HierarchyList : ScrollView, IDropPlace
{
    /// <summary>Высота строки.</summary>
    public const float RowHeight = 24;

    /// <summary>Отступ на каждый уровень вложенности.</summary>
    public const float Indent = 16;

    private const float DragStart = 5;          // на сколько точек надо сдвинуть мышь, чтобы щелчок стал перетаскиванием
    private const int DoubleClickMs = 400;

    private readonly HierarchyTree tree;
    private readonly Dictionary<string, VisualElement> elements = [];
    private readonly VisualElement dropLine = new();
    private List<ShownRow> shown = [];
    private HashSet<string> selected = [];
    private string anchor = "";                 // от какой строки считает Shift
    private string renaming = "";
    private string pointed = "";
    private Press? press;
    private long lastClick;
    private string lastClicked = "";

    /// <summary>Нажатие мыши: на какой строке, где, началось ли перетаскивание и ушло ли оно за край списка.</summary>
    private sealed class Press(string id, Vector2 at, bool ctrl, bool shift)
    {
        public readonly string Id = id;
        public readonly Vector2 At = at;
        public readonly bool Ctrl = ctrl;
        public readonly bool Shift = shift;
        public bool Dragging;
        public bool Left;
        public (string Target, DropPlace Place)? Drop;
    }

    public HierarchyList(HierarchyTree tree)
    {
        this.tree = tree;
        AddToClassList("hr-list");
        dropLine.AddToClassList("hr-drop-line");
        RegisterCallback<PointerDownEvent>(e => Down(e.position, e.ctrlKey, e.shiftKey));
        RegisterCallback<PointerMoveEvent>(e => { if (e.pressed) Move(e.position); });
        RegisterCallback<PointerUpEvent>(e => Up(e.position));
        RegisterCallback<ContextClickEvent>(e => Context(e.position));
        RegisterCallback<KeyDownEvent>(e => Key(e.key));
    }

    /// <summary>Человек выделил объекты (пусто — снял выделение).</summary>
    public event Action<IReadOnlyList<string>>? Selected;

    /// <summary>Щёлкнули по кости в ветке «Скелет»: чья она и её имя.</summary>
    public event Action<string, string>? BoneChosen;

    /// <summary>Двойной щелчок: показать объект в сцене.</summary>
    public event Action? FocusWanted;

    /// <summary>Переименовали: объект и новое имя.</summary>
    public event Action<string, string>? Renamed;

    /// <summary>Перетащили: кого, на какой объект (пусто — в корень сцены) и куда именно.</summary>
    public event Action<IReadOnlyList<string>, string, DropPlace>? Dropped;

    /// <summary>Бросили файлы из «Проекта» (префаб, модель): какие, на какой объект (пусто — в корень сцены) и куда именно.</summary>
    public event Action<IReadOnlyList<string>, string, DropPlace>? FilesDropped;

    /// <summary>Файлы, брошенные на список: как в Unity, префаб из «Проекта» можно поставить прямо в дерево.</summary>
    public bool Drop(Vector2 at, IReadOnlyList<string> files)
    {
        if (files.Count == 0) return false;
        var (target, place) = DropAt(at, []) ?? ("", DropPlace.Into);
        FilesDropped?.Invoke(files, target, place);
        return true;
    }

    /// <summary>Перетаскивание ушло за край списка: кого несут — в поле «Свойств», в «Проект».</summary>
    public event Action<IReadOnlyList<string>>? DraggedOut;

    /// <summary>Правая кнопка: объект под мышью (пусто — мимо строк) и где показать меню.</summary>
    public event Action<string, Vector2>? MenuWanted;

    /// <summary>Что выделено сейчас.</summary>
    public IReadOnlyCollection<string> Selection => selected;

    /// <summary>Какая строка сейчас переименовывается (пусто — никакая).</summary>
    public string Renaming => renaming;

    /// <summary>Строки, как они видны сейчас.</summary>
    public IReadOnlyList<ShownRow> ShownRows => shown;

    /// <summary>Показать выделение редактора и прокрутить к последнему выделенному.</summary>
    public void ShowSelection(IEnumerable<string> ids, bool reveal)
    {
        selected = [.. ids];
        if (selected.Count > 0 && !selected.Contains(anchor)) anchor = selected.Last();
        if (reveal)
            foreach (var id in selected) tree.Reveal(id);
        Redraw();
        if (reveal && selected.Count > 0 && elements.TryGetValue(selected.Last(), out var row)) row.ScrollIntoView();
    }

    /// <summary>Подсветить объект, не выделяя его (на него указали из «Свойств»); пусто — убрать подсветку.</summary>
    public void Point(string id)
    {
        pointed = id;
        if (id.Length > 0) tree.Reveal(id);
        Redraw();
        if (id.Length > 0 && elements.TryGetValue(id, out var row)) row.ScrollIntoView();
    }

    /// <summary>Перерисовать строки: дерево, выделение или поиск поменялись.</summary>
    public void Redraw()
    {
        shown = tree.Shown();
        Clear();
        elements.Clear();
        foreach (var one in shown)
        {
            var row = HierarchyRowView.Build(one, selected.Contains(one.Row.Id), one.Row.Id == pointed);
            if (one.Row.Id == renaming) HierarchyRowView.Edit(row, one.Row.Name, EndRename);
            elements[one.Row.Id] = row;
            Add(row);
        }
        Add(dropLine);
        dropLine.style.display = DisplayStyle.None;
    }

    // --- переименование ------------------------------------------------------------------------------

    /// <summary>Начать переименование: вместо имени — поле ввода. Enter или щелчок мимо — принять, Escape — оставить как было.</summary>
    public void Rename(string id)
    {
        if (tree.Find(id) is not { IsObject: true }) return;
        renaming = id;
        Redraw();
    }

    private void EndRename(string name, bool cancelled)
    {
        string id = renaming;
        renaming = "";
        string clean = name.Trim();
        bool changed = !cancelled && clean.Length > 0 && clean != tree.Find(id)?.Name;
        if (changed) Renamed?.Invoke(id, clean);
        Redraw();
    }

    // --- мышь ----------------------------------------------------------------------------------------

    /// <summary>Строка под точкой страницы и место мыши внутри неё; null — мимо строк.</summary>
    private (ShownRow Row, float X, float Y)? RowAt(Vector2 page)
    {
        float y = page.Y - layout.y + Node.Scroll;      // строки лежат в списке без учёта прокрутки
        int index = (int)MathF.Floor(y / RowHeight);
        if (y < 0 || index >= shown.Count) return null;
        return (shown[index], page.X - layout.x, y - index * RowHeight);
    }

    private void Down(Vector2 at, bool ctrl, bool shift)
    {
        if (renaming.Length > 0) return;                // щелчок мимо поля сам закончит переименование
        if (RowAt(at) is not { } hit)
        {
            press = null;
            Choose([]);                                 // по пустому месту — снять выделение
            return;
        }
        float arrow = hit.Row.Depth * Indent;
        if (hit.Row.HasChildren && hit.X >= arrow && hit.X < arrow + Indent)      // стрелка: свернуть или раскрыть
        {
            tree.Toggle(hit.Row.Row.Id);
            press = null;
            Redraw();
            return;
        }
        press = hit.Row.Row.SkeletonTitle ? null : new Press(hit.Row.Row.Id, at, ctrl, shift);
    }

    private void Move(Vector2 at)
    {
        if (press is not { } p || tree.Find(p.Id) is not { IsObject: true }) return;
        if (!p.Dragging && Vector2.Distance(at, p.At) < DragStart) return;
        p.Dragging = true;
        bool outside = at.X < layout.x || at.X > layout.xMax || at.Y < layout.y || at.Y > layout.yMax;
        if (outside && !p.Left)                         // унесли за край: дальше перетаскивание ведёт редактор (поля «Свойств», «Проект»)
        {
            p.Left = true;
            p.Drop = null;
            dropLine.style.display = DisplayStyle.None;
            DraggedOut?.Invoke(Carried(p));
            return;
        }
        if (outside) return;
        p.Left = false;
        p.Drop = DropAt(at, Carried(p));
        ShowDrop(p.Drop);
    }

    /// <summary>Кого несут: выделенные, а если тянут невыделенную строку — только её.</summary>
    private List<string> Carried(Press p) => selected.Contains(p.Id) ? [.. shown.Where(s => selected.Contains(s.Row.Id)).Select(s => s.Row.Id)] : [p.Id];

    /// <summary>Куда упадёт: верхняя четверть строки — выше неё, нижняя — ниже, середина — внутрь. В себя и в своих детей нельзя.</summary>
    private (string Target, DropPlace Place)? DropAt(Vector2 at, List<string> carried)
    {
        if (RowAt(at) is not { } hit) return ("", DropPlace.Into);         // под строками — в корень сцены
        if (!hit.Row.Row.IsObject) return null;
        string target = hit.Row.Row.Id;
        if (carried.Any(id => tree.Inside(target, id))) return null;
        var place = hit.Y < RowHeight * .25f ? DropPlace.Above : hit.Y > RowHeight * .75f ? DropPlace.Below : DropPlace.Into;
        return (target, place);
    }

    /// <summary>Показать, куда упадёт: строка-цель подсвечена (внутрь) или линия над ней и под ней.</summary>
    private void ShowDrop((string Target, DropPlace Place)? drop)
    {
        foreach (var row in elements.Values) row.RemoveFromClassList("hr-drop-into");
        dropLine.style.display = DisplayStyle.None;
        if (drop is not { Target.Length: > 0 } d || !elements.TryGetValue(d.Target, out var target)) return;
        if (d.Place == DropPlace.Into)
        {
            target.AddToClassList("hr-drop-into");
            return;
        }
        int index = shown.FindIndex(s => s.Row.Id == d.Target);
        dropLine.style.display = DisplayStyle.Flex;
        dropLine.style.top = (index + (d.Place == DropPlace.Below ? 1 : 0)) * RowHeight - 1;
        dropLine.style.left = shown[index].Depth * Indent + Indent;
    }

    private void Up(Vector2 at)
    {
        var p = press;
        press = null;
        if (p is null) return;
        if (p.Dragging)
        {
            ShowDrop(null);
            if (!p.Left && p.Drop is { } drop) Dropped?.Invoke(Carried(p), drop.Target, drop.Place);
            return;
        }
        if (RowAt(at) is not { } hit || hit.Row.Row.Id != p.Id) return;    // отпустили на другой строке — не щелчок
        Click(hit.Row.Row, p.Ctrl, p.Shift);
    }

    private void Click(HierarchyRow row, bool ctrl, bool shift)
    {
        if (row.Bone.Length > 0)
        {
            BoneChosen?.Invoke(row.Parent.Split('/')[0], row.Bone);
            return;
        }
        long now = Environment.TickCount64;
        bool twice = !ctrl && !shift && row.Id == lastClicked && now - lastClick <= DoubleClickMs;
        (lastClick, lastClicked) = (twice ? 0 : now, row.Id);
        if (shift && anchor.Length > 0) Choose(tree.Between(anchor, row.Id), keepAnchor: true);
        else if (ctrl) Choose(selected.Contains(row.Id) ? [.. selected.Where(id => id != row.Id)] : [.. selected, row.Id]);
        else Choose([row.Id]);
        if (twice) FocusWanted?.Invoke();
    }

    private void Choose(List<string> ids, bool keepAnchor = false)
    {
        selected = [.. ids];
        if (!keepAnchor) anchor = ids.Count > 0 ? ids[^1] : "";
        Redraw();
        Selected?.Invoke(ids);
    }

    private void Context(Vector2 at)
    {
        string id = RowAt(at) is { Row.Row.IsObject: true } hit ? hit.Row.Row.Id : "";
        if (id.Length > 0 && !selected.Contains(id)) Choose([id]);        // меню — для того, что под мышью
        MenuWanted?.Invoke(id, at);
    }

    // --- клавиши -------------------------------------------------------------------------------------

    private void Key(string key)
    {
        if (renaming.Length > 0) return;
        var objects = shown.Where(s => s.Row.IsObject).ToList();
        int at = objects.FindIndex(s => s.Row.Id == anchor);
        switch (key)
        {
            case "Up" when at > 0: Choose([objects[at - 1].Row.Id]); break;
            case "Down" when at >= 0 && at + 1 < objects.Count: Choose([objects[at + 1].Row.Id]); break;
            case "Down" when at < 0 && objects.Count > 0: Choose([objects[0].Row.Id]); break;
            case "Left" when at >= 0 && objects[at].HasChildren && objects[at].Open: Fold(objects[at].Row.Id, false); break;
            case "Right" when at >= 0 && objects[at].HasChildren && !objects[at].Open: Fold(objects[at].Row.Id, true); break;
            case "F2" when at >= 0: Rename(anchor); break;
        }
        if (at >= 0 && key is "Up" or "Down" && elements.TryGetValue(anchor, out var row)) row.ScrollIntoView();
    }

    private void Fold(string id, bool open)
    {
        tree.SetOpen(id, open);
        Redraw();
    }
}
