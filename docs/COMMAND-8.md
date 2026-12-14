# Command 8 — SQLite persistence, audit and exports

Command 8 removes the volatile in-memory data stores and persists the operator's match history in SQLite.

## Stored data

The database is created automatically on API startup. Tables and indexes cover:
- Snapshots, keyed by server/match/tick, with the latest current snapshot recoverable after an API restart.
- Match events, keyed by server/event ID for idempotent retries.
- Detection signals and review state, including notes, reviewed time and false-positive state.
- Audit history for accepted snapshots, event batches, generated signals, review changes, exports and retention runs.

Writes use SQLite transactions. Snapshot/event/detection data is persisted before the API acknowledges the corresponding action. On API startup, the detection engine reconstructs its recent per-match event windows from saved event rows. Generated signal IDs are inserted idempotently so an existing reviewed/false-positive signal keeps its saved operator review.

## Database location

Default on Windows:

`%LOCALAPPDATA%\ProjectB\data\projectb-telemetry.sqlite3`

The location belongs to the Windows account that runs the API. For a Windows service, use the service account's local application data or explicitly set one of:

- `PROJECTB_DATA_DIR`: directory where `projectb-telemetry.sqlite3` is created.
- `PROJECTB_DATABASE_PATH`: full SQLite file path.

Example:

```powershell
$env:PROJECTB_DATA_DIR = 'D:\ProjectBData'
# Start the API in this same PowerShell session.
dotnet run --project .\src\ProjectB.Telemetry.Api\ProjectB.Telemetry.Api.csproj
```

Use a local disk and grant the API service identity read/write access. SQLite is configured with WAL journaling and a 10-second busy timeout.

## API endpoints

- `GET /api/v1/storage`: database filename/size, counts and active retention policy.
- `GET /api/v1/audit?limit=100`: recent audit history; maximum 5,000 rows.
- `GET /api/v1/exports/snapshots?format=csv|json`
- `GET /api/v1/exports/events?format=csv|json`
- `GET /api/v1/exports/detections?format=csv|json`
- `GET /api/v1/exports/audit?format=csv|json`

Exports accept optional `matchId`, `fromUtc`, `toUtc` and `limit` filters. One request is capped at 50,000 records. Read endpoints accept the reader or operator role. Audit, storage and export routes require the operator role. Export requests are written to the audit log. CSV text fields are escaped and formula-leading values are neutralized.

## Retention defaults and configuration

The retention worker runs once at API startup and then every 60 minutes. Both an age limit and a maximum number of records apply to each dataset:

| Dataset | Default age | Maximum rows |
|---|---:|---:|
| Snapshots | 7 days | 50,000 |
| Match events | 90 days | 250,000 |
| Detection signals | 90 days | 50,000 |
| Audit history | 365 days | 100,000 |

API host environment variables:

- `PROJECTB_RETENTION_SNAPSHOT_DAYS`
- `PROJECTB_RETENTION_EVENT_DAYS`
- `PROJECTB_RETENTION_DETECTION_DAYS`
- `PROJECTB_RETENTION_AUDIT_DAYS`
- `PROJECTB_MAX_SNAPSHOTS`
- `PROJECTB_MAX_EVENTS`
- `PROJECTB_MAX_DETECTIONS`
- `PROJECTB_MAX_AUDIT_ENTRIES`
- `PROJECTB_RETENTION_CLEANUP_MINUTES`

Values are clamped to documented bounds in `TelemetryRetentionOptions`. The configured policy is visible in the desktop Storage tab and the storage statistics endpoint.

## Desktop interface

Open `STORAGE & EXPORTS` in the right-side panel. It shows:
- SQLite file name, database plus WAL size, and row counts.
- Active retention days.
- Recent audit entries.
- CSV/JSON format selection and export actions for snapshots, events, detections and audit history.

## Operations and limitations

Command 9 adds separate reader, operator and server-adapter credentials plus HMAC-signed ingestion and persistent nonce replay protection. Role credentials are still shared secrets, not individual operator accounts; audit actor labels are not personal attribution.

Restrict the SQLite folder to the API service identity and trusted administrators. Export files contain match details and pseudonymous player references, so protect them as confidential match data. Use a SQLite-aware backup process while the service is active; do not copy only the main database file while WAL is active.

## Validation

CI tests write to a temporary SQLite file and verify snapshot persistence, event de-duplication and history, detection reconstruction, review-note durability, audit records, CSV export and age-based cleanup. These are storage integration tests using controlled fixtures; they are not presented as live CS2 match evidence.
