# Расширения редактора на C#

Как папка `Editor` в Unity. Свои окна, пункты меню и кнопки в «Свойствах». Python не нужен.

Всё событийное, как UI Toolkit: окно строится **один раз**, дальше живёт событиями.

**Элементы — те же, что в игре** (`PG.UIElements`, как `UnityEngine.UIElements`; подключены сами). Раскладывает и рисует их тот же
движок интерфейса, что и игру: стили, классы и USS работают одинаково. Редактор только показывает готовую картинку
и отдаёт ей мышь и клавиши. Цвета берутся из темы редактора (переменные `--text`, `--accent`, `--field`… — `PG.Editor/EditorStyle.cs`).

## Первое окно

1. **Вид → Новое расширение на C#.** Появится `Editor/MyWindow.cs` с примером.
2. **Ctrl+B.** Наверху появится меню «Мои».

```csharp
public class Planter : EditorWindow
{
    [MenuItem("Мои/Посадить лес", "Ctrl+Alt+P")]
    static void Open() => GetWindow<Planter>("Лес");

    public override void CreateGUI()
    {
        var count = new SliderInt("Деревьев", 1, 100) { value = 10 };
        var plant = new Button { text = "Посадить" };

        plant.clicked += () =>
        {
            for (int i = 0; i < count.value; i++)
                Scene.Create("tree", $"Дерево {i}", new Vector3(i * 2, 0, 0));
        };

        rootVisualElement.Add(count);
        rootVisualElement.Add(plant);
    }
}
```

Всё, что сделала одна кнопка, отменяется **одним** Ctrl+Z.

## Кнопка в «Свойствах»

```csharp
[CustomEditor("Light")]
public class LightTools : ComponentEditor
{
    public override VisualElement CreateInspectorGUI()
    {
        var power = new Slider("Сила", 0, 50);
        power.BindProperty(target, "Light", "Intensity");   // связано с полем в обе стороны
        return power;
    }
}
```

## Элементы

| Элемент | Что это |
|---|---|
| `Label`, `HelpBox`, `Separator`, `ProgressBar`, `Image` | надпись, подсказка, черта, полоска, картинка |
| `Button` | `button.clicked += …` |
| `Toggle`, `TextField`, `IntegerField`, `FloatField` | галочка, текст, числа |
| `Slider`, `SliderInt` | ползунки |
| `Vector3Field`, `ColorField` | вектор, цвет |
| `DropdownField`, `EnumField<T>` | выпадающие списки |
| `ObjectField`, `AssetField` | объект сцены, файл проекта |
| `VisualElement`, `Row`, `Foldout`, `ScrollView` | столбик, ряд, сворачиваемый раздел, прокрутка |

У каждого поля: `value`, `SetValueWithoutNotify`, `RegisterValueChangedCallback(e => … e.newValue)`, `BindProperty`.
`Bind(FieldSlot)` — то же для любой «ячейки»: откуда читать и куда писать (так «Свойства» связывают поля строк списка).

У каждого элемента — всё из `UI.md` («UI Toolkit в C#»): `Add`, `Q<T>("имя")`, `AddToClassList`, `RegisterCallback<ClickEvent>`, `SetEnabled`,
`tooltip` и `style` (`width`, `flexDirection`, `backgroundColor`, `unityFontStyleAndWeight`, …; любое другое CSS — `style.Set(…)`).
`ObjectField`, `AssetField`, `Separator`, `Row`, `BindProperty` — только в редакторе (`PG.Editor`).

## События

| Событие | Когда |
|---|---|
| `Selection.selectionChanged += …` | выделили другое |
| `Scene.changed += …` | в сцене что-то изменилось |
| `OnSelectionChange`, `OnHierarchyChange`, `OnDestroy` | то же внутри своего окна; окно закрыли |

## Сцена

```csharp
foreach (var lamp in Scene.With("Light")) lamp.Set("Light", "Intensity", 2f);

var hero = Selection.Active;
hero.Position += new Vector3(0, 1, 0);
hero.AddComponent("RigidBody");

if (EditorDialog.Ask("Удалить все сферы?"))
    foreach (var o in Scene.All.Where(o => o.Name == "Sphere")) o.Delete();
```

`Scene`: `All`, `With`, `Find`, `Create`, `Presets`, `Save`. `Project`: `Folder`, `Files("png")`. `Console.WriteLine` пишет в «Консоль».

## Если сломалось

- **Ошибка в коде** — «Консоль»: файл и строка, двойной щелчок открывает.
- **Бесконечный цикл** — редактор работает дальше и через 10 секунд предупредит. **Вид → Перезапустить расширения.**
- Расширения живут в отдельном процессе: уронить сам редактор они не могут.

Чужой проект при открытии ничего не запускает: расширения оживают только после твоего Ctrl+B.

## Чего пока нет

- `Update` каждый кадр и рисование в окне сцены.
- Компонентов твоей игры как типов: к полям обращаются по имени, `"Chaser", "Speed"`.
- Загрузить UXML в окно расширения из кода (в игре UXML уже читается). Есть свой простой `.pgpanel` (`PANELS.md`).
- После пересборки окна закрываются.
