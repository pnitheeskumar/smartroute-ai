# SmartRoute AI — Free Render.com Deployment Guide

This guide deploys **SmartRoute AI** on **Render.com's Free Tier** (`$0/month`, no AWS account required) as a single combined container (`Dockerfile.render`) serving:
- React + Vite production frontend (`wwwroot/`)
- ASP.NET Core **.NET 10** REST API + SignalR (`/hubs/tracking`)
- **ML.NET** delay prediction + 320-agent fleet simulation
- Built-in **SQLite** database (automatically initialized and seeded on startup)

> **Free Tier Notes:**
> - Render Free Web Services have **512 MB RAM** (`DOTNET_GCHeapHardLimit` is pre-configured to 400 MiB in `render.yaml`).
> - Free instances sleep after **15 minutes of inactivity** (first request wakes up in ~30–60 seconds) and use ephemeral storage, so seeded demo accounts and shipments reset on cold restarts.

---

## 1. Push This Project to GitHub
If the project is not on GitHub yet:
1. Create a new repository on [github.com](https://github.com/new) (e.g. `smartroute-ai`).
2. From `upsproject-master/` run:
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
1. Sign up / log in at [dashboard.render.com](https://dashboard.render.com/) (free, sign in with GitHub).
2. Click **New +** → **Blueprint**.
3. Select your `smartroute-ai` GitHub repository.
4. Render automatically detects `render.yaml` at the root.
5. Click **Apply** (leave optional Gmail SMTP variables blank unless you want real email sending).
6. Wait ~5–8 minutes for Docker to build `Dockerfile.render` and pass `/api/health`.
7. Open your live URL (`https://smartroute-ai.onrender.com` or your assigned `.onrender.com` URL)!

---

## 3. Demo Accounts
- **Admin**: `admin@smartroute.ai` / `Demo@1234`
- **Driver**: `driver@smartroute.ai` / `Demo@1234`
- **Customer**: `customer@smartroute.ai` / `Demo@1234`
