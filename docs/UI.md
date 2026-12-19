# Интерфейс игры

Три способа, можно вместе. Внутри это один и тот же интерфейс: страницы, холсты и элементы UI Toolkit — узлы одного дерева.

## 0. Готовое меню за один щелчок

**＋ → Интерфейс → Главное меню** или **Меню паузы**. Появляются объекты в сцене и файлы в папке проекта `Interface`:

| Файл | Что это |
|---|---|
| `Главное меню.html` | «Играть», «Настройки», «Выход» |
| `Пауза.html` | «Продолжить», «Настройки», «В главное меню», «Выход» |
| `Настройки.html` | вкладки «Графика», «Качество», «Звук», «Язык» |
| `Меню.css` | общий вид: цвета — в `:root` в начале файла |
| `Interface.csv` | слова на 13 языках, ключи `interface.…`; правятся в окне «Языки» |

Что делает каждая кнопка, видно у объекта `… – Страница` в «Свойствах», поле **Events** компонента UI Document. Кода нет.

- **Играть** открывает первую сцену проекта, в имени которой нет «menu»/«меню». **В главное меню** — первую, в имени
  которой есть. Не та — выбери другую сцену в Events.
- **Пауза**: Esc или Start на геймпаде. Время игры стоит, курсор свободен. Esc в настройках закрывает только настройки,
  следующий Esc — паузу. Делает это компонент **PauseMenu** на объекте «Меню паузы», подробнее — ниже, «Пауза».
- Второй раз шаблон файлы не перезаписывает: твои правки в `Interface` остаются.
- Название игры — в `Главное меню.html`, строка `<h1 …>`, и в `Interface.csv`, ключ `interface.title`.

Код шаблона: `editor/pg_editor/core/ui_templates.py`. Проверка: `editor/tests/test_ui_templates.py`.

## 1. Холст, как UGUI

**Создать → Интерфейс** (или «＋ Добавить» на вкладке «Интерфейс»). Canvas появится сам. Элементы — обычные объекты:
в «Иерархии», с «Свойствами», префабами и Ctrl+Z.

| Мышь и клавиши | Что будет |
|---|---|
| Тянуть уголок | размер; **Shift** — с теми же пропорциями |
| Тянуть элемент | прилипает к краям соседей; **Ctrl** — не прилипать |
| Квадратик якорей в «Свойствах» | за какой край держится, элемент не прыгает; **Alt** — сразу встать туда |
| Бросить картинку из «Проекта» | новый Image её размера |

- Раскладка: `HorizontalLayoutGroup`, `VerticalLayoutGroup`, `GridLayoutGroup`, `ContentSizeFitter`, `LayoutElement`.
- Рамка, у которой углы не тянутся: у Image `Type` = **Sliced**. Полоса здоровья: **Filled** и `Fill Amount`.
- `CanvasGroup`: прозрачность и блокировка сразу для всех детей.

### Кнопка (Button), как Selectable в Unity

| Состояние | Когда | Что задать |
|---|---|---|
| Hover | навели мышью | `HoverColor`, `HoverSprite`, `HoverScale`, `HoverSound` |
| Selected | выбрана геймпадом или стрелками | `SelectedColor`, `SelectedSprite`, `SelectedScale` |
| Pressed | нажата | `PressedColor`, `PressedSprite`, `ClickSound` |
| Disabled | `Interactable` выключен | `DisabledColor`, `DisabledSprite` |

- `Transition`: **ColorTint** — цвет картинки умножается на цвет состояния; **SpriteSwap** — своя картинка на состояние
  (нет своей — обычная); **None** — вид свой (анимацией или кодом). `FadeTime` — сколько секунд меняется вид.
