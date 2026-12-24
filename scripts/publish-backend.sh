#!/bin/sh
set -eu

cd "$(dirname "$0")/.."
mode="${1:---webui}"
case "$mode" in
  --webui|--api-only|--cocos) ;;
  *) echo "Usage: $0 [--webui|--api-only|--cocos]" >&2; exit 2 ;;
esac

rm -rf artifacts/game-api artifacts/admin-api
dotnet restore MarketEra.sln
dotnet publish src/MarketEra.Api/MarketEra.Api.csproj --configuration Release --no-restore --output artifacts/game-api
dotnet publish src/MarketEra.Admin.Api/MarketEra.Admin.Api.csproj --configuration Release --no-restore --output artifacts/admin-api

case "$mode" in
  --webui)
    cache_dir="${NPM_CONFIG_CACHE:-$PWD/.npm-cache}"
    npm --cache "$cache_dir" --prefix client/webui ci
    VITE_MARKETERA_API_URL=/api npm --prefix client/webui run build
    mkdir -p artifacts/game-api/wwwroot
    cp -R client/webui/dist/. artifacts/game-api/wwwroot/
    ;;
  --cocos)
    if [ ! -s web-build/index.html ]; then
      echo 'Missing web-build/index.html. Build or copy a complete Cocos Web export first.' >&2
      exit 1
    fi
    mkdir -p artifacts/game-api/wwwroot
    cp -R web-build/. artifacts/game-api/wwwroot/
    ;;
  --api-only) ;;
esac

if [ "$mode" != "--api-only" ]; then
  cache_dir="${NPM_CONFIG_CACHE:-$PWD/.npm-cache}"
  npm --cache "$cache_dir" --prefix client/adminui ci
  npm --prefix client/adminui run build
  mkdir -p artifacts/admin-api/wwwroot
  cp -R client/adminui/dist/. artifacts/admin-api/wwwroot/
fi
