# Главное меню World without Time в PG Engine

Её решение 09.12.2026: перенести сцену `Assets/Scenes/Menu.unity` **целиком**, **переводчиком** (не руками), в **новый проект WWT**
(`Git Projects/WWT-PG`). WWT только читать. Всё, что переводчик научится делать здесь, потом переведёт остальные сцены и интерфейс.

## Что в сцене (опись 09.12)

| Что | Сколько | Чем станет у нас |
|---|---|---|
| Объекты / места (Transform, RectTransform) | 470 / 483 | объекты сцены |
| Вложенные префабы с правками | 13 (холст меню — 256 правок, книга настроек — 119, слоты сохранений) | раскрываются с правками |
| Холсты UGUI: Image 147, TextMeshPro 109, Button 58, раскладки, ScrollRect, Slider, Toggle, Dropdown | 8 холстов | наши Canvas, Image, Text, Button… |
| Книги (настройки, первый запуск, сохранения, титры): модель с Animator и холст в мире | 4 | модель + холст |
| Свет, камера, Cinemachine, Volume, VolumetricFog2 | 11 / 1 / 2 / 6 / 2 | Light, Camera, VirtualCamera, PostProcessing, VolumetricFog |
| Частицы Shuriken / VFX Graph (снег, тёмные частицы, логотип) | 5 / 7 | ParticleSystem / VisualEffect |
| Музыка, звук интерфейса, Timeline | 2 / 1 / 1 | AudioSource, Director |
| Её скрипты меню (`Scripts/UI/Menu`, `Scripts/UI/Book`, `Scripts/Save`, `Localization`) | ~30 | C# на нашем API |

## Шаги

1. [x] **Переводчик сцены** (09.12): проект WWT-PG; объекты, места (оси Unity отражаются), вложенные префабы с правками
   (и из её пакетов в `Library/PackageCache`), модели FBX (Blender → .glb) с материалами частей, материалы `.mat` → `.pgmat`,
   свет, камера, Cinemachine, звук, частицы, туман и Volume. Перевод Menu.unity — 829 объектов за секунду.
   [ ] Земля: высоты у Unity в двоичном `Menu Terrain.asset`; рядом есть `Menu terrain.raw` (513×513) — нужны её размер и высота.
   [ ] Настройки Volume и тумана из профилей (пока — что они есть). [ ] Что Unity цепляет к костям модели, пока стоит на самой модели.
2. [x] **Переводчик холстов UGUI** (09.12): RectTransform один в один, Canvas + CanvasScaler, CanvasGroup, Image и RawImage
   (встроенные картинки Unity — скругление или своя галочка и стрелка), TextMeshPro и старый Text (шрифт — исходный .ttf из шрифта TMP),
   Button с OnClick, Toggle, Slider, раскладки, LayoutElement, ContentSizeFitter, Mask и RectMask2D, ScrollRect, её LocalizeText.
   Меню уже видно в игре (Пони и кнопки).
   [ ] Холсты в мире (книги). [ ] В движок: Dropdown, Scrollbar, тень текста (Shadow). [ ] EventTrigger. [x] Таблицы её локализации (все CSV с колонкой key) — надписи меню по-русски.
3. [ ] **Её скрипты меню** на нашем API: кнопки, книги, сохранения, язык, переход в игру.
4. [ ] **Чего в движке ещё нет**: перевод VFX Graph и Timeline из Unity, камеры книг (Cinemachine).

Что переводчик не понял, он пишет списком в консоль: ничего не теряется молча.

## Как пользоваться

Брось `.unity` в «Проект» (или папку со сценами) — появится `Scenes/<имя>.pgscene`. Нужен установленный Blender (для FBX).

## Где код

| Что | Файл |
|---|---|
| файл Unity со вложенными префабами, правками и заглушками | `editor/pg_editor/core/unity/unity_graph.py` |
| YAML Unity (перенесённые строки, `\u0410`) | `core/unity/unity_yaml.py` |
| сцена → наша, порядок объектов | `core/unity/unity_scene.py` |
| компоненты по одному классу | `core/unity/unity_parts.py` |
| материалы | `core/unity/unity_materials.py` |
| файлы по guid, копирование в проект | `core/unity/unity_files.py` |