- `NavUp`, `NavDown`, `NavLeft`, `NavRight` — перетащи соседнюю кнопку: куда идти с геймпада; пусто — ближайшая в ту сторону.
- **«Назад»** на холсте — событие `OnBack` у `Canvas`. **Вкладки** — компонент `TabBar` на ряду кнопок: бамперы
  (Q/E на клавиатуре) нажимают соседнюю. Свои кнопки — поля `Previous` и `Next`: выбери действие вкладки «Управление»
  (например, `TabLeft` на Z и L1). Его кнопки можно поменять там же, а игроку — переназначением в меню. Пусто — Q/E и
  бамперы. На HTML-странице то же — атрибуты `tab-previous="TabLeft"` и `tab-next="TabRight"` у элемента с `tabs`;
  подсказки `data-prompt="tab-left"` / `"tab-right"` тогда показывают кнопки этих действий.
  Вкладки вперемешку с другими кнопками панели («Назад», ползунки разделов) — поставь `TabBar` на панель и перечисли
  кнопки вкладок по порядку в списке `Tabs`: листаются только они.
- Размеры и поворот — `RectTransform`, цвет, картинка и скругление — `Image` на той же кнопке.

```csharp
using PG.UI;                                        // компоненты холста, как UnityEngine.UI

public partial struct Menu : IComponent
{
    public ObjectLink Panel, Health;

    public void Open() => Panel.SetActive(true);            // выбери в On Click кнопки

    void Update()
    {
        if (!Health.Has<Image>()) return;
        var bar = Health.Get<Image>();
        bar.FillAmount = 0.5f;
        Health.Set(bar);
    }
}
```

### Меню и настройки из Unity

Меню лучше брать из сцены, где оно стоит (бросить `.unity`): там вариант префаба и все правки сцены — спрайты, цвета,
надписи, добавленные кнопки. Голый префаб пакета — только заготовка. Префаб меню Unity переносится целиком (бросить `.prefab` в «Проект»): выпадающий список TextMeshPro — `Dropdown`,
полоса прокрутки — `Scrollbar` (её ползунок сам встаёт по прокрутке `ScrollRect`, тянешь полосу — список едет),
EventTrigger — `EventTrigger` (наведение, выбор, Submit, Cancel), Selectable — кнопка без нажатия, курсор меню — `MenuCursor`.

Вызовы пакета Menu и скриптов настроек становятся встроенными, писать код не нужно:

| В Unity | У нас |
|---|---|
| `Menu.NewGame(сцена)` | `Object.DeleteSaves`, потом `Object.LoadScene` |
| `Menu.Continue(сцена)`, `Menu.Restart`, `Menu.OnQuit` | `Object.LoadScene`, `Object.RestartScene`, `Object.Quit` |
| `Selectable.Select` | `Object.Select` — выбрать элемент для геймпада |
| `ButtonWithText` | обычная кнопка `Button`; `ButtonWithText.Select` — `Object.Select` |
| `UIShowHide.Show` / `Hide` | `GameObject.SetActive` вкл / выкл (въезд панели пока без анимации) |
| `VersionSelector` | `VersionText`: «{company}» и «{ver}» в надписи — со страницы Game настроек проекта |
| `AudioSettings.On…SoundChange` (ползунок −60…0 дБ) | `Settings.MasterVolumeDecibels`, `Music…`, `Effects…`, `Voice…`, `Environment…` |
| `GraphicsSettings.OnShadowQualityChange`, `OnShadowDistanceChange`, `OnLODChange`, `OnRenderScaleChange`, `OnPostProcessingChange`, `OnVSyncChange`, `OnTextureResolutionChange` | `Settings.ShadowLevel`, `ShadowDistanceLevel`, `Detail`, `RenderScale`, `PostProcessing`, `VSync`, `TextureQuality` |
| — (своё у нас) | `Settings.ReflectionLevel`, `GrassLevel`, `WaterLevel`, `FogLevel`, `LightingLevel` — номер уровня, таблица в `SETTINGS.md`, «Качество для игрока» |
| `OnFullscreenDropdown`, `OnResolutionDropdown`, смена языка в списке | сам список: `ScreenModeList`, `ResolutionList`, `LanguageList` |

Что игрок выбрал, движок кладёт поверх «Настроек» проекта (`PlayerOptions` в коде). `TextureQuality` пока только
запоминается: уменьшать картинки движок ещё не умеет.

## UI Toolkit в C#, как в Unity

