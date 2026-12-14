# Project B — Server Observer

Command 2/10 · Dashboard refinement  
Windows 11 x64 · .NET 10 LTS · WPF desktop + ASP.NET Core telemetry API

Project B is an operator-facing live server-observability application. It displays player coordinates and match metadata supplied by an authorized, server-side telemetry adapter. It does not attach to the CS2 process, inspect client memory, inject code, install drivers, or draw over the game window.

## What Command 1 includes
- WPF desktop operator dashboard with live coordinate canvas, four summary metrics and player roster.
- ASP.NET Core API accepting authenticated server snapshots.
- Shared, versioned JSON contract for server integration.
- Input validation, monotonic tick checks, and bearer-token authentication.
- No mock players are inserted: the map remains empty until a server sends a valid snapshot.
- Roster search, team filters, selected-player focus, direction markers and alive/dead state.
- Snapshot freshness indicators (live, delayed, stale) and clear API/token error states.
- Windows x64 build workflow and Inno Setup installer definition.

## Requirements
- Windows 11 x64.
- .NET 10 SDK (LTS); this supplies the desktop and ASP.NET Core build packs.
- Inno Setup 6 only to compile the optional installer.

Install .NET 10 SDK:
```powershell
winget install --id Microsoft.DotNet.SDK.10 -e
```

## First run
Set a 32+ character secret in both API and desktop environments:
```powershell
$env:PROJECTB_API_TOKEN = 'replace-with-a-long-random-secret-32-chars-minimum'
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

The API binds to loopback at `127.0.0.1:5098` by default. It refuses to start when the token is absent or shorter than 32 characters.

## Server integration endpoint
`POST /api/v1/snapshot` with `Authorization: Bearer <token>` and the JSON contract in `docs/TELEMETRY-CONTRACT.md`.

The server adapter is a separate component. It must use an authorized server telemetry interface. The actual server API and authentication mechanism have not yet been supplied, so no server-specific adapter is claimed as complete.

## Build
```powershell
.\scripts\build-windows.ps1
```
Build outputs are written to `artifacts/`. To create an installer, first publish the API and desktop, install Inno Setup 6, then run:
```powershell
& 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe' .\installer\ProjectB.iss
```

## Tests
```powershell
dotnet run --project .\tests\ProjectB.SmokeTests\ProjectB.SmokeTests.csproj
```

See `docs/ROADMAP.md` for the ten-command plan, `docs/COMMAND-2.md` for this UI refinement, `docs/TELEMETRY-CONTRACT.md` for server integration and `docs/SECURITY.md` for deployment guidance.
