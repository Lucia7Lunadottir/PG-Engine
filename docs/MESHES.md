# Меши из кода

Для процедурного мира: землю, пещеры, дороги и здания можно собирать кодом из вершин и треугольников.

```csharp
public partial struct Hill : IComponent
{
    bool made;

    void Update(ObjectLink self)
    {
        if (made) return;
        made = true;

        var mesh = new MeshData();
        mesh.SetVertices([new(0, 3, 0), new(-2, 0, -2), new(2, 0, -2), new(2, 0, 2), new(-2, 0, 2)]);
        mesh.SetTriangles([0, 1, 2, 0, 2, 3, 0, 3, 4, 0, 4, 1]);
        mesh.RecalculateNormals();
        self.MeshRenderer.SetMesh(mesh);
    }
}
```

## Что нужно знать

| Вопрос | Ответ |
|---|---|
| Где лицевая сторона треугольника | Там, откуда его вершины идут **по часовой стрелке** |
| Меш не видно, луч проходит насквозь | Он вывернут: `mesh.FlipTriangles()` |
| Нормали | `RecalculateNormals()` считает гладкие; свои — `SetNormals(…)`, по одной на вершину |
| Картинка материала | `SetUVs(…)`, по одной паре (0…1) на вершину. Без них — только цвет |
| Материал | Обычный, из `MeshRenderer`: `self.MeshRenderer.SetMaterial(Stone)` или поле `Material` в «Свойствах» |
| У объекта нет `MeshRenderer` | Он появится сам при `SetMesh` |
| Ходить по мешу | Компонент `Collider` с `Shape = Mesh` на том же объекте. Тело пересобирается при каждом `SetMesh` |
| Поменять меш | Собери `MeshData` заново (или поправь вершины) и снова `SetMesh` |
| Ошибка в данных | Сразу исключением со словами: «треугольник 0 ссылается на вершину 7, а вершин всего 4» |

## Чего пока нет

- Несколько материалов на одном меше (подмеши). Обход: по объекту на материал.
- Цвета вершин и вторые координаты картинки.
- Уровни детализации для своих мешей: движок их не упрощает.
- Узлы «Логики» для сборки меша: пока только из C#.

## Где это в движке

| Что | Файл |
|---|---|
| `MeshData` | `engine/src/PG.Game/Look/MeshData.cs` |
| `self.MeshRenderer.SetMesh` | `engine/src/PG.Game/Look/Renderer.cs` |
| общее хранилище мешей | `engine/src/PG.Core/Meshes/RuntimeMeshes.cs` |
| рисование | `ModelLoader.Runtime`, `AssetLibrary.Primitive`, `MeshView.ShowPrimitive` |
| физика | `ScenePhysics.SolidOf`, `ScenePhysics.BoxOf` |
| тест | `editor/tests/test_mesh_from_code.py` |