`using PG.UIElements;` — те же имена, что `UnityEngine.UIElements`. Объекту нужен компонент **UiDocument**; страницу можно не выбирать —
тогда она пустая, и её собирают из кода. У холста (Canvas) `rootVisualElement` тоже есть.

```csharp
using PG.UIElements;

public partial struct MainMenu : IComponent
{
    public SceneLink First;                                 // первая сцена игры: в «Свойствах» — выбор файла
    bool built;

    void Update()
    {
        if (built || ObjectLink.Find("Menu").UIDocument.rootVisualElement is not { } root) return;
        built = true;
        var first = First;                                  // struct нельзя унести в обработчик — берём копию поля
        var play = new Button(() => Scenes.Load(first)) { name = "play", text = "Играть" };
        play.style.width = 300;
        play.style.backgroundColor = Color.red;
        play.AddToClassList("menu-button");                 // стиль из CSS/USS страницы
        play.RegisterCallback<PointerEnterEvent>(_ => play.style.backgroundColor = Color.blue);
        root.Add(play);

        var volume = new Slider("Громкость", 0, 1) { value = .8f };
        volume.RegisterValueChangedCallback(e => Audio.Volume = e.newValue);
        root.Add(volume);
    }
}
```

| Элементы | `VisualElement`, `Label`, `Button`, `Toggle`, `Slider`, `SliderInt`, `TextField`, `DropdownField`, `ProgressBar`, `Image`, `ScrollView`, `Foldout`, `HelpBox` |
|---|---|
| Дерево | `Add`, `Insert`, `Remove`, `RemoveAt`, `Clear`, `RemoveFromHierarchy`, `parent`, `childCount`, `this[i]`, `BringToFront` |
| Поиск | `Q<Button>("play")`, `Q(className: "card")`, `Query<Button>().ToList()` |
| Классы | `AddToClassList`, `RemoveFromClassList`, `EnableInClassList`, `ClassListContains` |
| Стиль | `style.width = 200`, `style.width = Length.Percent(50)`, `style.flexDirection = FlexDirection.Row`, `style.display = DisplayStyle.None`, `style.unityTextAlign = TextAnchor.MiddleCenter`, … и `style.Set("box-shadow", …)` для остального CSS |
| События | `RegisterCallback<ClickEvent>`, `PointerEnterEvent`, `PointerLeaveEvent`, `RegisterValueChangedCallback` (ChangeEvent), `button.clicked += …` |
| Мышь | `PointerDownEvent`, `PointerMoveEvent` (`pressed` — тянут), `PointerUpEvent`: `position` и `localPosition`. Нажали на элементе — до отпускания он получает движения и за своим краем |
| Правая кнопка | `ContextClickEvent`: время показать меню. Получает элемент под мышью и его родители: `clip.RegisterCallback<ContextClickEvent>(e => ShowMenu(e.position));` |
| Колесо | `WheelEvent`: `delta` — щелчки (вверх — больше нуля). Кто слушает колесо, тот его забирает: страница под ним не прокручивается |
| Клавиши | `KeyDownEvent`: `key` — имя (`Delete`, `Left`, `Enter`) или буква (`s`). Получает ближайший к мыши элемент, который слушает клавиши. Пока печатают в поле ввода — не приходит |
| Поле ввода | `field.Focus()` — печатать сразу, без щелчка; `FocusOutEvent` — из поля ушли: `cancelled` — нажали Escape, иначе Enter или щелчок мимо |
| Несколько строк | `new TextField { multiline = true }` — Enter даёт новую строку, длинная строка переносится по словам, вверх и вниз ходят по строкам, щелчок ставит курсор. Высота — стилем (обычно 78 точек). Закончить ввод — Escape или щелчок мимо |
| Размер | `GeometryChangedEvent` — раскладка дала элементу другой размер (первый — тоже): перерисовать то, что зависит от ширины и высоты |
| Кнопки мыши | у событий мыши `button`: 0 — левая, 1 — правая, 2 — средняя. Средней элемент можно тянуть, но кнопки и поля она не нажимает |
| Ctrl, Shift, Alt | у событий мыши, колеса и клавиш: `e.ctrlKey`, `e.shiftKey`, `e.altKey` |
| Список | `DropdownField` раскрывается по щелчку (больше 12 строк — с поиском), подписи — `formatListItemCallback`; `<select>` из HTML-страницы листается ‹ › как на геймпаде |
| Поля | `value`, `SetValueWithoutNotify`, `label`, `SetEnabled(false)` |

