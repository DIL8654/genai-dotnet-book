#!/usr/bin/env bash
# setup.sh: get your machine ready for the book, one step at a time.
#
#   ./setup.sh              check tools, start the stack, pull models, run the doctor
#   ./setup.sh --install    also install missing tools with Homebrew (macOS only)
#   ./setup.sh --models     only pull the models listed in models.env
#   ./setup.sh --no-start   check tools and write .env, but do not start Docker
#
# It never installs a language SDK for you and never deletes anything.
# On Windows, run it inside WSL2 (see README.md).
set -eu
cd "$(dirname "$0")"

INSTALL=0; MODELS_ONLY=0; START=1
for arg in "$@"; do
  case "$arg" in
    --install) INSTALL=1 ;;
    --models) MODELS_ONLY=1 ;;
    --no-start) START=0 ;;
    -h|--help) sed -n '2,9p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "unknown option: $arg (try --help)"; exit 2 ;;
  esac
done

step() { printf '\n==> %s\n' "$1"; }
have() { command -v "$1" >/dev/null 2>&1; }
OS=$(uname -s)

pull_models() {
  set -a; . ./models.env; set +a
  if ! have ollama; then echo "ollama is not installed, so models cannot be pulled."; return 1; fi
  for m in "$CHAT_MODEL" "$EMBED_MODEL"; do
    echo "pulling $m (skips what you already have)"
    ollama pull "$m"
  done
}

if [ "$MODELS_ONLY" = 1 ]; then pull_models; exit $?; fi

step "1/5  Settings"
if [ -f .env ]; then
  echo ".env already exists, leaving it as it is."
else
  # The repo ships the right BOOK_LANG in .env.example already.
  cp .env.example .env
  echo "created .env from .env.example"
fi

step "2/5  Tools"
if [ "$INSTALL" = 1 ]; then
  if [ "$OS" = "Darwin" ] && have brew; then
    have git    || brew install git
    have docker || brew install --cask docker
    have ollama || brew install ollama
    have node   || brew install node
  else
    echo "--install works with Homebrew on macOS only. Install the tools yourself:"
    echo "  Linux:   https://docs.docker.com/engine/install/ , https://ollama.com/download"
    echo "  Windows: use WSL2, then follow the Linux steps inside it."
  fi
fi
echo "The doctor lists anything still missing."

step "3/5  Docker stack"
if [ "$START" = 1 ]; then
  if have docker && docker info >/dev/null 2>&1; then
    docker compose pull
    docker compose up -d
    echo "started. Services need about 20 seconds before they answer."
  else
    echo "Docker is not running, so the stack was not started."
    echo "Start Docker, then run: docker compose up -d"
  fi
else
  echo "skipped (--no-start)"
fi

step "4/5  Models"
if have ollama && curl -fsS --max-time 3 "${OLLAMA_HOST:-http://localhost:11434}/api/tags" >/dev/null 2>&1; then
  pull_models
else
  echo "Ollama is not running, so models were not pulled."
  echo "Start Ollama, then run: ./setup.sh --models"
fi

step "5/5  Doctor"
sleep 5
if ./doctor.sh; then
  echo
  echo "Next: ./smoke/send-trace.sh   (sends one test trace and log through the whole stack)"
else
  echo
  echo "Some checks failed. Fix them with the hints above and run ./doctor.sh again."
  exit 1
fi
