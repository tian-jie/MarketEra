#!/usr/bin/env sh
# Runs the 5000-day / 10k-bot simulation via dotnet test (isolated PG schema per run).
set -eu

NAME="${MARKETERA_LONGRUN_PG_CONTAINER:-marketera-test-pg}"
PORT="${MARKETERA_LONGRUN_PG_PORT:-54330}"
IMAGE="${MARKETERA_E2E_PG_IMAGE:-postgres:16-alpine}"

if ! docker inspect "$NAME" >/dev/null 2>&1; then
  echo "[long-run:test] Starting Postgres container ${NAME} on port ${PORT}..."
  docker run -d --name "$NAME" \
    -e POSTGRES_USER=test \
    -e POSTGRES_PASSWORD=test \
    -e POSTGRES_DB=marketera \
    -p "${PORT}:5432" \
    "$IMAGE" >/dev/null
elif ! docker ps --filter "name=^/${NAME}$" --filter status=running -q | grep -q .; then
  docker start "$NAME" >/dev/null
fi

for _ in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15; do
  docker exec "$NAME" pg_isready -U test -d marketera >/dev/null 2>&1 && break
  sleep 1
done

ROOT="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
cd "$ROOT"

export MARKETERA_TEST_POSTGRES="Host=127.0.0.1;Port=${PORT};Database=marketera;Username=test;Password=test"
export MARKETERA_LONGRUN_DAYS="${MARKETERA_LONGRUN_DAYS:-5000}"

echo "[long-run:test] ${MARKETERA_LONGRUN_DAYS} game days, 10000 bots, resident ratio 1.3, PG ${POSTGRES_HOST:-127.0.0.1}:${PORT}"

FILTER="${MARKETERA_LONGRUN_TEST_FILTER:-TenThousandBotsFastForwardFiveThousandDays}"
exec dotnet test tests/MarketEra.Api.Tests/MarketEra.Api.Tests.csproj --filter "$FILTER" -v n