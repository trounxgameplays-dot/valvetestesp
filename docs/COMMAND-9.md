# Command 9 — security hardening and signed adapter transport

Command 9 closes the shared-token and unsigned-ingestion gaps before release packaging.

## API credentials

The API now requires four independent values, each at least 32 characters:

| Environment variable | Used by | Permissions |
|---|---|---|
| `PROJECTB_API_TOKEN` | WPF operator desktop | Read telemetry; review detections; access audit/storage; export |
| `PROJECTB_READER_TOKEN` | Read-only integration | Read snapshots/events/detections and subscribe to SignalR |
| `PROJECTB_SERVER_TOKEN` | CS2 dedicated-server plugin | Submit snapshots and event batches only |
| `PROJECTB_SIGNING_SECRET` | CS2 plugin and API | HMAC signing/verification of adapter ingestion |

All four values must be different. The API also requires `PROJECTB_SERVER_ID`, matching the server's configured identity. The previous single-token arrangement is no longer accepted for API startup.

Generate one value in PowerShell (run four times; do not reuse the output):

```powershell
[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
```

Set the values only in the API host's protected process/service environment. Example for the current PowerShell session:

```powershell
$env:PROJECTB_SERVER_ID = 'meu-servidor-privado-cs2'
$env:PROJECTB_API_TOKEN = '<SEGREDO-DO-OPERADOR>'
$env:PROJECTB_READER_TOKEN = '<SEGREDO-LEITURA>'
$env:PROJECTB_SERVER_TOKEN = '<SEGREDO-DO-SERVIDOR>'
$env:PROJECTB_SIGNING_SECRET = '<SEGREDO-HMAC-INDEPENDENTE>'
```

Do not type real values into screenshots, logs or chat. In a Windows service, configure environment variables in the service's protected configuration and restart the service after changes.

## Dedicated server config

Copy the updated `server-config/ProjectBObserver.example.json` to:

`<CS2 server>/game/csgo/addons/counterstrikesharp/configs/ProjectBObserver.json`

Replace `serverToken` and `signingSecret` with the same server token and HMAC secret configured on the API host. Keep `allowLiveMatchTelemetry` false until calibration and authorization checks are complete. Do not copy the operator or reader secret to the game server.

The adapter version is 1.3.0. Older configs containing only `apiToken` must be updated to the new `serverToken` and `signingSecret` fields before reloading the plugin.

## Role enforcement

- Reader: GET telemetry routes and read-only SignalR connection.
- Operator: reader permissions plus detection review, audit/storage inspection and CSV/JSON exports.
- Server: snapshot and event-batch ingestion only, and only with valid HMAC signatures.

SignalR negotiate uses POST internally, so it is explicitly treated as a read-only connection and accepts reader/operator credentials. No server credential can read operator routes.

The desktop still reads `PROJECTB_API_TOKEN` from its local Windows environment. A read-only external consumer should use `PROJECTB_READER_TOKEN`. There are no individual user accounts in this release: role credentials are shared per environment, so audit entries must not be interpreted as personal attribution.

## HMAC and replay defense

The plugin serializes each payload once and signs those exact bytes with HMAC-SHA256. The canonical message includes the Unix timestamp in seconds, a new cryptographically random nonce for each request, uppercase HTTP method, exact path/query, configured server ID and lowercase hexadecimal SHA-256 request-body hash.

The API requires a timestamp within 90 seconds, validates the signature in constant time, checks the server ID and inserts the nonce into SQLite in a transaction. Replayed nonces are rejected, including across API restarts. Nonce entries expire after three minutes and expired rows are pruned during subsequent ingestion.

Both HTTPS (for remote connections) and the independent bearer token remain mandatory. Signing is not encryption; do not expose the API over plain HTTP outside loopback.

## Validation

CI smoke tests verify valid HMAC signatures, body/path tampering rejection, single-use nonces, replay rejection after reopening SQLite and expiry cleanup. The CS2 adapter, API, WPF desktop and existing storage/calibration tests are compiled and published.

These tests validate the security primitives and persistence behavior; they do not represent a live server handshake. The real dedicated server must be configured with the same independent secrets and clock synchronization before live telemetry is enabled.

## Rotation procedure

1. Generate four new, different secrets.
2. Stop adapter telemetry or set `allowLiveMatchTelemetry` false.
3. Update API host environment variables.
4. Update the server-local plugin config with the matching server token and signing secret.
5. Restart the API, then reload/restart the adapter.
6. Confirm the API health route, inspect adapter logs, then enable telemetry after measured map calibration is valid.

Keep the SQLite database and exported match data protected. Back up SQLite using the documented WAL-aware procedure rather than copying only the main database file while the service is active.
