#!/usr/bin/env sh
set -eu

NAME="${MARKETERA_E2E_PG_CONTAINER:-marketera-test-pg}"
PORT="${MARKETERA_E2E_PG_PORT:-54329}"
IMAGE="${MARKETERA_E2E_PG_IMAGE:-postgres:16-alpine}"

if ! docker inspect "$NAME" >/dev/null 2>&1; then
  echo "[e2e] Starting temporary Postgres container ${NAME} on port ${PORT}..."
  docker run -d --name "$NAME" \
    -e POSTGRES_USER=test \
    -e POSTGRES_PASSWORD=test \
    -e POSTGRES_DB=marketera \
    -p "${PORT}:5432" \
    "$IMAGE" >/dev/null
elif ! docker ps --filter "name=^/${NAME}$" --filter status=running -q | grep -q .; then
  echo "[e2e] Starting existing container ${NAME}..."
  docker start "$NAME" >/dev/null
else
  echo "[e2e] Reusing Postgres container ${NAME} on port ${PORT}."
fi

for _ in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15; do
  if docker exec "$NAME" pg_isready -U test -d marketera >/dev/null 2>&1; then
    break
  fi
  sleep 1
done
if ! docker exec "$NAME" pg_isready -U test -d marketera >/dev/null 2>&1; then
  echo "[e2e] Postgres in ${NAME} did not become ready in time." >&2
  exit 1
fi

export POSTGRES_HOST=127.0.0.1
export POSTGRES_PORT="$PORT"
export POSTGRES_USER=test
export POSTGRES_PASSWORD=test
export POSTGRES_DATABASE=marketera
export CI="${CI:-1}"

ROOT="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
cd "$ROOT"

if [ ! -d e2e-web/node_modules ]; then
  echo "[e2e] Installing e2e-web dependencies (use .npm-cache if global npm cache is not writable)..."
  npm install --prefix e2e-web --cache "$ROOT/.npm-cache"
fi

exec npm run test:e2e