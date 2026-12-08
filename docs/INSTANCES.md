# Тысячи копий из кода (вместо RenderMeshIndirect)

```csharp
public static class Forest
{
    private static MeshInstances? trees;

    [System] public static void Grow(in Time time)
    {
        if (trees is not null) return;
        trees = new MeshInstances("Models/Tree.glb");

        var places = new MeshInstance[10000];
        for (int i = 0; i < places.Length; i++)
            places[i] = new MeshInstance(new Vector3(i % 100 * 3, 0, i / 100 * 3));
        trees.Set(places);
    }
}
```

Движок сам:

- не рисует тех, кто за кадром или за стеной;
- вдали берёт модель попроще;
- рисует тени;
- собирает шейдер: материал подходит любой, отдельного не нужно.

Изменилось что-то — позови `Set` снова. Убрать всё — `Dispose`. Пока список прежний, процессор на него времени не тратит.

**Свои числа у копии.** `Data` — четыре числа: цвет, возраст, сила ветра. В Shader Graph их читает нода **InstanceData**.

| | Unity | Здесь |
|---|---|---|
| буфер копий, StructuredBuffer | вручную | `Set` |
| отбор видимых, compute-шейдер | вручную | само |
| LOD и тени | вручную | само |
| шейдер с матрицами копий | вручную | любой материал |

Пока нельзя: менять копии своим compute-шейдером и сдвигать вершины по `Data` (`VertexOffset`). Физики у копий нет.
