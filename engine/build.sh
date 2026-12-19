#!/bin/sh
# Собрать движок. Первый раз долго: качаются пакеты.
set -e
cd "$(dirname "$(readlink -f "$0")")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
# физика: Box3D на C
generator=""; command -v ninja >/dev/null && generator="-G Ninja"
cmake -S native -B native/build $generator >/dev/null
cmake --build native/build >/dev/null
dotnet restore packages/Fetch.csproj -v quiet
dotnet build src/PG.EditorHost -c Release -v quiet --nologo -nodeReuse:false     # без этого после сборки висят процессы MSBuild (18.12: 13,5 ГБ памяти)
# встроенные узлы «Логики» (методы с [LogicNode] в PG.Game/Logic/Nodes) → описание для редактора; руками не править
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --nodes ../editor/pg_editor/data/generated/builtin_nodes.json
# встроенные компоненты (struct с [AddComponentMenu]) → поля «Свойств» для редактора; руками не править
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --components ../editor/pg_editor/data/generated/components.json
# виды ассетов (struct с IAssetLink: TimelineLink, SceneLink…) → для «Логики» и событий редактора; руками не править
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --assets ../editor/pg_editor/data/generated/assets.json
# группы меню «Добавить компонент» ([AddComponentMenu("render")]) → для редактора; руками не править
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --groups ../editor/pg_editor/data/generated/component_groups.json
# страницы настроек ([SettingsPage]: материал, модель, проект) → поля «Свойств»; руками не править
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --settings ../editor/pg_editor/data/generated/settings.json
# что добавляется вместе с компонентом ([RequireComponent]) и готовые формы с размерами → для редактора; руками не править
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --needs ../editor/pg_editor/data/generated/component_needs.json
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --meshes ../editor/pg_editor/data/generated/meshes.json
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --presets ../editor/pg_editor/data/generated/component_presets.json
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --controls ../editor/pg_editor/data/generated/input_controls.json
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --constructs ../editor/pg_editor/data/generated/logic_constructs.json
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --graph-nodes shader ../editor/pg_editor/data/generated/shader_nodes.json
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --graph-nodes vfx ../editor/pg_editor/data/generated/vfx_nodes.json
dotnet src/PG.EditorHost/bin/Release/net10.0/linux-x64/PG.EditorHost.dll --graph-kinds ../editor/pg_editor/data/generated/graph_kinds.json
