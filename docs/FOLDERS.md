# Порядок в папках — предложение (ждёт её «да»)

Её слова 14.12: «в папках тоже бардак». Ничего не переносится, пока она не скажет «да» по каждому пункту.
Порядок переноса: коммит всего несделанного → `git mv` → поиск и правка всех ссылок (код, тесты, docs, сайт, CLAUDE.md)
→ полный прогон тестов → коммит. Каждый пункт — отдельный коммит, его можно откатить отдельно.


## 1. «Логика» редактора — в свою папку

Сейчас в `editor/pg_editor/core/` лежат вперемешку 20 файлов «Логики» среди остальных 40.
У анимации, земли, управления, Unity уже есть свои папки (`core/anim`, `core/land`, `core/input`, `core/unity`).

| Было | Станет |
|---|---|
| `core/logic_code.py`, `logic_calls.py`, `logic_checks.py`, `logic_choices.py`, `logic_collapse.py`, `logic_component.py`, `logic_errors.py`, `logic_files.py`, `logic_interfaces.py`, `logic_names.py`, `logic_ports.py`, `logic_rename.py`, `logic_types.py`, `logic_waits.py` | `core/logic/code.py`, `calls.py`, `checks.py`… (без приставки `logic_`) |
| `core/builtin_nodes.py`, `core/project_nodes.py`, `core/type_rename.py` | `core/logic/builtin_nodes.py`, `project_nodes.py`, `type_rename.py` |

Зачем: открыла `core/logic/` — там вся «Логика» и ничего больше. Сборщик графа потом переедет на C#
целиком, папкой.


## 2. Файлы, которые пишет сборка движка, — отдельно от ручных

Сейчас в `editor/pg_editor/data/` рядом лежат файлы, которые правят руками, и файлы, которые пишет `engine/build.sh`
(их править нельзя — перезапишутся).

| Было | Станет |
|---|---|
| `data/generated/components.json`, `generated/component_groups.json`, `generated/builtin_nodes.json`, `generated/assets.json` | `data/generated/components.json`, `component_groups.json`, `builtin_nodes.json`, `assets.json` |

Зачем: в `data/generated/` не заглядывают и не правят. Ручные JSON (`logic_nodes.json`, `shader_nodes.json`,
`settings.json`…) остаются в `data/` — они уедут в C# следующими шагами переезда, и папка опустеет сама.


## 3. Документация: «как пользоваться» отдельно от «где мы»

Сейчас в `docs/` 50 файлов в одной куче: и справки для неё (`SOUND.md`, `LOGIC.md`…), и рабочие записи
(`STATUS.md`, `ROADMAP.md`, `NIGHT.md`…).

| Было | Станет |
|---|---|
| `STATUS.md`, `ROADMAP.md`, `PLAN.md`, `READY.md`, `WWT.md`, `WWT_MENU.md`, `NIGHT.md`, `GRAPHS_PLAN.md`, `FOLDERS.md` | `docs/plan/…` |
| `WORKING.md`, `AGENTS.md`, `PROTOCOL.md` | `docs/dev/…` (они про работу над движком, не про игры) |
| справки по движку (`SOUND.md`, `LOGIC.md`, `SHADERS.md`, `UI.md`…) | остаются в `docs/` |
| `docs/start/`, `docs/dev/` | как есть |

Зачем: в `docs/` остаётся только то, что читают, когда делают игру. Это самый «шумный» пункт: пути к этим файлам
записаны в CLAUDE.md, на сайте (`site/nav.json`) и в самих docs — все ссылки правлю тем же коммитом.


## 4. Мусор не на месте

| Что | Предложение |
|---|---|
| `editor/pg-engine/Shaders/` — кэш шейдеров, не в git, появился, когда движок запускали из папки `editor` | удалить; кэш живёт в Library проекта |


## Что не трогаю

- `engine/src/PG.*` — проекты движка разложены по смыслу (звук, физика, отрисовка, игра).
- `engine/src/PG.Game/Components/` — описания компонентов, которые движок читает по именам; пустеет по мере того,
  как у компонентов появляются свои struct.
- Корень: `start.sh`, `start.bat`, `check.sh`, `pgctl` — их запускают руками, им место сверху.