Готовые элементы страницы и холста находятся так же: `root.Q<Button>("play")` на HTML-кнопке `<button id="play">`.

**UXML и USS из Unity — как есть.** Положи `.uxml` и `.uss` в проект (папки те же, что были в Unity) и выбери `.uxml` в UiDocument.
Получатся те же элементы, что из кода, — `root.Q<Button>("play")` находит кнопку из UXML. Понимает `<Style src>`, `<Template>` и `<Instance>`,
атрибуты `name class style text label value tooltip enabled`, в USS — селекторы по типу (`Button {}`), `:root`, `:hover`,
`-unity-font-style`, `-unity-text-align`, `-unity-font-definition` (шрифт ищется по имени файла), пути `project://database/Assets/…`.
Чего не понял — пишет в консоль. Код: `engine/src/PG.Ui/UIElements/` (`UxmlReader.cs`, `UssReader.cs`).

**Имена как в Unity:** элементы UI Toolkit — `PG.UIElements`; компоненты холста (Image, Text, Slider…) — `PG.UI`, как `UnityEngine.UI`.
Кнопка ввода (Held, Pressed) называется `ButtonControl`, как в Input System.

## 2. HTML и CSS

1. Положи `menu.html` в проект, например в папку `Pages`.
2. Добавь объекту компонент **UiDocument** и выбери страницу.
3. «Играть». Поправила файл, вернулась в редактор — страница обновилась.

```html
<style>
  .menu { position: absolute; left: 40px; top: 40px; background: #2f1a5c; border-radius: 20px;
          padding: 24px; display: flex; flex-direction: column; gap: 12px }
  button:hover { background: #8244c5 }
</style>
<div class="menu">
  <h1 id="title">Пони</h1>
  <progress id="hp" value="0.7"></progress>
  <button onclick="Menu.Play">Играть</button>
  <button onclick="Menu.Buy(5)">Купить</button>
</div>
```

`onclick` вызывает метод компонента на том же объекте:

```csharp
public partial struct Menu : IComponent
{
    public SceneLink First;                                 // в «Свойствах» — выбор сцены

    public void Play() => Scenes.Load(First);
    public void Buy(int price) { }
}
```

### События на самом UI Document

Что вызвать, можно сказать и не в HTML, а на компоненте **UI Document** — как `OnClick` у кнопки холста. В «Свойствах» у него
список **Events**, строка списка:

| Поле | Что это |
|---|---|
| `Element` | элемент страницы — выбирается из списка её элементов с `id` (`<button id="play">`); «вся страница» — событие любого элемента |
| `On` | `Click` — нажали; `Change` — поменяли значение (метод получает новое значение); `Back` — нажали «Назад» |
| `Call` | что вызвать: объект, метод и значение — то же поле, что у событий компонентов |

Так страница остаётся чистой вёрсткой, а поведение лежит в сцене: один и тот же файл HTML на двух объектах может звать разное.
Чтобы элемент попал в список, дай ему `id`. Щелчок по надписи внутри кнопки — щелчок по кнопке. `Back` слушает только меню
(страница с `autofocus` или со свободным курсором), как и `onback`; писать `onback` в HTML для него не нужно.
Оба способа работают вместе: сначала `onclick` из HTML, потом события компонента.

Код: поле — `engine/src/PG.Game/Components/UiDocument.cs` (`PageEvent`), вызов в игре — `engine/src/PG.EditorHost/Play/PageListeners.cs`,
список элементов для «Свойств» — `editor/pg_editor/core/field_choices.py` (`page_elements`).

### События в самом HTML

