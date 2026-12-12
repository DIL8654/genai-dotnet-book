#!/usr/bin/env bash
# Tests for doctor.sh. No Docker, Ollama or SDK needed: each tool is replaced by a tiny fake
# placed first on PATH, so we can check how the doctor reacts when things are fine or broken.
set -u
HERE=$(cd "$(dirname "$0")/.." && pwd)
PASS=0; FAILED=0

make_fakes() {  # dir
  d=$1; mkdir -p "$d"
  mk() { printf '#!/usr/bin/env bash\n%s\n' "$2" > "$d/$1"; chmod +x "$d/$1"; }
  mk git    'echo "git version 2.50.0"'
  mk node   'echo v22.0.0'
  mk dotnet 'echo "${FAKE_DOTNET:-10.0.100}"'
  mk java   'echo "openjdk version \"${FAKE_JAVA:-25.0.1}\" 2025-10-21" >&2'
  mk ollama 'echo "ollama version 0.20.0"'
  mk docker 'case "$*" in
    "--version") echo "Docker version 29.0.0, build abc";;
    "compose version") echo "Docker Compose version v2.40.0";;
    "info") [ "${FAKE_DOCKER_DOWN:-0}" = 1 ] && exit 1; echo ok;;
    *"pg_extension"*) [ "${FAKE_NO_PG:-0}" = 1 ] && exit 1; echo vector;;
    *"<->"*) echo 1;;
  esac'
  mk curl 'url=""; for a in "$@"; do url="$a"; done
    for down in ${FAKE_DOWN:-}; do case "$url" in *"$down"*) exit 22;; esac; done
    case "$url" in
      */api/tags) m=${FAKE_MODELS:-}; [ -n "$m" ] || m="{\"name\":\"gemma3:4b\"},{\"name\":\"nomic-embed-text:latest\"}"
                  echo "{\"models\":[$m]}";;
    esac
    exit 0'
}

run_doctor() {  # lang ; env vars set by caller
  tmp=$(mktemp -d); make_fakes "$tmp/bin"
  cp -r "$HERE"/. "$tmp/wb"
  printf 'BOOK_LANG=%s\n' "$1" > "$tmp/wb/.env"
  sed -e '/^BOOK_LANG/d' "$HERE/.env.example" >> "$tmp/wb/.env"
  OUT=$(cd "$tmp/wb" && PATH="$tmp/bin:/usr/bin:/bin" bash ./doctor.sh 2>&1); CODE=$?
  rm -rf "$tmp"
}

expect() {  # name, condition result
  if [ "$2" = 1 ]; then PASS=$((PASS + 1)); echo "ok   - $1"; else FAILED=$((FAILED + 1)); echo "FAIL - $1"; echo "$OUT" | sed 's/^/       /'; fi
}
has() { printf '%s' "$OUT" | grep -qF "$1" && echo 1 || echo 0; }

# 1. Everything fine, .NET book
export FAKE_DOWN=""; run_doctor dotnet
expect "all good: exit code 0"              "$([ "$CODE" = 0 ] && echo 1 || echo 0)"
expect "all good: reports .NET SDK"         "$(has '[ok]   .NET SDK 10.0.100')"
expect "all good: reports pgvector"         "$(has 'pgvector can compare vectors')"
expect "all good: ends with ready line"     "$(has 'The workbench is ready.')"

# 2. Everything fine, Java book
run_doctor java
expect "java book: exit code 0"             "$([ "$CODE" = 0 ] && echo 1 || echo 0)"
expect "java book: reports Java 25"         "$(has '[ok]   Java 25.0.1')"

# 3. Old .NET
FAKE_DOTNET=9.0.300 run_doctor dotnet
expect "old .NET: fails with fix"           "$(has '.NET SDK 9.0.300 is older than 10')"
expect "old .NET: exit code 1"              "$([ "$CODE" = 1 ] && echo 1 || echo 0)"

# 4. Old Java
FAKE_JAVA=21.0.5 run_doctor java
expect "old Java: fails with fix"           "$(has 'Java 21.0.5 is older than 25')"

# 5. Embedding model missing
FAKE_MODELS='{"name":"gemma3:4b"}' run_doctor dotnet
expect "missing model: names the model"     "$(has 'model nomic-embed-text is not pulled')"
expect "missing model: gives pull command"  "$(has 'ollama pull nomic-embed-text')"

# 6. Ollama down
FAKE_DOWN="/api/tags" run_doctor dotnet
expect "ollama down: says so"               "$(has 'Ollama is not answering')"

# 7. Grafana down
FAKE_DOWN="/api/health" run_doctor dotnet
expect "grafana down: says so"              "$(has 'Grafana is not answering')"

# 8. Docker daemon not running
FAKE_DOCKER_DOWN=1 run_doctor dotnet
expect "docker stopped: says so"            "$(has 'docker is installed but not running')"

# 9. Postgres without pgvector
FAKE_NO_PG=1 run_doctor dotnet
expect "no pgvector: says so"               "$(has 'PostgreSQL with pgvector is not ready')"

# 10. Bad BOOK_LANG
run_doctor cobol
expect "bad BOOK_LANG: says so"             "$(has "BOOK_LANG is 'cobol'")"

echo; echo "$PASS passed, $FAILED failed"
[ "$FAILED" = 0 ]
