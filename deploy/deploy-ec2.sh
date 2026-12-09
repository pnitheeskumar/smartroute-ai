#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT_DIR"

if [[ ! -f ".env" ]]; then
  echo "ERROR: .env file not found in $ROOT_DIR." >&2
  echo "Copy .env.prod.example to .env and set SA_PASSWORD, JWT_SECRET, and FRONTEND_URL first." >&2
  exit 1
fi

set -a
# shellcheck disable=SC1091
source ".env"
set +a

if [[ "${SA_PASSWORD:-}" == CHANGE_ME* || "${JWT_SECRET:-}" == CHANGE_ME* ]]; then
  echo "ERROR: Default placeholder secrets detected in .env. Please update SA_PASSWORD and JWT_SECRET." >&2
  exit 1
fi

COMPOSE="docker compose -f docker-compose.prod.yml"
if ! docker info >/dev/null 2>&1; then
  COMPOSE="sudo docker compose -f docker-compose.prod.yml"
fi

echo "[1/3] Building and starting SmartRoute AI production stack..."
$COMPOSE up -d --build --remove-orphans

WEB_PORT="${WEB_PORT:-80}"
echo "[2/3] Waiting for SmartRoute AI health endpoint on port ${WEB_PORT}..."
for i in $(seq 1 45); do
  if curl -fsS "http://127.0.0.1:${WEB_PORT}/api/health" >/dev/null 2>&1; then
    echo "      Healthy: http://127.0.0.1:${WEB_PORT}/api/health"
    break
  fi
  if [[ "$i" -eq 45 ]]; then
    echo "ERROR: Timed out waiting for API health check. Recent logs:" >&2
    $COMPOSE logs --tail=80 api mssql >&2
    exit 1
  fi
  sleep 3
done

echo "[3/3] Pruning dangling Docker images..."
if docker info >/dev/null 2>&1; then
  docker image prune -f >/dev/null 2>&1 || true
else
  sudo docker image prune -f >/dev/null 2>&1 || true
fi

$COMPOSE ps
echo "Deployment succeeded."
