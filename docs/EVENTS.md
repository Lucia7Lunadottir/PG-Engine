# События (как UnityEvent)

```csharp
public partial struct Button3D : IComponent
{
    public GameEvent OnPressed;

    void OnTriggerEnter() => OnPressed.Invoke();
}

public partial struct Door3D : IComponent
{
    public bool IsOpen;

    public void Open() => IsOpen = true;            // любой public-метод можно выбрать в событии
    public void Damage(float power) { }
}
```

Ctrl+B. У объекта с `Button3D` в «Свойствах» появится `OnPressed`: нажми **＋ Что вызвать**, перетащи дверь, выбери `Door3D.Open`.

Методу можно передать одно значение: число, галочку, строку или объект. Параметр `ObjectLink self` — сам объект двери.

Без кода есть `Object.Destroy`, `Object.LoadScene`, `Animator.SetTrigger`, `Animator.Play`.
`GameObject.SetActive` (галочка — включить или выключить) открывает и закрывает панели, как в Unity; работает и с объектом,
выключенным в сцене с самого начала.

Вызовы выполняются в конце кадра по одному. Подписаться из кода: `OnPressed.AddListener(() => …)`.
