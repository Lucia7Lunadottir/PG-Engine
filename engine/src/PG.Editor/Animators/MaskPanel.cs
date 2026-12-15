using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>
/// Какие кости двигает слой — без окна, одни правила. Галочка кости ставится и всем, кто на ней висит. Кости из маски,
/// которых у этой модели нет («чужие»), не теряются: маску могли сделать для другой модели.
/// </summary>
public sealed class BoneMask
{
    private readonly List<(string Bone, string Parent)> bones;
    private readonly HashSet<string> ticked;
    private readonly List<string> foreign;

    /// <param name="bones">Кости модели: (кость, родитель); родитель — раньше ребёнка.</param>
    /// <param name="mask">Кости, которые слой двигает; null — все.</param>
    public BoneMask(IReadOnlyList<(string Bone, string Parent)> bones, IReadOnlyList<string>? mask)
    {
        this.bones = [.. bones];
        All = mask is null;
        var known = bones.Select(b => b.Bone).ToHashSet();
        ticked = mask is null ? known : [.. mask.Where(known.Contains)];
        foreign = mask is null ? [] : [.. mask.Where(b => !known.Contains(b))];
    }

    /// <summary>«Все кости, которые есть в его анимациях»: маски нет.</summary>
    public bool All { get; set; }

    public IReadOnlyList<(string Bone, string Parent)> Bones => bones;

    public bool Ticked(string bone) => ticked.Contains(bone);

    /// <summary>На сколько кость вложена: у корня — 0.</summary>
    public int Depth(string bone)
    {
        var parents = bones.ToDictionary(b => b.Bone, b => b.Parent);
        int depth = 0;
        while (parents.TryGetValue(bone, out string? above) && parents.ContainsKey(above) && depth < 64)
        {
            bone = above;
            depth++;
        }
        return depth;
    }

    /// <summary>Поставить или снять галочку кости и всех, кто на ней висит.</summary>
    public void Tick(string bone, bool on)
    {
        var line = new HashSet<string> { bone };
        foreach (var (child, parent) in bones)       // родитель раньше ребёнка: хватает одного прохода
            if (line.Contains(parent)) line.Add(child);
        if (on) ticked.UnionWith(line);
        else ticked.ExceptWith(line);
    }

    /// <summary>Что записать слою: список костей по алфавиту или null — двигает все.</summary>
    public List<string>? Result() => All ? null : [.. foreign.Concat(ticked).Order(StringComparer.Ordinal)];
}

/// <summary>
/// Окошко «Какие кости двигает слой» поверх окна «Аниматор»: галочка «все кости», дерево костей с галочками, OK и «Отмена».
/// </summary>
public sealed class MaskPanel : VisualElement
{
    private readonly VisualElement tree = new();
    private readonly Dictionary<string, Toggle> boxes = [];
    private BoneMask mask = new([], null);
    private Action<List<string>?> accepted = _ => { };

    public MaskPanel()
    {
        AddToClassList("pg-menu-back");
        AddToClassList("sm-mask-back");
        style.display = DisplayStyle.None;
    }

    public bool Shown => style.display != DisplayStyle.None;

    public Toggle Every { get; private set; } = new();

    public IReadOnlyDictionary<string, Toggle> Boxes => boxes;

    /// <summary>Показать окошко. accepted — нажали OK: новая маска (null — все кости).</summary>
    public void Open(BoneMask shown, Action<List<string>?> onAccepted)
    {
        (mask, accepted) = (shown, onAccepted);
        Clear();
        boxes.Clear();
        tree.Clear();
        var panel = new VisualElement();
        panel.AddToClassList("sm-mask");
        panel.Add(Head());
        string hint = mask.Bones.Count > 0 ? "animator.mask_hint" : "animator.mask_no_model";
        panel.Add(new HelpBox(EditorWords.Of(hint), HelpBoxMessageType.Info));
        foreach (var (bone, _) in mask.Bones) tree.Add(BoneRow(bone));
        var scroll = new ScrollView();
        scroll.AddToClassList("sm-mask-tree");
        scroll.Add(tree);
        panel.Add(scroll);
        panel.Add(Buttons());
        Add(panel);
        tree.SetEnabled(!mask.All);
        style.display = DisplayStyle.Flex;
    }

    private VisualElement Head()
    {
        var head = new VisualElement();
        var title = new Label(EditorWords.Of("animator.mask"));
        title.AddToClassList("sm-title");
        Every = new Toggle(EditorWords.Of("animator.mask_all")) { value = mask.All };
        Every.RegisterValueChangedCallback(e =>
        {
            mask.All = e.newValue;
            tree.SetEnabled(!e.newValue);
        });
        head.Add(title);
        head.Add(Every);
        return head;
    }

    private Row BoneRow(string bone)
    {
        var row = new Row();
        row.style.paddingLeft = 16 * mask.Depth(bone);
        var box = new Toggle(bone) { value = mask.Ticked(bone) };
        box.RegisterValueChangedCallback(e =>
        {
            mask.Tick(bone, e.newValue);
            foreach (var (name, other) in boxes) other.SetValueWithoutNotify(mask.Ticked(name));
        });
        boxes[bone] = box;
        row.Add(box);
        return row;
    }

    private Row Buttons()
    {
        var row = new Row();
        row.AddToClassList("sm-mask-buttons");
        row.Add(new Button(() =>
        {
            Close();
            accepted(mask.Result());
        }) { text = "OK" });
        row.Add(new Button(Close) { text = EditorWords.Of("save.cancel") });
        return row;
    }

    public void Close() => style.display = DisplayStyle.None;
}
