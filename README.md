# StreamClip Hub

Stream highlight capture, auto-slicing, and editor handoff portal for YouTube & Facebook Live streamers.

## Tech Stack
- **Backend:** ASP.NET Core (.NET 10), EF Core, PostgreSQL, SignalR
- **Frontend:** Angular 21
- **Database (Local Dev):** PostgreSQL 16 (`postgres:16-alpine` via Docker)

## Quick Start

### 1. Start PostgreSQL (Docker)
```powershell
docker compose up -d
```

### 2. Run .NET 10 Backend
```powershell
cd backend
dotnet run --project StreamClip.Api
```

### 3. Run Angular Frontend
```powershell
cd frontend
npm start
```

### 4. Run OBS Companion (Phase 1)
With OBS Studio open (Tools → WebSocket Server Settings enabled on port `4455`, Replay Buffer started):
```powershell
cd backend
dotnet run --project StreamClip.Companion
```
Or test the full automated SignalR → upload → live dashboard flow **without** OBS Studio open:
```powershell
cd backend
dotnet run --project StreamClip.Companion -- --simulate
```

## Live Server Deployment (Neon + Render/Koyeb + Netlify)

1. **PostgreSQL (Neon):** Create a free Neon project and copy the connection URL (`postgresql://...`).
2. **Backend API (Render / Koyeb / Railway):** Deploy using `backend/Dockerfile` (`dockerContext: backend`, port `8080`, healthcheck `/api/health`) and set:
   - `ASPNETCORE_ENVIRONMENT=Production`
   - `DATABASE_URL=<your-neon-postgresql-url>`
   - `CORS_ALLOWED_ORIGINS=https://<your-site>.netlify.app`
3. **Frontend (Netlify):** Connect the repo (`netlify.toml` is preconfigured) and set Netlify Environment Variable:
   - `API_BASE_URL=https://<your-backend-url>`
   Then trigger a deploy (or redeploy after setting `CORS_ALLOWED_ORIGINS` on the backend).
