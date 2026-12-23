# Пульт для агентов

Пока редактор открыт, им можно управлять: `./pgctl help` покажет команды.

```
./pgctl status
./pgctl scene
./pgctl create preset=cube name=Box position=[0,1,0]
./pgctl set id=… component=RigidBody field=Mass value=5
./pgctl play
./pgctl console
./pgctl screenshot what=game
./pgctl press keys=Key/W seconds=2      # подержать клавиши в идущей игре
./pgctl move_mouse seconds=8 per_second=1000   # водить мышью над окном игры, как рукой (обзор камерой)
./pgctl look dx=0 dy=-300                     # повернуть взгляд мышью один раз (dy < 0 — вверх)
./pgctl game_frames                         # кадры окна игры: пришло, нарисовано, самый долгий перерыв
./pgctl input_state                     # что игра получила: кнопки и значения действий
./pgctl show_tab name=profiler          # открыть вкладку (profiler, console, project…; game и scene — середина)
./pgctl profiler_recent count=10        # последние отчёты профайлера, не отбирая их у окна: замер кадра (dev/WORKING.md «Замер»)
```

Для агентов с MCP (Claude Code и другие): `claude mcp add pg-engine -- "<папка проекта>/pgctl" mcp`

## Правила для агентов

- Сначала `status` и `scene`: человек может работать в редакторе прямо сейчас.
- Правки видны человеку в «Консоли» (🤖) и отменяются Ctrl+Z. Не отменяй чужое: `undo` отменяет последнее
  действие, даже если его сделал человек.
- `save`, `play`, `delete` — только если человек об этом просил.
- Не править файлы открытой сцены на диске: редактор о них не узнает. Править через пульт.

## Устройство

Локальный сокет в `XDG_RUNTIME_DIR`, доступен только этому пользователю, в сеть не смотрит. Новая команда —
метод с `@command` в `editor/pg_editor/app/remote_commands.py`.
