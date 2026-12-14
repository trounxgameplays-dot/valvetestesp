# Command 4 — Real-time transport

## Delivered

- Added an ASP.NET Core SignalR hub at `/hubs/telemetry`.
- Snapshot ingestion still uses the authenticated server-to-server `POST /api/v1/snapshot` endpoint. Once a snapshot is validated and stored, the API pushes it to connected desktop clients in the matching server-ID group.
- Hub negotiation and WebSocket connections require the same bearer token used by the telemetry API.
- Hub clients must present `X-ProjectB-ServerId`; the hub rejects connections whose server ID does not match the API host's `PROJECTB_SERVER_ID`.
- Server heartbeat pings are configured for 10 seconds. The server closes clients that have not been heard from for 35 seconds; the desktop client uses a 35-second server timeout and sends keepalive pings every 10 seconds.
- The WPF desktop subscribes to pushed snapshots, validates every payload, ignores older ticks from the same match and updates the roster/map without waiting for the next HTTP poll.
- The desktop keeps a low-frequency HTTP fallback check, so API availability and the last stored snapshot can still be diagnosed while SignalR reconnects.
- Automatic reconnect uses a bounded sequence (1, 2, 5, 10 and 30 seconds). After the automatic sequence is exhausted, a manual retry loop continues at the capped 30-second interval until connection succeeds or the application closes.
- API health now reports the SignalR transport and heartbeat timing.

## Transport flow

1. CounterStrikeSharp reads server-side state and sends an authenticated snapshot to the API.
2. The API verifies the bearer token, HTTPS requirement for remote requests, server identity, schema and tick ordering.
3. The snapshot is saved in the in-memory current-snapshot store.
4. The API broadcasts the accepted snapshot only to the SignalR group belonging to that server ID.
5. The desktop validates the pushed snapshot and renders it. It does not read or modify the CS2 client process.

## Local configuration

Set these variables on the API host and desktop operator workstation:

- `PROJECTB_API_TOKEN`: same random secret of at least 32 characters.
- `PROJECTB_SERVER_ID`: exact server ID assigned to the authorized CS2 server.
- `PROJECTB_API_URL`: base address of the API (HTTPS for remote connections; loopback HTTP is allowed when running locally).

The server plugin's local JSON configuration must use the matching token, server ID and API URL. Keep real credentials outside the repository and chat.

## Verification

The GitHub Actions build restores the SignalR client package, runs the contract/map-calibration smoke tests, compiles the CS2 adapter, API and WPF desktop, and uploads the Windows x64 artifact. This proves compilation and packaging. A live end-to-end connection still requires installation on the user's authorized CS2 server and actual local credentials/network configuration; CI does not simulate a real game server or fabricate player data.
