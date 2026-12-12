#!/usr/bin/env bash
# doctor.sh: check that the workbench is ready. Safe to run any time; it changes nothing.
# Every line says [ok], [warn] or [fail]. A [fail] comes with the command that fixes it.
# Exit code 0 means no fails, 1 means at least one fail.
set -u
cd "$(dirname "$0")" || exit 1

# Load settings: your .env if it exists, otherwise the example.
set -a
if [ -f .env ]; then . ./.env; else . ./.env.example; fi
. ./models.env
set +a

OK=0; WARN=0; FAIL=0
ok()   { OK=$((OK + 1));     printf '  [ok]   %s\n' "$1"; }
warn() { WARN=$((WARN + 1)); printf '  [warn] %s\n         fix: %s\n' "$1" "$2"; }
fail() { FAIL=$((FAIL + 1)); printf '  [fail] %s\n         fix: %s\n' "$1" "$2"; }
section() { printf '\n%s\n' "$1"; }
have() { command -v "$1" >/dev/null 2>&1; }
major() { printf '%s' "$1" | grep -Eo '[0-9]+' | head -1; }

# Is a URL answering? (any 2xx)
http_ok() { curl -fsS --max-time 3 -o /dev/null "$1" >/dev/null 2>&1; }

check_url() {  # name, url, fix
  if http_ok "$2"; then ok "$1 answers on $2"; else fail "$1 is not answering on $2" "$3"; fi
}

section "Tools"

if have git; then ok "git $(git --version | awk '{print $3}')"; else
  fail "git is missing" "install git: https://git-scm.com/downloads"; fi

case "$BOOK_LANG" in
  dotnet)
    if have dotnet; then
      v=$(dotnet --version 2>/dev/null)
      if [ "$(major "$v")" -ge 10 ] 2>/dev/null; then ok ".NET SDK $v"; else
        fail ".NET SDK $v is older than 10" "install the .NET 10 SDK: https://dotnet.microsoft.com/download"; fi
    else
      fail ".NET SDK is missing" "install the .NET 10 SDK: https://dotnet.microsoft.com/download"
    fi ;;
  java)
    if have java; then
      v=$(java -version 2>&1 | head -1 | grep -Eo '[0-9]+(\.[0-9]+)*' | head -1)
      if [ "$(major "$v")" -ge 25 ] 2>/dev/null; then ok "Java $v"; else
        fail "Java $v is older than 25" "install JDK 25, for example Temurin: https://adoptium.net"; fi
    else
      fail "Java is missing" "install JDK 25, for example Temurin: https://adoptium.net"
    fi ;;
  *) fail "BOOK_LANG is '$BOOK_LANG' in .env" "set BOOK_LANG=dotnet or BOOK_LANG=java" ;;
esac

if have docker; then
  ok "docker $(docker --version | awk '{print $3}' | tr -d ,)"
  if docker compose version >/dev/null 2>&1; then ok "docker compose plugin"; else
    fail "docker compose plugin is missing" "install Docker Desktop, or the docker-compose-plugin package"; fi
  if docker info >/dev/null 2>&1; then ok "docker daemon is running"; else
    fail "docker is installed but not running" "start Docker Desktop, or: sudo systemctl start docker"; fi
else
  fail "docker is missing" "install Docker Desktop: https://docs.docker.com/get-docker/"
fi

if have node; then ok "node $(node --version) (for the npm shortcuts)"; else
  warn "node is missing, so 'npm run ...' shortcuts will not work" "install Node.js LTS, or run the .sh scripts directly"; fi

section "Models (Ollama)"

if have ollama; then ok "ollama is installed"; else
  fail "ollama is missing" "install it: https://ollama.com/download"; fi

tags=$(curl -fsS --max-time 3 "$OLLAMA_HOST/api/tags" 2>/dev/null)
if [ -n "$tags" ]; then
  ok "Ollama answers on $OLLAMA_HOST"
  for m in "$CHAT_MODEL" "$EMBED_MODEL"; do
    if printf '%s' "$tags" | grep -qF "\"name\":\"$m"; then ok "model $m is pulled"; else
      fail "model $m is not pulled" "ollama pull $m   (or run ./setup.sh --models)"; fi
  done
else
  fail "Ollama is not answering on $OLLAMA_HOST" "start the Ollama app, or run: ollama serve"
fi

section "Services (docker compose)"

if http_ok "http://localhost:${GRAFANA_PORT}/api/health"; then ok "Grafana is up on port ${GRAFANA_PORT}"; else
  fail "Grafana is not answering on port ${GRAFANA_PORT}" "start the stack: docker compose up -d   (then wait 20 seconds)"; fi
check_url "Prometheus" "http://localhost:${PROMETHEUS_PORT}/-/ready" "docker compose up -d prometheus"
check_url "Loki"       "http://localhost:${LOKI_PORT}/ready"          "docker compose up -d loki   (it needs about 15 seconds to start)"
check_url "Tempo"      "http://localhost:${TEMPO_PORT}/ready"         "docker compose up -d tempo   (it needs about 15 seconds to start)"

# The collector has no health page here, so ask whether it accepts an empty trace.
if curl -fsS --max-time 3 -o /dev/null -X POST -H 'Content-Type: application/json' \
     -d '{"resourceSpans":[]}' "http://localhost:${OTLP_HTTP_PORT}/v1/traces" >/dev/null 2>&1; then
  ok "OpenTelemetry Collector accepts data on port ${OTLP_HTTP_PORT}"
else
  fail "OpenTelemetry Collector is not accepting data on port ${OTLP_HTTP_PORT}" "docker compose up -d otel-collector; docker compose logs otel-collector"
fi

section "Database"

psql_q() { docker compose exec -T postgres psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc "$1" 2>/dev/null | tr -d '[:space:]'; }

if [ "$(psql_q 'SELECT extname FROM pg_extension WHERE extname = '"'"'vector'"'"'')" = "vector" ]; then
  ok "PostgreSQL is up and the pgvector extension is installed"
  if [ "$(psql_q "SELECT '[1,2,3]'::vector <-> '[1,2,4]'::vector")" = "1" ]; then
    ok "pgvector can compare vectors"
  else
    fail "pgvector is installed but a distance query failed" "docker compose logs postgres"
  fi
else
  fail "PostgreSQL with pgvector is not ready" "docker compose up -d postgres; if the data volume is old: docker compose down -v"
fi

printf '\nSummary: %d ok, %d warnings, %d failed\n' "$OK" "$WARN" "$FAIL"
if [ "$FAIL" -gt 0 ]; then
  echo "Fix the [fail] lines above, then run ./doctor.sh again."
  exit 1
fi
echo "The workbench is ready."
