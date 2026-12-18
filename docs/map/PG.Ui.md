# PG.Ui — свой движок интерфейса

`engine/src/PG.Ui`. Читает HTML, CSS, UXML и USS Unity, раскладывает элементы, слушает мышь, клавиатуру и геймпад
и говорит, что нарисовать. Сам не рисует: список «что нарисовать» (`UiDraw`) показывает игра (`PG.Rendering/Interface/UiRenderer.cs`)
или редактор. На нём стоят страницы игры, холсты, **все окна редактора на C#** и расширения проекта.

Как это связано: `HtmlReader` делает дерево `UiElement` → `StyleMaker` считает стиль каждого → `UiLayout` расставляет →
`UiPainter` превращает в список рисования. `UiDocument` держит всё вместе и принимает мышь и клавиши. Сверху — классы
как в UI Toolkit (`UIElements/`): `VisualElement`, `Button`, `TextField`… — каждый обёртка над `UiElement`.

---

## Корень — страница

| Файл | Что в нём |
|---|---|
| `UiDocument.cs` (439) | **открытая страница**: раскладка, мышь, клавиши, что рисовать; пересчёт только при изменениях; вкладки `data-show`. → сюда, когда «не реагирует на мышь / не перерисовывается» |
| `UiDocumentPad.cs` | управление страницей с геймпада: шаги, нажатие, «Назад», вкладки — часть `UiDocument` |
| `UiElement.cs` (296) | **элемент страницы**: тег, классы, атрибуты, текст, дети, рамка; `UiBox` — прямоугольник в точках |
| `HtmlReader.cs` (246) | HTML → дерево элементов и правила CSS (`UiPage`) |
| `Css.cs` (205) | правила CSS и селекторы: `button.big#play:hover`, `>` |
| `CssWords.cs` | делит текст CSS на части, не разрывая скобок |
| `CssColor.cs` | цвета CSS по именам и записи |
| `EdgePath.cs` | форма связи Edge (кривая как в графах, прямая, ломаная), отступ от концов, стрелка — общая для сцены и холста |
| `UiEdgeLines.cs` | связь Edge на холсте: линия между элементами по атрибутам edge-*, отрезками-полосками с поворотом |
| `StyleMaker.cs` (253) | **стиль каждого элемента**: что положено тегу, что в CSS, что у него самого |
| `UiStyle.cs` | готовый стиль элемента и длины: `px`, `%`, `vw`, `auto` |
| `UiLayout.cs` (257) | **раскладка**: flex, абсолютное место, размеры, перенос текста. → сюда, когда «элемент не там» |
| `UiRect.cs` | место элемента холста: якоря, как RectTransform (у HTML его нет) |
| `UiPainter.cs` (331) | **что нарисовать**: фон, рамки, тени, текст, поля, полосы прокрутки; готовая чужая картинка (`Picture`) |
| `UiTransform.cs` | CSS transform (сдвиг, масштаб, поворот) для мыши: точка экрана → разметка элемента, тем же расчётом, что у отрисовки |
| `UiGradient.cs` | `linear-gradient`, `radial-gradient` |
| `UiMotion.cs` | `transition` и `@keyframes` |
| `UiPseudo.cs` | `:before` и `:after` становятся настоящими детьми |
| `UiControls.cs` | поля: ввод, галочка, ползунок, список — их поведение; строка списка `<option value>`: значение, видимое слово и его ключ перевода |
| `UiListPopup.cs` | раскрытый список у `<select>` |
| `UiTextLines.cs` | строки многострочного поля ввода и курсор |
| `UiFocus.cs` | выбор с геймпада и стрелок: к ближайшей кнопке в эту сторону |
| `UiScroll.cs` | прокрутка: колесо, полоска, показать выбранное |
| `UiKeys.cs` | какие Ctrl, Shift, Alt зажаты при событии |
| `UiLater.cs` | отложить действие окна на время (ползунок пишет в документ, когда его отпустили или он постоял) |
| `UiWidgets.cs` | дерево элементов для настоящих виджетов Qt (так показаны «Свойства» и «Настройки») |

---

## UIElements — как в UI Toolkit

| Файл | Что в нём |
|---|---|
| `VisualElement.cs` (285) | **`VisualElement`**: дети, классы, `style`, события, `Q<T>()`. Один и тот же для игры и окон редактора |
| `Controls.cs` (520) | `Label`, `Button`, `Toggle`, `Slider`, `TextField`, `DropdownField`, `ScrollView`, `Foldout`, `HelpBox`, `Image`, `PictureElement`… |
| `NumberFields.cs` (219) | `FloatField`, `IntegerField`, `Vector2Field`, `Vector3Field`, `ColorField`, `EnumField`; неправильный ввод — остаётся прежнее |
| `Events.cs` | события: `ClickEvent`, `PointerDownEvent`, `KeyDownEvent`, `ChangeEvent<T>`… |
| `Style.cs` | `element.style` из кода: главнее CSS |
| `Values.cs` | значения стилей: `Length` (точки или проценты), `StyleColor`, `DisplayStyle`, `FlexDirection`, `Position`… |
| `UxmlReader.cs` | UXML Unity → страница теми же классами |
| `UssReader.cs` | USS Unity → наш CSS |
