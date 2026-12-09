# TabibConnect Backend API

ASP.NET Core 5.0 Web API and SQL Server backend for **TabibConnect** (supporting the web portal in `wwwroot/index.html` and the Android client).

---

## Prerequisites

- **Docker** and **Docker Compose** (Docker Desktop on Windows/macOS, or Docker Engine + Compose plugin on Linux)
- *(Optional, only if running outside Docker)* **.NET 5.0 SDK**

---

## Quick Start (Docker — Recommended)

Everything (SQL Server 2022 + database schema + demo seed + ASP.NET Core API) starts with a single command:

```bash
docker compose up -d --build
```

Once started:

- **API Health / Root**: http://localhost:5190/ (`API TabibConnect OK`)
- **Database Ping**: http://localhost:5190/api/ping (`{"status":"success","users":2}`)
- **Web Interface**: http://localhost:5190/index.html
- **SQL Server**: `localhost,1433` (`sa` / `TabibConnect!2024` by default)

### Customizing Environment Variables (Optional)

`docker-compose.yml` provides working defaults out of the box. To override ports, SQL Server credentials, or demo seeding, copy `.env.example` to `.env` and edit it:

```bash
cp .env.example .env
```

| Variable | Default | Description |
| :--- | :--- | :--- |
| `MSSQL_SA_PASSWORD` | `TabibConnect!2024` | SQL Server `sa` password (must meet SQL Server complexity rules) |
| `MSSQL_DATABASE` | `TabibConnect` | Target database name |
| `MSSQL_PORT` | `1433` | Host port mapped to SQL Server |
| `API_PORT` | `5190` | Host port mapped to the API |
| `SEED_DEMO_DATA` | `true` | Seeds demo patient & doctor accounts when `dbo.users` is empty (`true` / `false`) |

---

## Database Setup & Verification

On startup, `Program.cs` calls `Db.EnsureTablesAsync` (and `Db.SeedDemoDataAsync` if enabled), which:

1. Connects to `master` and creates the `TabibConnect` database if it does not exist.
2. Creates/updates all 14 tables (`users`, `patients`, `doctors`, `appointments`, `relatives`, `health_metrics`, `doctor_schedules`, `doctor_vacations`, `doctor_revenues`, `notifications`, `chat_messages`, `medical_documents`, `document_shares`, `consultation_records`).
3. Seeds initial demo accounts if `dbo.users` is empty and `SEED_DEMO_DATA=true`.

A standalone idempotent SQL script is also provided at [`database/init.sql`](database/init.sql).

### Demo Accounts (when `SEED_DEMO_DATA=true`)

| Role | Phone | Password | IDs |
| :--- | :--- | :--- | :--- |
| Patient | `+216 98 123 456` | `123456` | `u_pat_1` / `pat_1` |
| Doctor | `+216 22 000 111` | `123456` | `u_doc_1` / `doc_1` |

### Verify the Database & API Locally

1. **Check container status**:
   ```bash
   docker compose ps
   ```
   Both `tabibconnect-sqlserver` (`healthy`) and `tabibconnect-api` (`Up`) should be running.

2. **Check API + SQL Server connectivity**:
   ```bash
   curl http://localhost:5190/api/ping
   ```
   Expected response:
   ```json
   {"status":"success","users":2}
   ```

3. **Inspect tables directly in SQL Server**:
   ```bash
   docker exec tabibconnect-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "TabibConnect!2024" -C -d TabibConnect -Q "SELECT name FROM sys.tables ORDER BY name;"
   ```

4. **Reset the database from scratch (optional)**:
   ```bash
   docker compose down -v
   docker compose up -d --build
   ```

---

## Running the API Locally Without the API Container

If you want to run or debug the .NET project directly on your host machine while keeping SQL Server in Docker:

1. Start only the SQL Server container:
   ```bash
   docker compose up -d db
   ```
2. Run the API using `appsettings.Development.json` (already configured for `Server=localhost,1433`):
   ```bash
   dotnet run
   ```

---

## Useful Docker Commands

```bash
# View API logs
docker compose logs -f api

# View SQL Server logs
docker compose logs -f db

# Stop services (keeps database volume)
docker compose down

# Rebuild after code changes
docker compose up -d --build
```
