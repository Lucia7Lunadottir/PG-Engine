using PG.UIElements;

namespace PG.Editor;

/// <summary>Своё окно редактора, как EditorWindow с UI Toolkit.</summary>
public abstract class EditorWindow
{
    /// <summary>Сюда складывают элементы окна.</summary>
    public VisualElement rootVisualElement { get; } = new();

    /// <summary>Имя вида этого окна у редактора ("builtin:inspector", "builtin:inspector#2"): окон одного типа бывает несколько.</summary>
    internal string ViewName { get; set; } = "";

    /// <summary>Заголовок окна.</summary>
    public string titleContent { get; set; } = "";

    /// <summary>Построить окно. Вызывается один раз; дальше окно живёт событиями.</summary>
    public abstract void CreateGUI();

    /// <summary>В редакторе выделили другое.</summary>
    public virtual void OnSelectionChange() { }

    /// <summary>В сцене что-то изменилось.</summary>
    public virtual void OnHierarchyChange() { }

    /// <summary>
    /// Такт окна: около тридцати раз в секунду, пока окно само что-то играет (см. <see cref="KeepUpdating"/>),
    /// и ещё недолго после каждого действия мыши и клавиш.
    /// </summary>
    public virtual void Update() { }

    /// <summary>Просить такты без остановки (true) — окно что-то играет, как Timeline; false — снова только после действий.</summary>
    protected void KeepUpdating(bool on) => ExtensionHost.Current.Bridge.Send(new { type = "animate", view = ViewName, on });

    /// <summary>Окно закрыли.</summary>
    public virtual void OnDestroy() { }

    /// <summary>Открыть окно; второй раз — показать уже открытое.</summary>
    public static T GetWindow<T>(string title = "") where T : EditorWindow, new() => (T)ExtensionHost.Current.ShowWindow(typeof(T), title);

    public void Close() => ExtensionHost.Current.CloseWindow(GetType());
}

/// <summary>Дополнение к компоненту в «Свойствах»: под его полями.</summary>
public abstract class ComponentEditor
{
    /// <summary>Объект, который показан в «Свойствах».</summary>
    public SceneObject target { get; internal set; } = new("");

    /// <summary>Построить дополнение. Вызывается один раз, когда объект показали.</summary>
    public abstract VisualElement CreateInspectorGUI();

    public virtual void OnHierarchyChange() { }
}
