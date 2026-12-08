# Friflo.Engine.ECS 3.6.0, исходники у нас

Откуда: https://github.com/friflo/Friflo.Engine.ECS, метка `engine-v3.6.0`. Лицензия MIT, файл `LICENSE`.

Что изменили: убрали сохранение в JSON (папка `Serialize` и её следы). Оно тянуло библиотеку Friflo.Json под LGPL. Нам оно не нужно: сцены мы храним сами.

Обновить: взять новую метку, удалить `Serialize`, `Utils/JsonUtils.cs`, `Utils/TreeUtils.cs`, `Entity/Store/DataEntities.cs` и починить места, где собираться перестало (было около пятидесяти строк).
