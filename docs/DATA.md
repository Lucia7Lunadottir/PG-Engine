# Файлы данных .pgdata — наш ScriptableObject

1. Напиши класс в `Scripts` и нажми **Ctrl+B**:

   ```csharp
   public sealed class EnemyData : GameData
   {
       [Range(0, 100)] public float Health = 30;
       public string Title = "Тень";
       public PrefabLink Body;
   }
   ```

2. В «Проекте»: правая кнопка → **Новые данные (.pgdata)** → `EnemyData`.
3. Щёлкни по файлу: поля появятся в «Свойствах».
4. В компоненте заведи поле и перетащи туда файл:

   ```csharp
   public partial struct Enemy : IComponent
   {
       public DataLink<EnemyData> Stats;

       void Update()
       {
           var health = Stats.Value.Health;
       }
   }
   ```

Один файл — один экземпляр на всю игру. Правки в «Свойствах» видны прямо во время игры. Файл не выбран — работают значения
по умолчанию из класса.

Какие поля можно: `float`, `int`, `bool`, `string`, `Vector3`, `enum`, `ObjectLink`, `PrefabLink`, `DataLink<…>`. Списков пока нет.
