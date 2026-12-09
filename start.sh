#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BACKEND_DIR="$ROOT_DIR/backend/SmartRouteAI.Api"
FRONTEND_DIR="$ROOT_DIR/frontend"
LOG_DIR="$ROOT_DIR/.logs"
mkdir -p "$LOG_DIR"

BACKEND_PID=""
FRONTEND_PID=""

cleanup() {
  echo ""
  echo "Stopping SmartRoute AI services..."
  if [[ -n "$FRONTEND_PID" ]] && kill -0 "$FRONTEND_PID" 2>/dev/null; then
    kill "$FRONTEND_PID" 2>/dev/null || true
  fi
  if [[ -n "$BACKEND_PID" ]] && kill -0 "$BACKEND_PID" 2>/dev/null; then
    kill "$BACKEND_PID" 2>/dev/null || true
  fi
  wait 2>/dev/null || true
  echo "Stopped. (MSSQL container remains running; stop with: docker compose down)"
}
trap cleanup INT TERM EXIT

cd "$ROOT_DIR"

if [[ ! -f "$ROOT_DIR/.env" && -f "$ROOT_DIR/.env.example" ]]; then
  echo "[1/4] Creating .env from .env.example..."
  cp "$ROOT_DIR/.env.example" "$ROOT_DIR/.env"
fi

echo "[1/4] Starting Microsoft SQL Server 2025 container..."
COMPOSE_CMD="docker compose"
if ! docker info >/dev/null 2>&1; then
  echo "      Docker socket requires elevated permissions; using sudo docker compose..."
  COMPOSE_CMD="sudo docker compose"
fi
$COMPOSE_CMD up -d

echo "[2/4] Waiting for SQL Server 2025 to accept connections on localhost:1433..."
for i in $(seq 1 45); do
  if (echo >/dev/tcp/127.0.0.1/1433) >/dev/null 2>&1; then
    echo "      SQL Server port 1433 is open."
    break
  fi
  if [[ "$i" -eq 45 ]]; then
    echo "ERROR: Timed out waiting for SQL Server on localhost:1433." >&2
    exit 1
  fi
  sleep 2
done

echo "[3/4] Starting ASP.NET Core (.NET 10) backend on http://localhost:5000..."
if (echo >/dev/tcp/127.0.0.1/5000) >/dev/null 2>&1; then
  echo "      Port 5000 is already in use; assuming backend is running."
else
  (
    cd "$BACKEND_DIR"
    exec dotnet run --urls "http://localhost:5000"
  ) >"$LOG_DIR/backend.log" 2>&1 &
  BACKEND_PID=$!

  for i in $(seq 1 45); do
    if curl -fsS http://localhost:5000/api/health >/dev/null 2>&1; then
      echo "      Backend healthy at http://localhost:5000/api/health"
      break
    fi
    if ! kill -0 "$BACKEND_PID" 2>/dev/null; then
      echo "ERROR: Backend exited unexpectedly. Check $LOG_DIR/backend.log:" >&2
      tail -n 30 "$LOG_DIR/backend.log" >&2
      exit 1
    fi
    if [[ "$i" -eq 45 ]]; then
      echo "ERROR: Timed out waiting for backend health endpoint. Check $LOG_DIR/backend.log" >&2
      exit 1
    fi
    sleep 2
  done
fi

echo "[4/4] Starting React (Vite) frontend on http://localhost:5173..."
if [[ ! -d "$FRONTEND_DIR/node_modules" ]]; then
  echo "      Installing frontend dependencies..."
  npm install --prefix "$FRONTEND_DIR"
fi

if (echo >/dev/tcp/127.0.0.1/5173) >/dev/null 2>&1; then
  echo "      Port 5173 is already in use; assuming frontend is running."
else
  npm run dev --prefix "$FRONTEND_DIR" >"$LOG_DIR/frontend.log" 2>&1 &
  FRONTEND_PID=$!
  for i in $(seq 1 20); do
    if curl -fsS http://localhost:5173 >/dev/null 2>&1; then
      break
    fi
    sleep 1
  done
fi

echo ""
echo "================================================================"
echo " SmartRoute AI is running!"
echo "   Frontend : http://localhost:5173"
echo "   Backend  : http://localhost:5000"
echo "   Logs     : $LOG_DIR/backend.log & $LOG_DIR/frontend.log"
echo "   Demo     : admin@smartroute.ai | driver@smartroute.ai | customer@smartroute.ai"
echo "              Password: Demo@1234 (or use Quick Demo Login buttons)"
if [[ -n "$BACKEND_PID" || -n "$FRONTEND_PID" ]]; then
  echo " Press Ctrl+C to stop backend and frontend."
  echo "================================================================"
  echo ""
  wait
else
  echo " Both services were already running."
  echo "================================================================"
fi
