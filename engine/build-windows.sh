#!/bin/sh
# Собрать движок для Windows, сидя на Linux. Нужен mingw-w64. Готовое — engine/src/PG.EditorHost/bin/Release/net10.0/win-x64
set -e
cd "$(dirname "$(readlink -f "$0")")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
./build-native-windows.sh
dotnet build src/PG.EditorHost -c Release -r win-x64 -v quiet --nologo -nodeReuse:false     # без этого после сборки висят процессы MSBuild (18.12: 13,5 ГБ памяти)