В редакторе строку `onclick` руками писать не нужно: выдели элемент страницы — в «Свойствах» у него карточка **«События»**.
«Нажали» (`onclick`), «Значение поменяли» (`onchange`, у поля ввода и списка) и «Нажали „Назад“» (`onback`) — у каждого список
методов всех компонентов проекта и, если методу нужно значение, поле «с каким значением». «Ничего» убирает атрибут.
Код карточки — `engine/src/PG.Editor/Inspector/PageEvents.cs`.

### Правка мышью

Вкладка **«Интерфейс»**, вверху слева выбери страницу вместо холста. Или дважды щёлкни `.html` в «Проекте».

- Щелчок выделяет, Esc — родителя. Свободные элементы (`position: absolute`) двигаются, остальные переставляются среди соседей.
- Двойной щелчок по надписи меняет текст. Ctrl+D — копия, Delete — убрать, стрелки — сдвинуть на точку.
- «Свойства» справа: серым — что сказано в CSS; впишешь своё, и оно станет главнее.
- В файле меняется только нужный кусочек, комментарии и отступы целы. Ctrl+Z работает, запись — по Ctrl+S.
- Файл поправили в другой программе — страница обновится сама. Поправили и там, и тут — твоя версия ляжет рядом, чужая не затрётся.

## Из кода

```csharp
Ui.SetText("#title", "Привет");
Ui.SetProgress("#hp", 0.3f);
Ui.Show(".menu", false);
Ui.CursorFree = true;                       // показать курсор: меню, инвентарь
Ui.Find("#title")?.SetClass("red", true);
```

Элементы холста меняются как компоненты (выше), а `Ui.…` — для страниц HTML.

## Поля

```html
<input placeholder="Имя" onchange="Menu.Name">
<input type="checkbox" checked onchange="Settings.Music">
<input type="range" min="0" max="100" value="50" onchange="Settings.Volume">
<select onchange="Settings.Quality"><option>Низко</option><option selected>Средне</option></select>
```

`onchange` вызывает метод с новым значением: `public void Volume(float v)`, `Music(bool on)`, `Name(string text)`.
Список листается щелчком слева и справа. Из кода: `Ui.Find("#volume")!.Get("value")`, событие `Changed`.

**Значение и слово у строки списка — разные**, как в обычном HTML:

```html
<select onchange="Settings.WaterLevel">
  <option value="0" data-key="interface.low">Низкое</option>
  <option value="2" data-key="interface.high" selected>Высокое</option>
</select>
```

В `onchange` уходит `value` (номер), игрок видит слово, `data-key` переводит слово. Нет `value` — уходит само слово.

**Страница помнит выбор игрока.** Выключенная страница закрывается целиком. Открыли снова — поля с `id` показывают то,
что игрок выбрал, а не то, что написано в HTML. Помнит до выхода из игры. После нового запуска поля снова показывают
значения из HTML: выбор игрока движок между запусками пока не хранит.

## Геймпад и стрелки

Меню слушается геймпада, если `Ui.CursorFree = true` или у кнопки стоит `autofocus`. Крестовина и стик — выбрать,
нижняя кнопка или Enter — нажать, влево-вправо на ползунке и списке — поменять. Выбранное красится через `:focus`.
Всё ниже работает и на страницах HTML/UXML, и на холсте (Canvas).

