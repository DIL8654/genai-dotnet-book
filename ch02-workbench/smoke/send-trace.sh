#!/usr/bin/env bash
# send-trace.sh: prove telemetry flows through the whole stack.
#
# It sends one trace and one log line, written by hand in the OpenTelemetry (OTLP) JSON format,
# to the collector. Then it asks Tempo for the trace and Loki for the log line.
# No .NET or Java is needed, so it tests the workbench alone.
set -eu
cd "$(dirname "$0")/.."
if [ -f .env ]; then set -a; . ./.env; set +a; fi

COLLECTOR=${COLLECTOR_URL:-http://localhost:${OTLP_HTTP_PORT:-4318}}
TEMPO=${TEMPO_URL:-http://localhost:${TEMPO_PORT:-3200}}
LOKI=${LOKI_URL:-http://localhost:${LOKI_PORT:-3100}}
GRAFANA=${GRAFANA_URL:-http://localhost:${GRAFANA_PORT:-3000}}
WAIT=${WAIT_SECONDS:-30}

hex() { od -An -N"$1" -tx1 /dev/urandom | tr -d ' \n'; }   # N random bytes as hex
trace_id=$(hex 16)     # 32 hex characters, as OpenTelemetry requires
span_id=$(hex 8)       # 16 hex characters
now=$(date +%s)
start="${now}000000000"            # times are nanoseconds since 1970, sent as strings
end="$((now + 1))000000000"
res='"resource":{"attributes":[{"key":"service.name","value":{"stringValue":"workbench-smoke"}}]}'
msg="hello from the workbench smoke test"

post() {  # path, body
  curl -fsS -X POST -H 'Content-Type: application/json' -d "$2" "$COLLECTOR$1" >/dev/null
}

echo "trace id: $trace_id"

post /v1/traces '{"resourceSpans":[{'"$res"',"scopeSpans":[{"scope":{"name":"workbench-smoke"},"spans":[{"traceId":"'"$trace_id"'","spanId":"'"$span_id"'","name":"hello-workbench","kind":1,"startTimeUnixNano":"'"$start"'","endTimeUnixNano":"'"$end"'","status":{"code":1}}]}]}]}'
echo "sent: 1 trace"

post /v1/logs '{"resourceLogs":[{'"$res"',"scopeLogs":[{"scope":{"name":"workbench-smoke"},"logRecords":[{"timeUnixNano":"'"$start"'","severityText":"INFO","body":{"stringValue":"'"$msg"'"},"traceId":"'"$trace_id"'","spanId":"'"$span_id"'"}]}]}]}'
echo "sent: 1 log line"

# Data is batched and stored in the background, so ask again until it shows up.
found_trace=0; found_log=0
i=0
while [ "$i" -lt "$WAIT" ]; do
  if [ "$found_trace" = 0 ] && curl -fsS -o /dev/null "$TEMPO/api/traces/$trace_id" 2>/dev/null; then
    found_trace=1; echo "found: trace in Tempo"
  fi
  if [ "$found_log" = 0 ] && curl -fsS -G "$LOKI/loki/api/v1/query_range" \
       --data-urlencode 'query={service_name="workbench-smoke"}' 2>/dev/null | grep -qF "$msg"; then
    found_log=1; echo "found: log line in Loki"
  fi
  [ "$found_trace" = 1 ] && [ "$found_log" = 1 ] && break
  i=$((i + 1)); sleep 1
done

if [ "$found_trace" = 1 ] && [ "$found_log" = 1 ]; then
  echo
  echo "Telemetry works end to end. Look at it in Grafana:"
  echo "  $GRAFANA/explore  -> choose Tempo, query type TraceQL, paste the trace id above"
  exit 0
fi
echo
[ "$found_trace" = 1 ] || echo "missing: the trace never reached Tempo. Try: docker compose logs otel-collector tempo"
[ "$found_log" = 1 ]   || echo "missing: the log line never reached Loki. Try: docker compose logs otel-collector loki"
exit 1
