# SmartRoute AI

Organizational multi-modal parcel delivery optimization and global fleet command platform combining an autonomous **.NET 10 C# multi-agent transport simulation engine**, **ML.NET delay prediction**, **OSRM + 2-Opt TSP route optimization**, **ASP.NET Core SignalR**, **Microsoft SQL Server 2025 (Docker)**, and a 60 FPS WebGL2 **MapLibre GL JS v6 + OpenFreeMap** 3D global map in **React + Tailwind CSS**.

---

## Demo Accounts (Pre-Seeded)

| Role | Email | Password | Capabilities |
| --- | --- | --- | --- |
| **Admin** | `admin@smartroute.ai` | `Demo@1234` | Global 3D Fleet Command, Chaos Zone injector, `1x`–`50x` simulation speed, CRUD, Analytics |
| **Driver** | `driver@smartroute.ai` | `Demo@1234` | Assigned parcel manifest, 2-Opt + OSRM route optimizer, leg status controls |
| **Customer** | `customer@smartroute.ai` | `Demo@1234` | Multi-modal leg timeline, live 3D tracking map, ML.NET risk card, availability & reschedule |

Quick Demo Login buttons are available directly on the `/login` page.

---

## Linux Startup Instructions

### Quick Start (Single Command)
Run the all-in-one launcher from the project root:
```bash
./start.sh
```
This starts SQL Server 2025 (Docker), waits for port `1433`, starts the `.NET 10` API on `http://localhost:5000`, and starts the Vite frontend on `http://localhost:5173` (pressing `Ctrl+C` stops the API and frontend cleanly).

### Manual Step-by-Step Startup

### 1. Configure Environment
```bash
cp .env.example .env
# Optional: set GMAIL_SMTP_USER and GMAIL_SMTP_APP_PASSWORD in .env for real Gmail SMTP delivery.
```

### 2. Start Microsoft SQL Server 2025 (Docker)
If you see `permission denied while trying to connect to the docker API at unix:///var/run/docker.sock`, either run with `sudo` or add your user to the `docker` group once:
```bash
sudo usermod -aG docker $USER
newgrp docker
```
Then start SQL Server 2025:
```bash
docker compose up -d
docker compose ps
```
Wait until `smartroute-mssql` reports `healthy` (or run `sudo docker compose up -d`).

### 3. Run the ASP.NET Core .NET 10 Backend
```bash
cd backend/SmartRouteAI.Api
dotnet run --urls "http://localhost:5000"
```
On first startup, the backend automatically:
- Creates/migrates the `SmartRouteAI` schema in MSSQL 2025
- Seeds global Trucks, Cargo Ships, Cargo Flights, Operators, pre-cached `RouteCorridors`, and multi-modal Shipments
- Generates `ML/logistics_training_data.csv` (3,000 records) and trains `ML/delay_model.zip` (`FastTree` regression)
- Starts `TransportSimulationService` (`BackgroundService`) + SignalR `/hubs/tracking`

### 4. Run the React + Vite Frontend
```bash
cd frontend
npm install
npm run dev
```
Open [http://localhost:5173](http://localhost:5173).

---

## Verification Commands

```bash
# Backend unit + API integration tests
dotnet test backend

# Frontend production bundle check
npm run build --prefix frontend
```
