---
name: setup-project
description: >-
  Sets up, builds, runs, and verifies the TabibConnect-Backend ASP.NET Core 5.0 API
  and SQL Server 2022 database locally using Docker Compose. Use this skill whenever
  asked to set up, start, rebuild, reset, or verify the local environment or database
  for TabibConnect-Backend.
---

# Setup TabibConnect Backend Project

Use this runbook to start and verify the `TabibConnect-Backend` API and SQL Server database locally.

## Prerequisites

- Docker and Docker Compose running (`docker info` succeeds).
- Ports `5190` (API) and `1433` (SQL Server) available, or overridden in `.env`.

## Steps

1. **Optional environment configuration**:
   Defaults in `docker-compose.yml` work without a `.env` file (`MSSQL_SA_PASSWORD=TabibConnect!2024`, `MSSQL_DATABASE=TabibConnect`, `API_PORT=5190`, `SEED_DEMO_DATA=true`).
   If custom values are needed, create `.env` from `.env.example` before starting.

2. **Build and start the stack**:
   ```bash
   docker compose up -d --build
   ```
   This starts `tabibconnect-sqlserver` (`mcr.microsoft.com/mssql/server:2022-latest`), waits for its healthcheck, builds `TabibConnect.Api.csproj` (`net5.0`), and runs `Program.cs` which automatically executes `Db.EnsureTablesAsync` (and `Db.SeedDemoDataAsync` unless `SEED_DEMO_DATA=false`).

3. **Verify container health and startup logs**:
   ```bash
   docker compose ps
   docker compose logs --tail 50 api
   ```
   Confirm `tabibconnect-sqlserver` shows `healthy` and `tabibconnect-api` logs:
   `[Startup] Database schema verified and ready.`

4. **Verify API and database endpoints**:
   - Root check: `GET http://localhost:5190/` returns `API TabibConnect OK`
   - DB connectivity check: `GET http://localhost:5190/api/ping` returns `{"status":"success","users":...}`
   - Web UI check: `GET http://localhost:5190/index.html` returns HTTP `200`
   - Doctors list: `GET http://localhost:5190/api/doctors` returns `{"status":"success","doctors":[...]}`

5. **Verify SQL Server tables directly (if needed)**:
   ```bash
   docker exec tabibconnect-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "TabibConnect!2024" -C -d TabibConnect -Q "SELECT name FROM sys.tables ORDER BY name;"
   ```
   Expected: 14 tables (`appointments`, `chat_messages`, `consultation_records`, `doctor_revenues`, `doctor_schedules`, `doctor_vacations`, `doctors`, `document_shares`, `health_metrics`, `medical_documents`, `notifications`, `patients`, `relatives`, `users`).

## Resetting or Troubleshooting

- **Reset database completely**:
  ```bash
  docker compose down -v
  docker compose up -d --build
  ```
- **Manual schema/seed script**: Run `database/init.sql` against SQL Server if initializing an external instance.
- **Host `.NET` debugging against Docker SQL Server**: Run `docker compose up -d db` and then `dotnet run` (uses `appsettings.Development.json` pointing to `localhost,1433`).
