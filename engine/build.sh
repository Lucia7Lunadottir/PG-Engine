#!/bin/sh
# Собрать движок. Первый раз долго: качаются пакеты.
set -e
cd "$(dirname "$(readlink -f "$0")")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
dotnet restore packages/Fetch.csproj -v quiet
dotnet build src/PG.EditorHost -c Release -v quiet --nologo
