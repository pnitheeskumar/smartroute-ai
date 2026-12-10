# SmartRoute AI

Organizational multi-modal parcel delivery optimization and global fleet command platform combining an autonomous **.NET 10 C# multi-agent transport simulation engine**, **ML.NET delay prediction**, **OSRM + 2-Opt TSP route optimization**, **ASP.NET Core SignalR**, **SQL Server 2025 / SQLite**, and a 60 FPS WebGL2 **MapLibre GL JS v6 + OpenFreeMap** 3D global map in **React + Tailwind CSS**.

**Live Demo (Render Free Tier):** https://smartroute-ai-qxu9.onrender.com  
**API Health:** https://smartroute-ai-qxu9.onrender.com/api/health · **API Docs:** https://smartroute-ai-qxu9.onrender.com/api/docs

---

## Demo Accounts (Pre-Seeded)

| Role | Email | Password | Capabilities |
| --- | --- | --- | --- |
| **Admin** | `admin@smartroute.ai` | `Demo@1234` | Global 3D Fleet Command, Chaos Zone injector, `1x`–`50x` simulation speed, CRUD, Analytics |
| **Driver** | `driver@smartroute.ai` | `Demo@1234` | Assigned parcel manifest, 2-Opt + OSRM route optimizer, leg status controls |
| **Customer** | `customer@smartroute.ai` | `Demo@1234` | Multi-modal leg timeline, live 3D tracking map, ML.NET risk card, availability & reschedule |

Quick Demo Login buttons are available directly on `/login`, and public zero-PII parcel tracking is available at `/track/SR-2026-8841`.

---

## Input & Validation Safeguards

- **Backend API Validation** (`Services/InputValidation.cs`, `Models/Dtos.cs`, `Program.cs`):
  - Enforces non-blank text bounds, email format, password complexity (6–100 chars, letter + digit, no edge spaces), allowed role/status/mode enums, coordinate bounds (`Lat` `[-90, 90]`, `Lng` `[-180, 180]`), positive cargo weights, valid tracking IDs/callsigns, future reschedule dates, and distinct leg origin/destination endpoints.
  - Returns consistent `400 BadRequest` responses with `{ message, errors }`.
- **Frontend Form Validation** (`frontend/src/utils/validation.js`):
  - Client-side validation and inline error feedback across Auth (`Login`, `Register`, `ForgotPassword`), Customer tracking & rescheduling, Admin shipment/operator/transport modals, and Driver shift/POD/delay forms.

---

## Local Startup

### Option A: Windows Quick Start (SQLite fallback)
Double-click `run.bat` or run it from a terminal:
```bat
run.bat
```
- Backend API: `http://localhost:5000`
- Frontend App: `http://localhost:5173`

### Option B: Linux Quick Start (SQL Server 2025 Docker)
```bash
./start.sh
```
This starts SQL Server 2025 via `docker-compose.yml`, waits for port `1433`, runs the `.NET 10` API on `http://localhost:5000`, and starts the Vite dev server on `http://localhost:5173`.

### Option C: Local Production Stack (Docker Compose)
```bash
cp .env.prod.example .env
# Replace SA_PASSWORD and JWT_SECRET in .env
docker compose -f docker-compose.prod.yml up -d --build
```
Open `http://localhost` (Nginx serves the React build and proxies `/api/`, `/openapi/`, and `/hubs/` to the `.NET 10` API + SQL Server 2025).

### Android / Capacitor Build
- Run `.\build-android.ps1` to build the frontend and sync `frontend/android`.
- Run `.\start-mobile-backend.ps1` to bind the backend to `0.0.0.0:5000` for Android Emulator (`10.0.2.2:5000`) or LAN devices.

---

## Cloud Deployment

- **Render.com Free Tier (Single Container + SQLite):** See [docs/RENDER_FREE_DEPLOYMENT.md](docs/RENDER_FREE_DEPLOYMENT.md) (`render.yaml` + `Dockerfile.render`).
- **AWS EC2 / Ubuntu VPS (Docker Compose + SQL Server 2025):** See [docs/AWS_DOCKER_DEPLOYMENT.md](docs/AWS_DOCKER_DEPLOYMENT.md) (`docker-compose.prod.yml` + `deploy/`).

---

## Verification Commands

```bash
# Backend unit, API integration & input validation tests (14 tests)
dotnet test backend

# Frontend validation unit tests (7 tests)
npm test --prefix frontend

# Frontend production bundle check
npm run build --prefix frontend
```
