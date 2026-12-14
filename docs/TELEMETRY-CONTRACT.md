# Telemetry contract v1

The CounterStrikeSharp adapter sends complete snapshots to POST /api/v1/snapshot from the authorized CS2 server.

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

## Coordinate source

The server plugin reads player controllers and physical player pawns from CounterStrikeSharp. World X/Y are converted to normalized map coordinates using the explicit map calibration in the server-local ProjectBObserver.json file. Values outside configured bounds cause the entire snapshot to be skipped; positions are not clamped, guessed or fabricated.

Calibration fields per map:

- minWorldX and maxWorldX
- minWorldY and maxWorldY
- yawOffsetDegrees

X maps from minWorldX to 0 and maxWorldX to 1. Y is inverted for the desktop canvas. Source view yaw is inverted to the canvas convention and adjusted by yawOffsetDegrees. Bounds and yaw offset must be measured/verified per map; Command 5 adds the guided calibration workflow.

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

This is a separate operator dashboard for a server the operator owns or administers, not an in-game client overlay. It does not attach to or modify the CS2 client process.
