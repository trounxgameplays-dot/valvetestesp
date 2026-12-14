# Project B — Server Observer

Command 6/10 · Authenticated CS2 server telemetry, measured map calibration and real match events  
Windows 11 x64 · .NET 10 LTS · WPF desktop + ASP.NET Core API + CounterStrikeSharp CS2 plugin

Project B is an operator-facing server-observability application. It displays real snapshots sent by a CounterStrikeSharp plugin running inside a CS2 dedicated server that the operator owns or is authorized to administer. The application does not attach to, read or write the CS2 client process, does not inject into the game, and does not install drivers or in-game overlays.

## Delivered in Commands 1–7

- WPF desktop dashboard, authenticated ASP.NET Core API and versioned telemetry contract.
- CounterStrikeSharp plugin reading real player controller/pawn state on the dedicated server.
- Server-scoped HMAC pseudonymous player identifiers; raw Steam identifiers are not sent to the API.
- Authenticated SignalR push transport with server-scoped subscriptions, heartbeat, reconnect and HTTP fallback.
- Multi-point affine map calibration from operator-selected map-image landmarks paired with actual server-world positions.
- Real server game-event timeline: round starts, player damage, player deaths, C4 plant, defuse and explosion, correlated with server ticks.
- Authenticated event batches over the existing server token and server identity, delivered to the desktop over SignalR with HTTP fallback.
- Server-scoped pseudonymous player references in event records; raw Steam identifiers are not transmitted.
- Calibration quality metrics, reference point history and persistent server-local map transforms.
- Legacy axis-aligned map bounds remain compatible.
- No mock players, fabricated positions or guessed map transforms.

## Requirements

- Windows 11 x64 and .NET 10 SDK/runtime for the API and desktop.
- A CS2 dedicated server with Metamod:Source and CounterStrikeSharp installed, using the runtime compatible with CounterStrikeSharp.API 1.0.381.
- HTTPS access from the game server and operator workstation to the Project B API. Loopback HTTP is allowed only when all components run on the same machine.

Install .NET 10 SDK:
```powershell
winget install --id Microsoft.DotNet.SDK.10 -e
```

## First run: API and desktop

Use the same high-entropy token on the API, the server plugin and the desktop operator workstation. Set the server identity consistently:

```powershell
$env:PROJECTB_API_TOKEN = 'replace-with-a-long-random-secret-32-chars-minimum'
$env:PROJECTB_SERVER_ID = 'my-private-cs2-server'
$env:PROJECTB_API_URL = 'http://127.0.0.1:5098/'
```

Terminal 1:
```powershell
dotnet run --project .\src\ProjectB.Telemetry.Api\ProjectB.Telemetry.Api.csproj
```

Terminal 2:
```powershell
dotnet run --project .\src\ProjectB.Desktop\ProjectB.Desktop.csproj
```

The API requires a 32+ character token and configured PROJECTB_SERVER_ID. The desktop connects to SignalR at `/hubs/telemetry`; its DATA PIPELINE card shows transport and heartbeat status.

## CS2 server plugin

Install `ProjectB.Cs2Adapter.dll`, `ProjectB.Contracts.dll` and `ProjectB.Cs2Adapter.deps.json` from the `cs2-adapter/` output into:

`game/csgo/addons/counterstrikesharp/plugins/ProjectB.Cs2Adapter/`

Copy `server-config/ProjectBObserver.example.json` to:

`game/csgo/addons/counterstrikesharp/configs/ProjectBObserver.json`

Edit that server-local file with the API URL, 32+ character token, server ID and match ID. Do not commit the real file or send the token in chat. Live export is disabled by default. Enable it only on a private server you own or administer, and only after calibration and network controls are verified.

## Guided map calibration

1. Create a `maps` folder beside `ProjectB.Observer.exe` and put your exact top-down map image there as `<mapName>.png` (JPG/JPEG also work). You may set `PROJECTB_MAPS_DIR` to another local directory.
2. If telemetry is not running yet, set `PROJECTB_MAP_NAME` to the exact map name before opening the desktop.
3. In the app, enable `PICK MAP POINT` and click a recognizable landmark. The matching `css_projectb_calibrate_mark x y` command is copied.
4. Give the dedicated calibration permission `@projectb/calibrate` to your own authorized server admin in CounterStrikeSharp `admins.json`.
5. On the real server, run `!projectb_calibrate_start`. Stand at the same landmark clicked in the desktop and run the copied command.
6. Repeat for at least four non-collinear landmarks spread across the map (six to ten are recommended).
7. Run `!projectb_calibrate_finish`. The plugin fits and validates the transform, then saves measured points, coefficients and residual errors in the server-local JSON.

Use `!projectb_calibrate_status` to view progress and `!projectb_calibrate_cancel` to discard an unsaved session. A bad fit is not saved. Existing calibration remains intact.

Full calibration instructions are in `docs/COMMAND-5.md`; event capture and timeline details are in `docs/COMMAND-6.md`. The desktop does not invent or download map imagery; use a map image you are authorized to use, and keep it unchanged while calibrating.

## Build and tests

```powershell
dotnet restore ProjectB.sln
dotnet run --project .\tests\ProjectB.SmokeTests\ProjectB.SmokeTests.csproj
dotnet publish .\src\ProjectB.Cs2Adapter\ProjectB.Cs2Adapter.csproj -c Release -o artifacts/cs2-adapter
dotnet publish .\src\ProjectB.Telemetry.Api\ProjectB.Telemetry.Api.csproj -c Release -o artifacts/api
dotnet publish .\src\ProjectB.Desktop\ProjectB.Desktop.csproj -c Release -o artifacts/desktop
```

GitHub Actions uploads the Windows x64 API, desktop and server plugin together as `ProjectB-Windows-x64`. A green CI build verifies compilation, event contract validation, affine mathematics and packaging. It does not claim that any CS2 server has been connected, any match events have been received from a live match, or any map has been calibrated; those are verified on the authorized server with the operator's real map image and credentials.
