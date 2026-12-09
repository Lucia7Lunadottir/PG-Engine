# Timeline

Катсцены, ролики, постановка: всё по времени, как Timeline в Unity.

## Как начать

1. «Проект» → правая кнопка → **Новый Timeline**. Файл `.pgtimeline` откроется в окне **Timeline** (внизу, рядом с «Анимацией»).
2. Выдели объект в сцене и нажми **+** → вид дорожки. Дорожка будет для этого объекта.
3. Двойной щелчок по дорожке — новый клип. Его таскают за середину и тянут за края; края прилипают к бегунку и к соседям.
4. Справа — «Свойства» выбранного клипа, ключа или дорожки (щелчок по имени дорожки).
5. Бегунок двигают по линейке: сцена сразу показывает этот момент. Пробел — играть.
6. Объекту, который должен проигрывать Timeline, — компонент **Director** с этим файлом.

Ctrl+Z, Ctrl+Shift+Z — отмена и возврат. Delete — удалить клип. Ctrl+колесо — масштаб, колесо — прокрутка.
Файл сохраняется сам после каждой правки.

## Дорожки

| Вид | Что делает |
|---|---|
| **Animation** | Клипы анимации. Где клипы перекрываются, они плавно смешиваются. Объект без костей клип двигает целиком. |
| **Audio** | Звуки: громкость, с какой секунды файла, группа микшера, звук из объекта (`spatial`). Перекрытие — плавный переход. |
| **Text** | Реплики: кто говорит и что. Пустое `element` — встроенные субтитры внизу экрана, иначе — элемент интерфейса (`#subtitle`). Текст может быть ключом перевода. |
| **Tween** | Перемещение, поворот, масштаб: куда (или к объекту `toObject`), по какой кривой (`ease`). `relative` — «вдобавок к началу». |
| **Property** | Любое поле по ключам: `Light.Intensity`, `Material.Color`, `VolumetricFog.Density`, поля своих скриптов. Кривая между ключами — `ease`. |
| **Particles**, **Vfx** | Эффект идёт, пока идёт клип. `burst` — сколько частиц разом в начале; у VFX — `event` в начале. |
| **Activation** | Объект включён только во время клипов. |
| **Signal** | В эту секунду вызвать метод объекта (`Door.Open`), как событие в «Свойствах». |

`blendIn`, `blendOut` — плавное появление и уход клипа (видно как диагональ на его краях).
Кривые: `Linear`, `InOutSine`, `OutCubic`, `OutBack` (с перелётом), `OutElastic`, `OutBounce` и ещё двадцать, как в DOTween.

В окне редактора видны позы, поля, Tween и включение объектов. Звук, частицы, субтитры и сигналы — только в игре.

## Director

| Поле | |
|---|---|
| `Timeline` | файл `.pgtimeline` |
| `PlayOnAwake` | играть сразу при старте |
| `Wrap` | `Hold` — в конце стоять на последнем кадре, `Loop` — по кругу, `None` — в конце остановиться и всё отпустить |
| `Speed` | скорость; отрицательная — назад |

Дорожка без объекта играет на объекте самого Director.

## Из кода

```csharp
public partial struct Cutscene : IComponent
{
    public ObjectLink Door;

    void Update(ObjectLink self, in GameInput input)
    {
        if (input.Jump.Pressed) self.Director.Play();
        if (self.Director.Time > 5) self.Director.Pause();
    }
}
```

`Play()`, `Pause()`, `Stop()` (в начало и всё вернуть), `Time` (прочитать или перемотать), `Length`, `IsPlaying`, `Speed`.

## Формат файла

```json
{"format": 1, "length": 10, "tracks": [
  {"id": "a1", "type": "Animation", "name": "Пони", "target": "<id объекта>", "muted": false,
   "clips": [{"start": 0, "length": 3, "clip": "Animations/Walk.anim", "offset": 0, "speed": 1, "loop": true, "blendIn": 0, "blendOut": 0.3}]},
  {"id": "p1", "type": "Property", "target": "<id>", "field": "Light.Intensity",
   "keys": [{"time": 0, "value": [1, 0, 0], "ease": "Smooth"}]},
  {"id": "s1", "type": "Signal", "signals": [{"time": 2, "target": "<id>", "method": "Door.Open", "argument": ""}]}
]}
```

Незнакомые виды дорожек пропускаются: файл из новой версии не ломает старую.
Код: `engine/src/PG.Core/Timeline` (формат и расчёт), `engine/src/PG.EditorHost/Timeline` (проигрывание),
`editor/pg_editor/panels/timeline`, `editor/pg_editor/widgets/timeline_view.py` (окно).
