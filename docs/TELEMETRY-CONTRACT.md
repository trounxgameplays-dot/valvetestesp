# Telemetry contract v1

The CounterStrikeSharp adapter sends complete snapshots to POST /api/v1/snapshot from the authorized CS2 dedicated server.

## Authentication and server binding

Required headers:

- Authorization: Bearer <PROJECTB_API_TOKEN>
- X-ProjectB-ServerId: <serverId>

The API host must have PROJECTB_API_TOKEN (minimum 32 characters) and PROJECTB_SERVER_ID configured. The server ID in the header and JSON body must exactly match the API host's configured server ID. The API rejects remote HTTP requests; use HTTPS for a server on another machine. The API's default listener remains loopback-only.

## JSON shape

```json
{
  "schemaVersion": 1,
  "serverId": "private-cs2-server",
  "matchId": "scrim-session-2026-12-13",
  "mapName": "de_example",
  "tick": 123456,
  "capturedAtUtc": "2026-12-13T23:00:00Z",
  "players": [
    {
      "playerId": "server-scoped-hmac-pseudonym",
      "displayName": "Player One",
      "team": "CT",
      "x": 0.25,
      "y": 0.75,
      "yaw": 90.0,
      "health": 100,
      "armor": 100,
      "isAlive": true
    }
  ]
}
```

The JSON above documents field shape only; it is not generated or used as test telemetry.

## Coordinate source and calibration

The server plugin reads player controllers and physical player pawns from CounterStrikeSharp. World X/Y are converted to normalized map-image coordinates using an explicit map calibration stored in the server-local ProjectBObserver.json file.

Command 5 supports a measured 2D affine transform:

- mapX = A * worldX + B * worldY + C
- mapY = D * worldX + E * worldY + F

The coefficients are fitted by least squares from at least four non-collinear landmark pairs. Each pair consists of:
- worldX/worldY: the actual server-side pawn position captured while the authorized calibration administrator stands at a landmark;
- mapX/mapY: the operator-selected normalized coordinate of that same landmark on the exact local map image (0..1, origin at upper-left).

The fitted config stores all reference pairs, fit version, point count, RMS error and maximum residual. The plugin refuses to save a fit above the 1.5% RMS or 4% maximum-error gates. Existing axis-aligned calibration files using minWorldX/maxWorldX/minWorldY/maxWorldY remain supported.

The WPF desktop only uses local images from the `maps` directory (PNG/JPG/JPEG); set PROJECTB_MAPS_DIR for another folder and PROJECTB_MAP_NAME if telemetry has not identified the map yet. The image is not uploaded. Keep the same image unchanged throughout calibration. Positions outside the resulting normalized 0..1 image are rejected, never clamped.

Source view direction is transformed by the linear part of the affine matrix and the configured yawOffsetDegrees. The output yaw is measured clockwise from the positive X axis of the desktop canvas.

## Player identity and privacy

Player IDs are HMAC-SHA256 pseudonyms scoped to the server and API token. Raw Steam IDs are not sent to Project B. Display name, team, world-derived map position, yaw, health, armor and alive state are included for server-side operator telemetry.

## Responses

- 202: accepted.
- 400: invalid schema or fields.
- 401: missing or invalid bearer token.
- 403: server identity mismatch.
- 409: tick older than the most recent tick for the same match.
- 503: API host has not configured PROJECTB_SERVER_ID.
- 204: no snapshot received yet.

This is a separate operator dashboard for a private server the operator owns or administers, not an in-game client overlay. It does not attach to or modify the CS2 client process.


## Match event stream (Command 6)

The dedicated-server adapter registers CounterStrikeSharp handlers for round start, player hurt, player death, bomb planted, bomb defused and bomb exploded. The plugin copies the event values while the handler is running, stamps the current server tick and UTC time, and queues bounded batches for POST /api/v1/events/batch. It does not retain a CounterStrikeSharp GameEvent object beyond its callback.

Each event contains:
- serverId, matchId, mapName, eventId and a monotonic adapter sequence;
- event type, server tick, UTC occurrence time and round number;
- optional actor and target names, teams and server-scoped HMAC player pseudonyms;
- a concise description plus applicable damage, health, weapon, hitgroup, headshot or bombsite fields.

The event batch uses the same Bearer token and X-ProjectB-ServerId binding as snapshots. The API validates every record, de-duplicates event IDs, stores the latest 2,500 events in a bounded in-memory ring, and broadcasts accepted batches to the server's SignalR group. GET /api/v1/events?matchId=<matchId>&limit=150 supplies the HTTP fallback used by the desktop. The operator desktop shows a recent-event timeline with round, combat and objective filters.

The API ring buffer is intentionally volatile in Command 6. Command 8 adds durable SQLite persistence, audit history and retention policies. Event examples in this document describe the wire format only; CI fixtures are contract tests, not simulated live match telemetry.

No CS2 client process attachment, process memory access, injection, kernel driver or in-game overlay is part of this implementation.


## Explainable detection workspace (Command 7)

The API evaluates only authenticated events received from the CounterStrikeSharp dedicated-server adapter. The current review rules are:
- `rapid_kill_cluster`: multiple eliminations by one player within a same-round server-tick window;
- `damage_cadence`: multiple damage events by one player within a same-round server-tick window;
- `headshot_concentration`: a high headshot ratio over a minimum recent elimination sample.

Defaults are 3 eliminations in 160 ticks, 8 damage events in 64 ticks, and at least 8 eliminations with an 87.5% headshot ratio. Values are bounded and can be overridden on the API host with:
- `PROJECTB_DETECTION_KILL_MINIMUM`
- `PROJECTB_DETECTION_KILL_WINDOW_TICKS`
- `PROJECTB_DETECTION_DAMAGE_MINIMUM`
- `PROJECTB_DETECTION_DAMAGE_WINDOW_TICKS`
- `PROJECTB_DETECTION_HEADSHOT_SAMPLE`
- `PROJECTB_DETECTION_HEADSHOT_RATIO`

Each signal includes its rule ID, explanation, threshold summary, actor pseudonym, round, start/end tick and exact event IDs/descriptions used as evidence. Signals are delivered over the existing server-scoped SignalR group and can be retrieved through GET /api/v1/detections. GET /api/v1/detection-rules exposes the current trigger descriptions and limitations.

An operator can mark a signal reviewed, mark it false positive or reopen it through POST /api/v1/detections/{signalId}/review. The review note is limited to 500 characters. The desktop Analysis workspace shows the signal, threshold, limitations and evidence; selecting an evidence item navigates to its event in the event timeline.

These rules are triage indicators only. They do not prove cheating, infer intent, inspect a client process or make automatic player sanctions. A human must check the recorded demo, POV, tickrate, latency and surrounding round context. In-memory event and signal state is bounded and volatile until Command 8 adds SQLite persistence.
