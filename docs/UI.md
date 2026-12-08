# Интерфейс игры

Два способа, можно вместе.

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

```csharp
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
    public void Play() => Scenes.Load("Level1");
    public void Buy(int price) { }
}
```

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

## Геймпад и стрелки

Меню слушается геймпада, если `Ui.CursorFree = true` или у кнопки стоит `autofocus`. Крестовина и стик — выбрать,
нижняя кнопка или Enter — нажать. Выбранное красится через `:focus`.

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

**Пока нет:** JavaScript (и не будет), `@media`, `grid`, `clip-path`, поворотов.
