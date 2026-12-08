#!/bin/sh
# Собрать движок для Windows, сидя на Linux. Нужен mingw-w64. Готовое — engine/src/PG.EditorHost/bin/Release/net10.0/win-x64
set -e
cd "$(dirname "$(readlink -f "$0")")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
cmake -S native -B native/build-win -DCMAKE_SYSTEM_NAME=Windows -DCMAKE_C_COMPILER=x86_64-w64-mingw32-gcc -DCMAKE_CXX_COMPILER=x86_64-w64-mingw32-g++ >/dev/null
cmake --build native/build-win >/dev/null
dotnet build src/PG.EditorHost -c Release -r win-x64 -v quiet --nologo
