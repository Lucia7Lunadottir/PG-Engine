# Свои панели редактора

Как UI Toolkit в Unity, только проще: один файл, никакой сборки. Сохранила — панель сразу обновилась.

## Первая панель

**Вид → Новая панель.** Появится файл `Editor/Моя панель.pgpanel` с примером и сама панель справа.

```xml
<Panel title="Мой уровень">
  <Title text="Создать"/>
  <Row>
    <Button text="Куб" run="create preset=cube"/>
    <Button text="Герой" run="create preset=hero3 name=Пони"/>
  </Row>
  <Field component="Light" name="Intensity" label="Яркость"/>
</Panel>
```

## Элементы

| Элемент | Что это | Свойства |
|---|---|---|
| `Title`, `Label` | заголовок, текст | `text` |
| `Button` | кнопка | `text`, `run`, `hint` |
| `Field` | поле выделенного объекта | `component`, `name`, `label` |
| `Row`, `Column` | в ряд, столбиком | |
| `Foldout` | сворачиваемый блок | `title`, `open="false"` |
| `Separator`, `Space` | черта, промежуток | |

## Что умеет кнопка

В `run` — команды, через точку с запятой. Полный список: `./pgctl help`.

| Пишешь | Получается |
|---|---|
| `create preset=lamp position=[0,3,0]` | лампа на высоте 3 |
| `set id=$selected component=Light field=Intensity value=2` | ярче выделенную лампу |
| `delete id=$each` | удалить все выделенные |
| `save; play` | сохранить и играть |

`$selected` — последний выделенный, `$each` — каждый из выделенных. Всё отменяется Ctrl+Z.

## Свой вид

Положи рядом файл с тем же именем и `.qss` — это как USS:

```css
QPushButton { background: #6a3fc0; border-radius: 8px; }
```

Одному элементу можно прямо на месте: `<Button style="background: #c03f6a" …/>`.

## Чего пока нет

Своего кода на C# за кнопкой: только готовые команды.
