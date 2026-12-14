# Telemetry contract v1

The authorized server adapter sends a complete snapshot to `POST /api/v1/snapshot` with `Authorization: Bearer <PROJECTB_API_TOKEN>`.

## JSON example

```json
{
  "schemaVersion": 1,
  "serverId": "private-scrim-01",
  "matchId": "match-2026-0001",
  "mapName": "de_example",
  "tick": 123456,
  "capturedAtUtc": "2026-12-13T23:00:00Z",
  "players": [
    {
      "playerId": "server-assigned-id-01",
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

Coordinates are normalized map-plane coordinates from 0.0 to 1.0 and must be supplied by the authorized server-side adapter. Use server-scoped pseudonymous player IDs. `yaw` must be converted by the adapter to the desktop canvas convention: degrees clockwise from the positive X (right-hand) axis. Map calibration is adapter-specific and will be implemented after the actual server telemetry interface is identified.

## Responses
- 202: accepted.
- 400: invalid schema/fields.
- 401: missing or invalid bearer token.
- 409: tick older than the most recent tick for the same match.
- 204: no snapshot received yet.

This is a separate operator dashboard, not an in-game overlay. It does not attach to or modify the CS2 client process.
