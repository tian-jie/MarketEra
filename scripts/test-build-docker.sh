#!/bin/sh
set -eu

root=$(cd "$(dirname "$0")/.." && pwd)
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
mkdir -p "$work/scripts" "$work/bin"
cp "$root/scripts/build-docker.sh" "$work/scripts/"
cat > "$work/bin/docker" <<'EOF'
#!/bin/sh
set -eu
test -s web-build/index.html
test "$*" = 'build -t marketera-api:local .'
touch docker-called
EOF
chmod +x "$work/bin/docker"
PATH="$work/bin:$PATH"
export PATH

if sh "$work/scripts/build-docker.sh" --use-web-build > "$work/error" 2>&1; then
  echo 'Expected missing Web export to stop the build' >&2
  exit 1
fi
grep -q 'Missing web-build/index.html' "$work/error"
test ! -e "$work/docker-called"
mkdir -p "$work/web-build"
printf '<html></html>\n' > "$work/web-build/index.html"
sh "$work/scripts/build-docker.sh" --check-web
test ! -e "$work/docker-called"
sh "$work/scripts/build-docker.sh" --use-web-build
test -f "$work/docker-called"
