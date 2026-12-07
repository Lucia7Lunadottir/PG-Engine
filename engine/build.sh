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
dotnet build src/PG.EditorHost -c Release -v quiet --nologo