| Хочу | Как |
|---|---|
| Мышь и геймпад вместе | взяла мышь — подсветка выбора прячется, выбор запоминается; вернулась к геймпаду — выбор там же (или на кнопке, по которой щёлкнула мышью), как `lastSelected` у EventSystem |
| «Назад» | `onback="Close"` на окне или кнопке: B / ○ / Esc вызывает метод, как `onclick`. Открыт выпадающий список — просто закрывается. Нет `onback` — событие для кода `Ui.BackPressed` |
| Окно, из которого фокус не выходит | атрибут `modal`: пока окно видно, выбор только в нём; закрылось — выбор вернулся туда, где был |
| Свой порядок | `nav-up`, `nav-down`, `nav-left`, `nav-right` = id соседа, как Navigation у Selectable: `<button nav-down="quit">` |
| Вкладки бамперами | атрибут `tabs` на ряду кнопок: LB/RB (L1/R1, на клавиатуре Q/E) нажимают соседнюю вкладку; текущая получает класс `selected` |
| Вкладки без кода | у кнопки вкладки `data-show="#sound"`: щелчок или бампер показывает `#sound` и прячет разделы соседних вкладок. Спрятанные с начала разделы — `style="display: none"` |
| Повернуть | `transform: rotate(15deg)` (ещё `turn`, `rad`), плавно — с `transition` и в `@keyframes` |
| Подсказка кнопки | `<span data-prompt="submit"></span>` — «A», «✕», «B» или «Enter» под то, чем играют; ещё `back`, `tab-left`, `tab-right` или путь управления (`Pad/North`) |
| Свои картинки кнопок | на корне страницы класс `device-xbox`, `device-playstation`, `device-nintendo`, `device-steamdeck`, `device-keyboard`: `.device-playstation .xbox-only { display: none }` |

```html
<div class="pause" modal onback="Resume">
  <div tabs><button class="selected" onclick="Tab(0)">Игра</button><button onclick="Tab(1)">Звук</button></div>
  <button autofocus onclick="Resume">Продолжить</button>
  <button nav-up="continue" onclick="Quit">Выйти</button>
  <p><span data-prompt="back"></span> — назад</p>
</div>
```

## Пауза

Компонент **PauseMenu** (группа «Интерфейс»). Кладут его не на саму страницу паузы, а на включённый объект рядом:
выключенный объект ничего не слушает.

| Поле | Что это |
|---|---|
| `Page` | страница или холст паузы. В начале выключен |
| `StopTime` | пока пауза открыта, время игры стоит (`Time.Scale = 0`) |

- Открывает и закрывает действие **Pause** из «Управления». Нет такого действия — Esc и Start.
- Пока страница паузы открыта, Esc — это её «Назад». Чтобы Esc закрывал паузу, дай странице событие `Back` с вызовом
  `PauseMenu.Resume` (шаблон так и делает).
- Вызовы для кнопок: `PauseMenu.Resume`, `PauseMenu.Open`, `PauseMenu.Toggle`. Из кода: `PauseMenu.IsOpen`.

**Кому достаётся Esc.** Одно нажатие — одному хозяину. Открыто меню, которое принимает «Назад», — Esc получает меню, а
игра его не видит. Меню нет — Esc получает игра. Если меню открылось от этого же нажатия, оно ждёт, пока клавишу
отпустят: иначе пауза закрылась бы тем же Esc, которым её открыли. Код: `engine/src/PG.EditorHost/Play/BackGuard.cs`
и `UiPad.cs`, метод `Remember`.

## Плавность

```css
button { transition: all .15s }
button:hover { background: #8244c5; transform: scale(1.05) }
@keyframes pulse { from { opacity: .5 } to { opacity: 1 } }
.hint { animation: pulse 1s infinite alternate }
```

## Что понимает

| | |
|---|---|
| Теги | `div p span h1 h2 h3 b i button img progress hr input select` |
| Раскладка | `flex`, `position: absolute`, `inset`, `margin`, `padding`, `gap`, `width`, `%`, `vw`, `vh`, `em`, прокрутка `overflow: auto` |
| Вид | цвета, `linear-gradient` и `radial-gradient`, рамки (и с одной стороны), скругления, `box-shadow`, `opacity`, картинки, `transform: translate, scale` |
| Текст | размер, жирный, курсив, `letter-spacing`, `text-transform`, `text-shadow`, `white-space: nowrap` |
| Шрифты | положи `.ttf` в проект и назови по имени файла: `font-family: "Noto Serif"`; или `@font-face` |
| Селекторы | `#id .класс тег`, вложенные, `>`, `:hover :active :focus :checked :disabled :first-child :last-child :before :after`, `var(--имя)` |

Размеры — для экрана высотой 800 точек (Steam Deck); на других экранах всё растёт само.

**Пока нет:** JavaScript (и не будет), `@media`, `grid`, `clip-path`, селекторов по атрибуту (`[tabs]`).
