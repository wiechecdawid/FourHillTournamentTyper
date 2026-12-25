# FourHillTournamentTyper

A lightweight, self-hosted Ski Jumping **Four Hills Tournament (Vierschanzentournee) Typer League** web application engineered specifically for small VMs such as a **Google Cloud `e2-micro` (1 GB RAM)**.

## Stack & Footprint

- **Backend**: **C# / .NET 10 Minimal API compiled with Native AOT** (`PublishAot=true`, `InvariantGlobalization=true`, `WebApplication.CreateSlimBuilder`) — zero reflection, instant cold start, ~25–35 MB RAM RSS at runtime.
- **Database**: **SQLite in WAL mode** via `Microsoft.Data.Sqlite` (raw parameterized ADO.NET, zero ORM).
- **FIS Data Sync**: Automatic background + on-demand `FisSyncService` synchronizing the Men's World Cup ski jumper roster, official start times, qualification results, competition results, and Four Hills Tournament overall standings directly from `fis-ski.com`.
- **Frontend**: **Pure C# typed HTML views + HTMX 2 + Tailwind CSS v4** (compiled at Docker build time via standalone Tailwind CLI — zero Node.js in runtime image) + lightweight vanilla JS interactive Top-10 & Qualification Winner ski jumper picker (`picker.js`).

## League Rules & Scoring

- **Scope**: Men's 75th FIS Four Hills Tournament (2026/2027: Oberstdorf, Garmisch-Partenkirchen, Innsbruck, Bischofshofen).
- **Visibility**: No admin role required; all player picks are public, and deadlines lock automatically at the official FIS start time.
- **Pre-Tournament Overall Top 10**: Locks before **Oberstdorf Qualification** starts. Scored as **10×** a single competition (max **630 pts**).
- **Qualifications (4×)**: Pick 1 jumper before qualification starts:
  - `1st = 10 pts`, `2nd = 9 pts`, `3rd = 8 pts`, …, `10th = 1 pt` (`11th+ = 0 pts`).
- **Individual Competitions (4×)**: Order your Top 10 before the competition starts (max **63 pts** per hill; FIS ties use official FIS rank). Exact-position points per jumper plus a single range set bonus when **all** jumpers you put in that range finish inside it (any order):
  - **Places 1–3**: exact `+10` (1st), `+8` (2nd), `+7` (3rd); set bonus `+6` if all 3 podium picks finish in `1–3`.
  - **Places 4–6**: exact `+5` each; set bonus `+4` if all 3 picks finish in `4–6`.
  - **Places 7–10**: exact `+3` each; set bonus `+1` if all 4 picks finish in `7–10`.
- Max tournament total: `4×10 + 4×63 + 630 = 922 pts`.

## Running with Docker (`e2-micro` Ready)

```bash
docker compose up -d --build
```

The app listens on `http://0.0.0.0:8080` and persists the SQLite WAL database in the `typer_data` Docker volume (`/app/data/typer.db`).

### Environment Variables

| Variable | Default | Description |
| --- | --- | --- |
| `ASPNETCORE_URLS` | `http://0.0.0.0:8080` | HTTP bind address and port |
| `TYPER_DB_PATH` | `/app/data/typer.db` | Path to the SQLite database file |
| `LEAGUE_INVITE_CODE` | *(empty)* | Optional shared code required on the Sign Up form |
| `GOOGLE_BACKUP_SHEET_ID` | *(empty)* | Optional main Google Sheet ID (safe to share View-only: `Klasyfikacja`, `Typy`, `Wyniki_FIS`, `Wydarzenia`; no password hashes) |
| `GOOGLE_USERS_SHEET_ID` | *(empty)* | Optional private Google Sheet ID (owner + service account only: `Uzytkownicy` with password hashes) |
| `GOOGLE_BACKUP_INTERVAL_MINUTES` | `30` | Periodic full snapshot interval (changes also trigger a 20s debounced backup) |
| `GOOGLE_SERVICE_ACCOUNT_JSON` | *(empty)* | Optional raw or base64 service-account JSON key outside GCP (or set `GOOGLE_APPLICATION_CREDENTIALS`). On a Google Cloud `e2-micro` VM, the metadata server token is used automatically with zero keys on disk. |

When either Google Sheet ID is configured, startup automatically reconciles SQLite and the Sheet(s) by comparing per-record UTC timestamps (`updated_at_utc` / `last_synced_at_utc`): a blank database restores completely from the Sheets, and an existing database merges newer records in both directions so both sides match.

## Local Development & Tests

```bash
# Run unit tests (scoring rules, ties, FIS HTML parsers, SQLite WAL repository)
dotnet test

# Run locally in development
dotnet run --project src/FourHillTyper/FourHillTyper.csproj

# Compile standalone Native AOT Linux x64 binary
dotnet publish src/FourHillTyper/FourHillTyper.csproj -c Release -r linux-x64 -p:StripSymbols=true -o ./publish
```
