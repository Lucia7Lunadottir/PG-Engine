# Интерфейс игры

Два способа, можно вместе.

## 1. Нарисовать мышью

Вкладка **«Интерфейс»**: слева список элементов, справа экран.

- **Пустышка** ничего не рисует, а держит других. Выдели её и создавай: новое встанет внутрь. Или перетащи в списке.
- **Вложить в пустышку** — обернуть выделенное.
- `Layout` у пустышки и панели: **Row** — дети в ряд, **Column** — столбиком. Порядок меняется перетаскиванием.
  Якорь ребёнка `Stretch` — занять всё свободное место.
- Квадратик на панели — **якоря**: за какой край держится. Элемент при этом не прыгает.
- Галочка в списке — видно или нет.

У кнопки в «Свойствах» есть `On Click`: **＋ Что вызвать** (`EVENTS.md`).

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

## Из кода

```csharp
Ui.SetText("#title", "Привет");
Ui.SetProgress("#hp", 0.3f);
Ui.Show(".menu", false);
Ui.CursorFree = true;                       // показать курсор: меню, инвентарь
Ui.Find("#title")?.SetClass("red", true);
```

Элементы с вкладки «Интерфейс» ищутся по имени: `Ui.SetProgress("#Health", 0.5f)`.

## Что понимает

| | |
|---|---|
| Теги | `div p span h1 h2 h3 b button img progress hr` |
| Раскладка | `flex` целиком, `position: absolute`, `margin`, `padding`, `gap`, `width`, `%`, `vw`, `vh`, `em` |
| Вид | цвета, `linear-gradient` из двух цветов, `border`, `border-radius`, `opacity`, картинки |
| Текст | `font-size`, `font-weight: bold`, `text-align`, `color`, `line-height` |
| Селекторы | `#id .класс тег`, вложенные, `>`, `:hover :active :disabled :first-child :last-child`, `var(--имя)` |

Размеры — для экрана высотой 800 точек (Steam Deck); на других экранах всё растёт само.

**Пока нет:** JavaScript (и не будет), полей ввода, прокрутки, анимаций CSS, своих шрифтов, геймпада в меню.
