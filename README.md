<p align="center"><img src="Logo.png" alt="PG Engine" width="200"></p>

# PG Engine

Игровой движок для игр про пони: большие толпы, слабое железо (Steam Deck), код игры на C#.
Свой редактор: сцена, свойства, «Логика» (визуальные скрипты), анимация, ландшафт, интерфейс игры.

*English below.*

![The editor: the game is running — volumetric fog, low clouds and sun rays in a forest](docs/images/editor-game.png)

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

### Features

- **Scenes and objects** — components, prefabs, Play inside the editor, undo for every edit.
- **Game code in C#** — data structs and short systems (ECS); Logic graphs compile to C#.
- **Graphics** — lights and shadows, reflections, fog with light rays, Atmosphere sky with stars, volumetric clouds,
  TAA anti-aliasing, motion blur, particles, material graphs.
- **World** — terrain with brushes, forests, navigation, physics, sound, video, animation, cameras.
- **Game UI** — HTML and CSS, translations into other languages.
- **Game builds** — Linux and Windows, Steam Deck.

The engine is still growing: what is ready and what is not is described in `docs/`.

### Requirements

- Linux or Windows;
- [.NET SDK](https://dotnet.microsoft.com/download) 10 or newer;
- Python 3 and PyQt6 (`pip install PyQt6`).

### Running

```sh
./start.sh            # Windows: start.bat
```

The editor rebuilds the engine by itself when its sources change. To build by hand, run `engine/build.sh`.

### Documentation

The documentation is in Russian.

- `docs/GUIDE.md` — working in the editor;
- `docs/FIRST_CODE.md` — first C# code;
- `docs/ENGINE.md` — how the engine works;
- `docs/ARCHITECTURE.md` — code rules and where new code goes;
- documentation site: `python3 site/build.py` → `site/out/`.

### License

[MIT](LICENSE). Third-party libraries and their licenses are listed in `docs/LICENSES.md`.
