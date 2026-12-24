#!/bin/sh
set -eu

cd "$(dirname "$0")/.."
node --check scripts/dev-admin.mjs
node scripts/dev-admin.mjs --dry-run >/dev/null
grep -Fq '"dev:admin"' package.json
grep -Fq '"publish:backends"' package.json
grep -Fq '"docker:game"' package.json
grep -Fq '"docker:admin"' package.json
grep -Fq '"deploy:compose"' package.json
sh scripts/publish-backend.sh --api-only
test ! -e artifacts/game-api/wwwroot/index.html
test ! -e artifacts/admin-api/wwwroot/index.html
sh scripts/publish-backend.sh
test -s artifacts/game-api/wwwroot/index.html
test -s artifacts/admin-api/wwwroot/index.html
if grep -R -q 'tdesign\.gtimg\.com\|https://tdesign' artifacts/admin-api/wwwroot; then
  echo 'Admin publish contains a remote TDesign resource.' >&2
  exit 1
fi
grep -Fq 'location /admin' deploy/nginx.marketera.conf
grep -Fq 'location /api/' deploy/nginx.marketera.conf
grep -Fq 'proxy_pass http://127.0.0.1:5000/;' deploy/nginx.marketera.conf
grep -Fq 'proxy_set_header Upgrade $http_upgrade' deploy/nginx.marketera.conf
grep -Fq 'location /internal/admin/' deploy/nginx.marketera.conf
grep -Fq 'ws: true' client/webui/vite.config.ts
grep -Fq "path.slice('/api'.length)" client/webui/vite.config.ts
