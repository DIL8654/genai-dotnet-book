#!/usr/bin/env bash
# Tests for smoke/send-trace.sh. A tiny fake server plays the collector, Tempo and Loki,
# so we check that the script sends valid OTLP JSON and understands the answers.
# Needs python3 only for this test.
set -u
HERE=$(cd "$(dirname "$0")/.." && pwd)
command -v python3 >/dev/null || { echo "skipped: python3 not found"; exit 0; }

TMP=$(mktemp -d)
cat > "$TMP/fake.py" <<'PY'
import json, sys, threading
from http.server import BaseHTTPRequestHandler, HTTPServer
from urllib.parse import urlparse

state = {"trace_id": None, "log": None, "bad": []}
log_path = sys.argv[1]

class Collector(BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def do_POST(self):
        body = self.rfile.read(int(self.headers.get("Content-Length", 0)))
        try:
            doc = json.loads(body)                      # must be valid JSON
            if self.path == "/v1/traces":
                span = doc["resourceSpans"][0]["scopeSpans"][0]["spans"][0]
                assert len(span["traceId"]) == 32 and len(span["spanId"]) == 16
                assert span["startTimeUnixNano"].isdigit()
                state["trace_id"] = span["traceId"]
            elif self.path == "/v1/logs":
                rec = doc["resourceLogs"][0]["scopeLogs"][0]["logRecords"][0]
                assert rec["traceId"] == state["trace_id"]
                state["log"] = rec["body"]["stringValue"]
            else:
                raise AssertionError("unexpected path " + self.path)
        except Exception as e:
            state["bad"].append(repr(e)); self.send_response(400); self.end_headers(); return
        self.send_response(200); self.end_headers(); self.wfile.write(b"{}")

class Tempo(BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def do_GET(self):
        ok = state["trace_id"] and self.path == "/api/traces/" + state["trace_id"]
        self.send_response(200 if ok else 404); self.end_headers(); self.wfile.write(b"{}")

class Loki(BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def do_GET(self):
        p = urlparse(self.path)
        assert p.path == "/loki/api/v1/query_range"
        self.send_response(200); self.end_headers()
        self.wfile.write(json.dumps({"data": {"result": [{"values": [["1", state["log"] or ""]]}]}}).encode())

servers = []
for handler in (Collector, Tempo, Loki):
    s = HTTPServer(("127.0.0.1", 0), handler); servers.append(s)
    threading.Thread(target=s.serve_forever, daemon=True).start()
open(log_path, "w").write("%d %d %d" % tuple(s.server_port for s in servers))
threading.Event().wait()
PY
python3 "$TMP/fake.py" "$TMP/ports" & PID=$!
for _ in 1 2 3 4 5 6 7 8 9 10; do [ -s "$TMP/ports" ] && break; sleep 0.3; done
read -r C T L < "$TMP/ports"

OUT=$(COLLECTOR_URL="http://127.0.0.1:$C" TEMPO_URL="http://127.0.0.1:$T" LOKI_URL="http://127.0.0.1:$L" \
      WAIT_SECONDS=5 bash "$HERE/smoke/send-trace.sh" 2>&1); CODE=$?
kill "$PID" 2>/dev/null; wait "$PID" 2>/dev/null; rm -rf "$TMP"

fail=0
check() { if [ "$2" = 1 ]; then echo "ok   - $1"; else echo "FAIL - $1"; fail=1; fi; }
check "smoke script exits 0"              "$([ "$CODE" = 0 ] && echo 1 || echo 0)"
check "it found the trace"                "$(printf '%s' "$OUT" | grep -qF 'found: trace in Tempo' && echo 1 || echo 0)"
check "it found the log line"             "$(printf '%s' "$OUT" | grep -qF 'found: log line in Loki' && echo 1 || echo 0)"
check "it prints the success message"     "$(printf '%s' "$OUT" | grep -qF 'Telemetry works end to end' && echo 1 || echo 0)"
[ "$fail" = 0 ] || { echo "$OUT" | sed 's/^/       /'; }
exit "$fail"
