# Переход по сценам

Сцена — ассет: поле `SceneLink` в скрипте, файл `.pgscene` выбирается в «Свойствах» (не имя строкой).

```csharp
public SceneLink Next;                              // в «Свойствах» — выбор сцены
public SceneLink Interior;

Scenes.Load(Next);                                  // вместо нынешней; игра на миг остановится
Scenes.Load(Interior, LoadSceneMode.Additive);      // в придачу к нынешней
Scenes.Unload(Interior);                            // убрать добавленную
Scenes.Restart();                                   // начать сначала
```

В «Логике» — узлы LoadScene, AddScene, UnloadScene (выбор сцены на узле или переменная типа `Scene`),
в событии кнопки — `Object.LoadScene` с выбором сцены.

## Без остановки игры

```csharp
var load = Scenes.LoadAsync(Next);
load.AllowSceneActivation = false;      // приготовить, но пока не показывать
// каждый кадр: полоска загрузки = load.Progress
load.AllowSceneActivation = true;       // теперь можно
```

Файл читается на другом ядре, модели — по одной за кадр. Большая модель всё же может дать рывок.

## Кого не убирать

```csharp
void Update(ObjectLink self) => self.DontDestroyOnLoad();    // повторять не вредно. Герой, музыка: переживёт вместе с детьми
```

## Память

После смены сцены движок сам выгружает модели и картинки, которых в новой нет, и убирает мусор. Ничего вызывать не надо.

Пока игра в другой сцене, правки в редакторе её не касаются: в редакторе открыта не та сцена.
