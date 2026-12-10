# SmartRoute AI — Free Render.com Deployment Guide

This guide deploys **SmartRoute AI** on **Render.com's Free Tier** (`$0/month`, no AWS account required) as a single combined container (`Dockerfile.render`) serving:
- React + Vite production frontend (`wwwroot/`)
- ASP.NET Core **.NET 10** REST API + SignalR (`/hubs/tracking`)
- **ML.NET** delay prediction + 320-agent fleet simulation
- Built-in **SQLite** database (automatically initialized and seeded on startup)

**Live Deployment:** https://smartroute-ai-qxu9.onrender.com

> **Free Tier Notes:**
> - Render Free Web Services have **512 MB RAM** (`DOTNET_GCHeapHardLimit` is pre-configured to `0x19000000` / 400 MiB in `render.yaml`).
> - Free instances sleep after **15 minutes of inactivity** (first request wakes up in ~50 seconds) and use ephemeral storage, so seeded demo accounts and shipments reset on cold restarts.

---

## 1. Push This Project to GitHub
If deploying from your own fork/repository:
```bash
git init
git add .
git commit -m "Deploy SmartRoute AI with input validations and Render config"
git branch -M main
git remote add origin https://github.com/<YOUR_USERNAME>/smartroute-ai.git
git push -u origin main
```

---

## 2. Deploy on Render (1-Click Blueprint)
1. Sign up / log in at [dashboard.render.com](https://dashboard.render.com/) with GitHub.
2. Click **New +** → **Blueprint**.
3. Select your `smartroute-ai` GitHub repository.
4. Render automatically detects `render.yaml` at the root (no manual environment variables are required).
5. Click **Apply** and wait for Docker to build `Dockerfile.render` and pass `/api/health`.
6. Open your live `.onrender.com` URL!

---

## 3. Demo Accounts
- **Admin**: `admin@smartroute.ai` / `Demo@1234`
- **Driver**: `driver@smartroute.ai` / `Demo@1234`
- **Customer**: `customer@smartroute.ai` / `Demo@1234`
