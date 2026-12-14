# Command 3 — CS2 server adapter

## Delivered

- Added a CounterStrikeSharp plugin project targeting .NET 10, matching CounterStrikeSharp.API 1.0.381.
- Reads real player controllers and pawns from the CS2 dedicated server through CounterStrikeSharp.
- Captures server tick, map name, player team, health, armor, alive state, world position and view yaw.
- Converts world coordinates only when a real map calibration is configured. Out-of-bounds values cause the snapshot to be skipped; positions are never fabricated or clamped.
- Creates server-scoped HMAC pseudonyms from server player identifiers. Raw Steam identifiers are not sent to Project B.
- Sends snapshots asynchronously to the Project B API with a bearer token and an explicit X-ProjectB-ServerId header.
- Uses a bounded 2-second HTTP timeout and a non-overlapping send guard so telemetry cannot stall the game tick.
- Requires HTTPS for remote API URLs. HTTP is accepted only for loopback.
- Live export is disabled by default and requires an explicit server-side setting. Enable it only on a private server you own or administer.
- Updated the API to require a configured PROJECTB_SERVER_ID and to reject payloads whose header or body server ID does not match it.

## Server requirements

- A CS2 dedicated server that you own or are authorized to administer.
- Metamod:Source and CounterStrikeSharp installed on that server.
- CounterStrikeSharp runtime compatible with API package CounterStrikeSharp.API 1.0.381.
- A reachable Project B API endpoint over HTTPS (or loopback HTTP when both processes run on the same machine).
- A real map calibration for each map that should be exported. Calibration bounds are not guessed by the plugin.

CounterStrikeSharp is a server-side C# framework for CS2 built on Metamod:Source. Its player model distinguishes player controllers from physical player pawns; the adapter uses the controller for identity/team and the pawn for world state.

## Install on the server

1. Build the ProjectB.Cs2Adapter project, or download the ProjectB-Windows-x64 artifact and extract cs2-adapter/.
2. Copy ProjectB.Cs2Adapter.dll, ProjectB.Contracts.dll and ProjectB.Cs2Adapter.deps.json together to game/csgo/addons/counterstrikesharp/plugins/ProjectB.Cs2Adapter/. Do not copy CounterStrikeSharp.API.dll or the framework's own dependency DLLs; those are provided by the server's CounterStrikeSharp installation.
3. Copy server-config/ProjectBObserver.example.json to game/csgo/addons/counterstrikesharp/configs/ProjectBObserver.json.
4. On the API host, set PROJECTB_API_TOKEN to a random secret of 32+ characters and PROJECTB_SERVER_ID to the same serverId in the plugin config.
5. Set apiUrl to the API's HTTPS address and set the same apiToken in the server-local config. Do not commit that real config or send the token in chat.
6. Add real calibration values under maps for the exact CS2 map names. minWorldX, maxWorldX, minWorldY and maxWorldY must come from measurements of that map; yawOffsetDegrees corrects the map's orientation.
7. After verifying server ownership/authorization, network security and calibration, change allowLiveMatchTelemetry to true and reload the plugin.

## Map calibration

The server config contains a maps dictionary. Each map entry requires minWorldX, maxWorldX, minWorldY, maxWorldY and yawOffsetDegrees. X and Y are normalized to 0..1; Y is inverted for the desktop canvas, and yaw is converted to degrees clockwise from the positive X canvas axis.

Do not copy guessed bounds from another map, server build or website. The adapter refuses invalid bounds and skips a snapshot if a player falls outside the configured bounds. The map calibration workflow is expanded in Command 5.

## API additions

- POST /api/v1/snapshot requires Authorization: Bearer <token>.
- The same request must include X-ProjectB-ServerId: <serverId>.
- The serverId in the JSON body must match that header and the API host's PROJECTB_SERVER_ID.
- Remote requests must use HTTPS. The default API listener remains loopback-only.

## Verification boundary

CI can compile the plugin and validate the shared contract, but it cannot verify a real CS2 server connection without access to the user's dedicated server and its private configuration. No sample players or fake server responses are generated. A real connection becomes testable after the plugin is installed and configured on the authorized server.
