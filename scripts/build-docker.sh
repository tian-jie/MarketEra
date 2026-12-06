#!/bin/sh
set -eu

cd "$(dirname "$0")/.."
case "${1:-}" in
  --check-web|--use-web-build) ;;
  *) sh scripts/build-cocos-web.sh "${1:-${COCOS_PROJECT_PATH:-client/creator-project}}" web-build ;;
esac

if [ ! -s web-build/index.html ]; then
  echo 'Missing web-build/index.html. Export Cocos Web Mobile and copy the entire output into web-build/, or run sh scripts/build-docker.sh with your Creator project path.' >&2
  exit 1
fi

if [ "${1:-}" != --check-web ]; then
  exec docker build -t marketera-api:local .
fi
