# Разговор редактора с движком

Редактор запускает `PG.EditorHost` отдельным процессом. Сообщения — по одной строке JSON:
команды в stdin, ответы из stdout, журнал в stderr. Картинка — RGBA в файле общей памяти,
путь к нему — первый аргумент.

| Кто | Сообщение | Смысл |
|---|---|---|
| движок | `{"type":"ready","device"}` | можно работать |
| редактор | `{"type":"reset","entities":{id: запись},"project","materials"}` | вся сцена заново; папка проекта |
| редактор | `{"type":"materials","materials":{файл: значения}}` | материал правят, в файл ещё не записан |
| редактор | `{"type":"actions","actions":[…]}` | управление изменили (есть и в reset) |
| редактор | `{"type":"input","pressed":["Key/W"],"dx","dy","wheel"}` | клавиатура и мышь для игры |
| редактор | `{"type":"select","ids":[…]}` | что выделено: рамки рисует движок |
| редактор | `{"type":"pause","on"}`, `{"type":"step"}` | пауза игры, один кадр |
| редактор | `{"type":"refresh"}` | проверить, не изменились ли файлы на диске |
| движок | `{"type":"model","name","min","max"}` | размеры прочитанной модели |
| редактор | `{"type":"change","entities":{id: запись или null}}` | изменилось или удалено |
| редактор | `{"type":"frame","eye","target","fov","width","height","grid","outline","colliders","navigation"}` | нарисуй кадр |
| движок | `{"type":"frame","width","height","offset"}` | кадр лежит в памяти с этого байта; мест два, пишутся по очереди |
| движок | `{"type":"error","text"}` или `{"type":"error","key"}` | ошибка в коде игры; key — ключ перевода |
| редактор | `{"type":"skeleton","id","clip","time"}` | кости модели объекта id в позе клипа (clip пусто — обычная поза) |
| движок | `{"type":"skeleton","id","bones":[{"name","parent","joint","at":[x,y,z],"axes":[[x],[y],[z]]}]}` | где каждый узел в мире сцены и куда смотрят его оси; parent — номер в списке, −1 — корень |
| редактор | `{"type":"bone_turn","id","clip","time","bone","start","axis","angle","gesture"}` | гизмо повернуло кость вокруг оси мира axis на angle° от начала жеста; start — Turn тогда |
| редактор | `{"type":"bone_move","id","clip","time","bone","start","shift","gesture"}` | гизмо сдвинуло кость на shift в мире; start — Place тогда |
| движок | `{"type":"bone_key","id","kind","bone","value","gesture"}` | какой ключ записать: kind — Turn (градусы) или Place |
| редактор | `{"type":"bone_reach","id","clip","time","bone","target","chain","gesture"}` | Auto IK: дотянуть кость до точки target, поворачивая chain её родителей |
| движок | `{"type":"bone_keys","id","keys":[{"bone","value"}],"gesture"}` | Turn (градусы) каждой кости цепочки |
| редактор | `{"type":"scene_tool","tool","anchor","space","snap","held","step","angle","scale_step","shown","scale"}` | ручки какого инструмента рисовать у объекта anchor: tool — move, rotate, scale или пусто; space — global, local, grid; snap и held — привязка и зажат ли Ctrl, её шаги: step, angle, scale_step; scale — во сколько раз картинка крупнее окна |
| редактор | `{"type":"scene_marks","chosen","band","names","axes","lights","cameras","hint","accent","back","text","kinds"}` | что ещё показать поверх «Сцены» (kinds — включённые галочки «Гизмо»: zones, sounds, crowds, splines, cameras): выделенные, рамка выбора [x0,y0,x1,y1] (точки окна) или null, имя, кубик осей, значки света и камер, подсказка (пусто — нет) и цвета темы |
| `thumbnail` | `{"file", "size"}` → ответ `{"type":"thumbnail","file","size","rgba": base64 RGBA или ""}` | превью модели (.glb, .gltf) или префаба для «Проекта» |
| `scene_tool` для кисти | `{"tool": "terrain", "anchor", "brush", "radius", "strength", "layer", "shape", "height"}` | кисть земли считает движок (`SceneTools/Brushes`); `tool_mouse` down несёт `additive` (Ctrl — обратная кисть); `tool_grab` → `"brush"` или `""` (мимо земли); `tool_change` → `{"lands": {id: {"Heights"|"Paint"|"Paint2": {"count": полос, "bands": {номер: полоса}}}}}` — только изменившиеся полосы, не чаще 20 раз в секунду (целые строки по ~6 МБ на каждое движение вешали редактор и раздували память) |
| `frame` `view` | `scene` / `game` / `editor`. Кадр «Сцены» узнаётся по камере редактора (`eye`) — так и в игре, где окно Game просит `scene` без камеры, а «Сцена» — `editor` с камерой |
| `tool_change` кисти леса | `{"tool": "trees", "change": {"trees": {id: строка Places}}, "gesture"}` — редактор записывает её одной отменой на мазок |
| `change` (земля) | поле Terrain `Heights`/`Paint`/`Paint2` бывает `{"$bands": полос, "bands": {номер: полоса}}` — только изменившиеся полосы; движку некуда подставить — он отвечает `land_again {"ids"}`, и редактор шлёт землю целиком |
| `stage_light` | `{"on": bool}` | режим префаба: движок держит своё солнце и небо (в префабе их нет); id записей начинаются с `__stage` |
| `scene_shapes` | `{"lines":[{"points","color","thick"}],"dots":[{"at","radius","fill","edge"}],"texts":[{"at","text","color","dx","dy"}]}` | фигуры инструмента в мире: круг кисти, линейка, зона, кости (цвета — `#aarrggbb`) |
| редактор | `{"type":"tool_mouse","kind","x","y"}` | мышь в «Сцене» (точки окна): kind — down, move, up |
| движок | `{"type":"tool_grab","handle","gesture"}` | что взяли при down: x, y, z, xy, yz, xz, all, free или пусто — мимо ручек (free тянет редактор) |
| движок | `{"type":"tool_change","tool","change","gesture"}` | что сделать с выделенным от начала жеста: change — `{"shift":[x,y,z]}` (сдвиг в мире), `{"axis":[x,y,z],"angle"}` (поворот в мире, градусы) или `{"factor":[x,y,z]}` (растяжение по своим осям); записывает редактор, одна отмена на жест |

Запуск: `PG.EditorHost <кадр>` — сцена редактора; `PG.EditorHost <кадр> --play Game.dll` — игра
(отдельный процесс, камера из сцены, в `frame` нужны только размеры); `--describe Game.dll` —
напечатать компоненты игры и их поля; `--gamepads` — следить за геймпадами; `--pganim <.anim> <.pganim>` — перевести клип Unity
в свой («Править» в окне «Анимация»).

- Кадр рисуется только по просьбе: в покое видеокарта свободна.
- Новая просьба уходит после ответа на прошлую, поэтому память никто не читает во время записи.
- Запись объекта — та же, что в `.pgscene`.
- Закрылся stdin — движок выходит. Упал движок — редактор перезапускает его до трёх раз,
  потом показывает упрощённую сцену.
