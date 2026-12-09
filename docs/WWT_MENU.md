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

1. [ ] **Переводчик сцены**: проект WWT-PG; объекты, места (оси Unity отражаются), вложенные префабы с правками,
   модели FBX (Blender → .glb), материалы, свет, камера, звук, частицы, туман и Volume.
2. [ ] **Переводчик холстов UGUI**: все детали выше; в движок добавить Dropdown, Scrollbar, ContentSizeFitter; шрифты TextMeshPro (исходные TTF).
3. [ ] **Её скрипты меню** на нашем API: кнопки, книги, сохранения, язык, переход в игру.
4. [ ] **Чего в движке ещё нет**: перевод VFX Graph и Timeline из Unity, камеры книг (Cinemachine).

Что переводчик не понял, он пишет списком в консоль: ничего не теряется молча.
