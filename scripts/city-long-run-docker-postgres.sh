#!/usr/bin/env sh
set -eu

NAME="${MARKETERA_LONGRUN_PG_CONTAINER:-marketera-longrun-pg}"
PORT="${MARKETERA_LONGRUN_PG_PORT:-54330}"
IMAGE="${MARKETERA_E2E_PG_IMAGE:-postgres:16-alpine}"

DAYS="${MARKETERA_LONGRUN_DAYS:-5000}"
BOTS="${MARKETERA_LONGRUN_BOTS:-10000}"
RATIO="${MARKETERA_LONGRUN_RESIDENT_RATIO:-1.3}"
LOG_EVERY="${MARKETERA_LONGRUN_LOG_EVERY_DAYS:-10}"

if ! docker inspect "$NAME" >/dev/null 2>&1; then
  echo "[long-run] Starting Postgres container ${NAME} on port ${PORT} (fresh volume)..."
  docker run -d --name "$NAME" \
    -e POSTGRES_USER=test \
    -e POSTGRES_PASSWORD=test \
    -e POSTGRES_DB=marketera \
    -p "${PORT}:5432" \
    "$IMAGE" >/dev/null
elif ! docker ps --filter "name=^/${NAME}$" --filter status=running -q | grep -q .; then
  echo "[long-run] Starting existing container ${NAME}..."
  docker start "$NAME" >/dev/null
else
  echo "[long-run] Reusing Postgres container ${NAME} on port ${PORT}."
fi

for _ in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15; do
  if docker exec "$NAME" pg_isready -U test -d marketera >/dev/null 2>&1; then
    break
  fi
  sleep 1
done
if ! docker exec "$NAME" pg_isready -U test -d marketera >/dev/null 2>&1; then
  echo "[long-run] Postgres in ${NAME} did not become ready in time." >&2
  exit 1
fi

RESET_FLAG=--reset
for arg in "$@"; do
  if [ "$arg" = "--no-reset" ]; then
    RESET_FLAG=--no-reset
    break
  fi
done

if [ "$RESET_FLAG" = --reset ]; then
  unset MARKETERA_LONGRUN_PG_SCHEMA
fi

export POSTGRES_HOST=127.0.0.1
export POSTGRES_PORT="$PORT"
export POSTGRES_USER=test
export POSTGRES_PASSWORD=test
export POSTGRES_DATABASE=marketera
export Living__ResetConfirmation=DELETE-MARKETERA-DATA

ROOT="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
cd "$ROOT"

echo "[long-run] Postgres ${POSTGRES_HOST}:${POSTGRES_PORT} schema ${MARKETERA_LONGRUN_PG_SCHEMA:-<auto>}"

exec dotnet run --project src/MarketEra.Api --no-launch-profile -- \
  --city-long-run \
  $RESET_FLAG \
  --days "$DAYS" \
  --bots "$BOTS" \
  --resident-ratio "$RATIO" \
  --log-every-days "$LOG_EVERY"