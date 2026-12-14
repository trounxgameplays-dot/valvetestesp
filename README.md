# Project B — Server Observer

Command 3/10 · Real CS2 server adapter  
Windows 11 x64 · .NET 10 LTS · WPF desktop + ASP.NET Core API + CounterStrikeSharp plugin

Project B is an operator-facing server-observability application. It displays snapshots sent by a CounterStrikeSharp plugin running inside a CS2 dedicated server that the operator owns or is authorized to administer. It does not attach to the CS2 client process, inspect client memory, inject code, install drivers, or draw over the game window.

## Delivered in Commands 1–3

- WPF desktop dashboard, authenticated ASP.NET Core API and shared versioned telemetry contract.
- Roster search, team filters, selected-player focus, direction markers and live/stale diagnostics.
- CS2 CounterStrikeSharp plugin reading real server-side player controller/pawn state.
- Server-scoped pseudonymous player identifiers; raw Steam identifiers are not sent to the API.
- Real map-coordinate calibration is mandatory before coordinates are exported. No mock players, sample telemetry or guessed map bounds are used.
- Server identity pinning, bearer authentication, HTTPS requirement for remote telemetry and Windows x64 CI artifacts.

## Requirements

- Windows 11 x64 and .NET 10 SDK/runtime for the desktop/API.
- A CS2 dedicated server with Metamod:Source and CounterStrikeSharp installed, using the runtime compatible with CounterStrikeSharp API 1.0.381.
- HTTPS access from the game server to the Project B API. Loopback HTTP is allowed only when both run on the same machine.

Install .NET 10 SDK:
```powershell
winget install --id Microsoft.DotNet.SDK.10 -e
```

## First run: API and desktop

Use the same high-entropy secret for the API and the private server-side adapter configuration. Set the server identity consistently:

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

The API binds to loopback at 127.0.0.1:5098 by default. It refuses to start when the token is absent or shorter than 32 characters. It accepts snapshots only after PROJECTB_SERVER_ID has been configured.

## CS2 server plugin

Build the repository or download the ProjectB-Windows-x64 workflow artifact. In cs2-adapter/, copy ProjectB.Cs2Adapter.dll, ProjectB.Contracts.dll and ProjectB.Cs2Adapter.deps.json together into:

`game/csgo/addons/counterstrikesharp/plugins/ProjectB.Cs2Adapter/`

Copy server-config/ProjectBObserver.example.json to:

`game/csgo/addons/counterstrikesharp/configs/ProjectBObserver.json`

Edit that local file with the API HTTPS URL, 32+ character token, server ID and match ID. Do not commit the real file or send the token in chat. Live export is disabled by default. Enable it only on a private server you own or administer, and only after adding measured world-coordinate bounds for each map.

## API contract

POST /api/v1/snapshot requires Authorization: Bearer token and X-ProjectB-ServerId. The server ID header, JSON body and API host configuration must all match. Remote requests require HTTPS. The JSON structure is documented in docs/TELEMETRY-CONTRACT.md.

## Build and tests

```powershell
dotnet restore ProjectB.sln
dotnet run --project .\tests\ProjectB.SmokeTests\ProjectB.SmokeTests.csproj
dotnet publish .\src\ProjectB.Cs2Adapter\ProjectB.Cs2Adapter.csproj -c Release -o artifacts/cs2-adapter
```

Build outputs are uploaded by GitHub Actions as ProjectB-Windows-x64. To create the optional Inno Setup installer, first publish the API and desktop, install Inno Setup 6, then run:

```powershell
& 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe' .\installer\ProjectB.iss
```

See docs/ROADMAP.md for the ten-command plan, docs/COMMAND-3.md for server installation, docs/TELEMETRY-CONTRACT.md for the wire format and docs/SECURITY.md for deployment guidance. A real connection is verified only after the plugin is installed and configured on the authorized server.
