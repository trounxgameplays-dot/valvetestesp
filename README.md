# Project B — Server Observer

Command 4/10 · Authenticated real-time server telemetry  
Windows 11 x64 · .NET 10 LTS · WPF desktop + ASP.NET Core API + CounterStrikeSharp CS2 plugin

Project B is an operator-facing server-observability application. It displays real snapshots sent by a CounterStrikeSharp plugin running inside a CS2 dedicated server that the operator owns or is authorized to administer. The application does not attach to, read or write the CS2 client process, does not inject into the game, and does not install drivers or in-game overlays.

## Delivered in Commands 1–4

- WPF desktop dashboard, authenticated ASP.NET Core API and versioned telemetry contract.
- CounterStrikeSharp plugin reading real player controller/pawn state on the dedicated server.
- Server-scoped HMAC pseudonymous player identifiers; raw Steam identifiers are not sent to the API.
- Real per-map coordinate calibration; no mock players, fabricated positions or guessed map bounds.
- Bearer-token authentication, server identity binding, and HTTPS for remote telemetry.
- SignalR push transport from the API to the desktop, with server-scoped groups and 10-second keepalive heartbeat.
- Automatic reconnect with capped retry delays and indefinite manual retry after automatic reconnect attempts are exhausted.
- Low-frequency HTTP fallback for API/snapshot diagnostics.
- Windows x64 CI build and packaged server plugin.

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

The API binds to loopback at 127.0.0.1:5098 by default. It requires a 32+ character token and a configured PROJECTB_SERVER_ID. The desktop connects to `/hubs/telemetry` using SignalR; its `DATA PIPELINE` card shows transport status and heartbeat timing.

## CS2 server plugin

Install the plugin output from the ProjectB-Windows-x64 artifact into:

`game/csgo/addons/counterstrikesharp/plugins/ProjectB.Cs2Adapter/`

Copy `server-config/ProjectBObserver.example.json` to:

`game/csgo/addons/counterstrikesharp/configs/ProjectBObserver.json`

Edit that server-local file with the API URL, 32+ character token, server ID and match ID. Do not commit the real file or send the token in chat. Live export is disabled by default. Enable it only on a private server you own or administer, and only after adding measured world-coordinate bounds for each map.

## Real-time transport

The CounterStrikeSharp adapter continues to post authorized server snapshots to `POST /api/v1/snapshot`. The API validates and stores each accepted snapshot, then publishes it through SignalR to the matching server-ID group. The WPF desktop subscribes to the push stream and retains HTTP polling at a five-second interval as a fallback.

The SignalR hub requires both the bearer token and `X-ProjectB-ServerId`. Its server-side heartbeat interval is 10 seconds and its client timeout is 35 seconds. The desktop reconnects automatically, then continues manual retries at a maximum 30-second interval. Remote connections must use HTTPS.

## Build and tests

```powershell
dotnet restore ProjectB.sln
dotnet run --project .\tests\ProjectB.SmokeTests\ProjectB.SmokeTests.csproj
dotnet publish .\src\ProjectB.Cs2Adapter\ProjectB.Cs2Adapter.csproj -c Release -o artifacts/cs2-adapter
dotnet publish .\src\ProjectB.Telemetry.Api\ProjectB.Telemetry.Api.csproj -c Release -o artifacts/api
dotnet publish .\src\ProjectB.Desktop\ProjectB.Desktop.csproj -c Release -o artifacts/desktop
```

GitHub Actions uploads the Windows x64 API, desktop and server plugin together as `ProjectB-Windows-x64`. See `docs/COMMAND-4.md` for transport details, `docs/COMMAND-3.md` for server installation, `docs/TELEMETRY-CONTRACT.md` for the wire format and `docs/SECURITY.md` for deployment guidance.

A green CI build verifies compilation and packaging. It does not claim a live server connection until the plugin is installed and configured on an authorized dedicated server.
