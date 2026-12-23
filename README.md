<p align="center"><img src="Logo.png" alt="PG Engine" width="200"></p>

# PG Engine

Игровой движок для игр про пони: большие толпы, слабое железо (Steam Deck), код игры на C#.
Свой редактор: сцена, свойства, «Логика» (визуальные скрипты), анимация, ландшафт, интерфейс игры.

*English below.*

![Редактор: игра запущена — объёмный туман, низкие облака и лучи солнца в лесу; профайлер внизу](docs/images/editor-game.png)

![Редактор: сцена — пони со скелетом и её свойства](docs/images/editor-scene.png)

## Что умеет

- **Сцены и объекты** — компоненты, префабы, Play прямо в редакторе, Undo для любой правки.
- **Код игры на C#** — данные-структуры и короткие системы (ECS); «Логика» — графы, которые собираются в C#.
- **Графика** — свет и тени, отражения, туман с лучами, небо Atmosphere со звёздами, объёмные облака,
  сглаживание TAA, размытие в движении, частицы, материалы-графы.
- **Мир** — ландшафт с кистями, лес, навигация, физика, звук, видео, анимация, камеры.
- **Интерфейс игры** — HTML и CSS, переводы на разные языки.
- **Сборка игры** — Linux и Windows, Steam Deck.

Движок ещё растёт: что готово, а что нет — в `docs/`.

## Что нужно

- Linux или Windows;
- [.NET SDK](https://dotnet.microsoft.com/download) 10 или новее;
- Python 3 и PyQt6 (`pip install PyQt6`).

## Запуск

```sh
./start.sh            # Windows: start.bat
```

Редактор сам собирает движок, если его исходники изменились. Собрать вручную — `engine/build.sh`.

## Документация

- `docs/GUIDE.md` — как работать в редакторе;
- `docs/FIRST_CODE.md` — первый код на C#;
- `docs/ENGINE.md` — как устроен движок;
- `docs/ARCHITECTURE.md` — правила кода и куда добавлять новое;
- сайт документации: `python3 site/build.py` → `site/out/`.

## Лицензия

[MIT](LICENSE). Чужие библиотеки и их лицензии — `docs/LICENSES.md`.

---

## English

A game engine for pony games: large crowds, low-end hardware (Steam Deck), game code in C#.
It comes with its own editor: scene, properties, Logic (visual scripting), animation, terrain, game UI.

**Features:** components and prefabs, Play inside the editor, undo for every edit; C# game code (ECS) and Logic graphs
compiled to C#; lights and shadows, reflections, volumetric fog, atmospheric sky with stars, volumetric clouds, TAA,
motion blur, particles, material graphs; terrain, forests, navigation, physics, sound, video, animation, cameras;
game UI in HTML and CSS with localization; game builds for Linux, Windows and Steam Deck.

**Requirements:** Linux or Windows, .NET SDK 10 or newer, Python 3 with PyQt6.

**Run:** `./start.sh` (Windows: `start.bat`). The editor rebuilds the engine when its sources change;
to build by hand, run `engine/build.sh`.

**Docs** are in `docs/` (in Russian). **License:** [MIT](LICENSE); third-party licenses are listed in `docs/LICENSES.md`.
