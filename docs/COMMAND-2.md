# Command 2 — Dashboard refinement

## Delivered
- Reworked the WPF layout into a four-metric operator dashboard.
- Added live server map header with map, match, server and tick context.
- Added roster search by display name or server-side player ID.
- Added team filters for All, CT, T and Spectator.
- Added a selected-row focus ring on the map.
- Added direction markers using the normalized server-provided yaw.
- Added alive/dead indicators and dimmed dead-player markers.
- Added snapshot freshness states: live (<=2s), delayed (<=5s), stale (>5s), and server-clock-ahead.
- Added clear empty-snapshot and invalid-token / disconnected states.
- Kept the 500ms polling loop non-overlapping and request timeout bounded to 3 seconds.
- Expanded smoke tests for duplicate IDs, invalid teams, out-of-range coordinates, yaw and health.

## Data boundary
The desktop renders only validated snapshots sent to the Project B API by the separately operated server adapter. It does not discover players from the CS2 client, inspect process memory, or inject code into the game. The server adapter's coordinate transform must provide normalized map-plane X/Y values and yaw in the canvas convention (degrees clockwise from the right-hand axis).

## Verification
The Windows x64 GitHub Actions workflow is the source of truth for build and test status. The command is complete only after the latest run succeeds on the latest commit.
