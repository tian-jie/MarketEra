#!/bin/sh
set -eu

PROJECT=${1:-client/creator-project}
OUTPUT=${2:-web-build}
CONFIG=${COCOS_BUILD_CONFIG:-}

if [ ! -f "$PROJECT/project.json" ] && [ ! -f "$PROJECT/settings/project.json" ] &&
   { [ ! -f "$PROJECT/package.json" ] || [ ! -d "$PROJECT/assets" ] || [ ! -d "$PROJECT/settings" ]; }; then
  echo "Cocos project not found: $PROJECT" >&2
  exit 1
fi

COCOS_BIN=${COCOS_CREATOR_BIN:-}
if [ -z "$COCOS_BIN" ]; then
  COCOS_BIN=$(find /Applications/CocosCreator -type f -path '*/Contents/MacOS/CocosCreator' 2>/dev/null | sort -V | tail -n 1)
fi
if [ -z "$COCOS_BIN" ] || [ ! -x "$COCOS_BIN" ]; then
  echo "Cocos Creator executable not found. Set COCOS_CREATOR_BIN." >&2
  exit 1
fi

rm -rf "$OUTPUT"
mkdir -p "$OUTPUT"

if [ -n "$CONFIG" ]; then
  if [ ! -f "$CONFIG" ]; then
    echo "Cocos build config not found: $CONFIG" >&2
    exit 1
  fi
  CONFIG=$(cd "$(dirname "$CONFIG")" && pwd)/$(basename "$CONFIG")
  set +e
  "$COCOS_BIN" --project "$(cd "$PROJECT" && pwd)" --build "configPath=$CONFIG"
  status=$?
  set -e
else
  set +e
  "$COCOS_BIN" --project "$(cd "$PROJECT" && pwd)" --build "platform=web-mobile;debug=false;md5Cache=true;buildPath=project://build;outputName=web-mobile"
  status=$?
  set -e
fi

if [ "$status" -ne 36 ]; then
  echo "Cocos build failed with exit code $status." >&2
  exit 1
fi

SOURCE="$PROJECT/build/web-mobile"
if [ ! -f "$SOURCE/index.html" ]; then
  SOURCE=$(find "$PROJECT/build" -name index.html -print -quit | sed 's#/index\.html$##')
fi
if [ -z "$SOURCE" ] || [ ! -f "$SOURCE/index.html" ]; then
  echo "Cocos build did not produce an index.html." >&2
  exit 1
fi

cp -R "$SOURCE/." "$OUTPUT/"

if [ ! -f "$OUTPUT/index.html" ]; then
  echo "Cocos web output validation failed: index.html missing." >&2
  exit 1
fi

printf 'Cocos Web build copied to %s\n' "$OUTPUT"
