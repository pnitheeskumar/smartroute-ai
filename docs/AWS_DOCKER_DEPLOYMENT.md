# SmartRoute AI — Docker & AWS EC2 Deployment Guide

This guide deploys the full **SmartRoute AI** stack using **Docker Compose** on **AWS EC2**:
- `web`: React + Vite production bundle served by **Nginx** (port `80`), reverse-proxying `/api/`, `/openapi/`, and WebSocket `/hubs/tracking` (SignalR)
- `api`: **.NET 10** ASP.NET Core API + ML.NET delay prediction + background transport simulation (internal port `8080`)
- `mssql`: **Microsoft SQL Server 2025** on an internal Docker bridge network with persistent volume `mssql_data`

---

## 1. Launch an AWS EC2 Instance

1. Open **AWS Console → EC2 → Launch instance**:
   - **AMI:** Ubuntu Server 24.04 LTS (or 22.04 LTS), **64-bit (x86)** (`amd64` is required by `mcr.microsoft.com/mssql/server:2025-latest`).
   - **Instance type:** `t3.large` (2 vCPU, 8 GB RAM) recommended, or `t3.medium` (2 vCPU, 4 GB RAM + swap via `deploy/aws-ec2-bootstrap.sh`).
   - **Storage:** `30 GiB` `gp3` EBS root volume.
   - **Key pair:** Download your `.pem` key (you will also use this for GitHub Actions `EC2_SSH_KEY`).
2. Configure the **Security Group** inbound rules:
   - `22` (SSH) → Your IP (or GitHub Actions / admin IP)
   - `80` (HTTP) → `0.0.0.0/0`
   - `443` (HTTPS) → `0.0.0.0/0` (if using TLS)
   - **Do NOT open port `1433`** publicly — SQL Server stays private inside the Docker network.

---

## 2. Bootstrap the EC2 Instance (One-Time)

SSH into your EC2 server and run:

```bash
ssh -i /path/to/your-key.pem ubuntu@<EC2_PUBLIC_IP>

sudo mkdir -p /opt/smartroute
sudo chown -R "$USER":"$USER" /opt/smartroute
git clone <YOUR_REPO_URL> /opt/smartroute
cd /opt/smartroute

chmod +x deploy/aws-ec2-bootstrap.sh deploy/deploy-ec2.sh
./deploy/aws-ec2-bootstrap.sh
newgrp docker
```

---

## 3. Configure Production Environment Variables

Create `.env` from `.env.prod.example`:

```bash
cd /opt/smartroute
cp .env.prod.example .env
nano .env
```

Set real values for:
- `SA_PASSWORD` — strong SQL Server password (8+ chars, uppercase, lowercase, digit, symbol)
- `JWT_SECRET` — random 32+ character string (e.g. `openssl rand -base64 48`)
- `FRONTEND_URL` — `http://<EC2_PUBLIC_IP>` (or `https://your-domain.com` once TLS is enabled)

---

## 4. Deploy with Docker Compose

```bash
cd /opt/smartroute
./deploy/deploy-ec2.sh
```

Verify everything is running:

```bash
docker compose -f docker-compose.prod.yml ps
curl -fsS http://localhost/api/health
```

Open `http://<EC2_PUBLIC_IP>` in your browser.

---

## 5. Optional: Automated CI/CD with GitHub Actions

If you add a GitHub Actions workflow (e.g. `.github/workflows/deploy-aws-ec2.yml`), add these repository secrets under **Settings → Secrets and variables → Actions**:

| Secret | Value |
| --- | --- |
| `EC2_HOST` | Public IP or DNS name of the EC2 instance |
| `EC2_USER` | `ubuntu` |
| `EC2_SSH_KEY` | Full contents of your EC2 `.pem` private key |
| `EC2_APP_DIR` | `/opt/smartroute` |

A typical workflow will:
1. Run `dotnet test backend`, `npm test --prefix frontend`, and `npm run build --prefix frontend`
2. Sync files to EC2 (preserving `.env` on the server)
3. Rebuild and restart the Docker Compose stack via `deploy/deploy-ec2.sh`

---

## 6. Optional: Adding HTTPS (Custom Domain)

For production HTTPS on a domain pointing to your EC2 Elastic IP:
- **Option A (ALB):** Put an AWS Application Load Balancer with an ACM TLS certificate in front of EC2 port `80` (make sure ALB idle timeout & stickiness support SignalR WebSockets).
- **Option B (Host Nginx/Caddy + Let's Encrypt):** Run `Caddy` or host `Nginx + Certbot` on `443` proxying to `127.0.0.1:8088` (set `WEB_PORT=8088` in `.env`) and update `FRONTEND_URL=https://your-domain.com`.
