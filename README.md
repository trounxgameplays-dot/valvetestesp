# Project B — Server Observer

**Overlay 0.12.0** · Windows x64 · .NET 10 · WPF desktop + ASP.NET Core API + CounterStrikeSharp CS2 plugin

Project B is an operator-facing server-observability application. It displays real snapshots and match events sent by a CounterStrikeSharp plugin running inside a CS2 dedicated server that the operator owns or is authorized to administer. It does not attach to, read or write the CS2 client process, inject into the game, install drivers or create an in-game overlay.

## Release downloads

The GitHub Actions workflow publishes:
- `ProjectB-Overlay-0.12.0.exe`: self-contained Windows x64 overlay application. Download and open it directly.
- `ProjectB-Overlay-Package-0.12.0.zip`: same executable plus quick-start and troubleshooting documentation.

See `docs/COMMAND-10.md` and `docs/DEPLOYMENT-CHECKLIST.md`.

## Included

- WPF operator desktop with live map/roster, event timeline, detection review, storage, audit and exports.
- Standalone transparent, click-through, always-on-top Windows CS2 HUD overlay driven by local GSI.
- ASP.NET Core API with SignalR push, HTTP fallback, authenticated telemetry and SQLite persistence.
- CounterStrikeSharp server plugin for authorized server-side player snapshots and round/damage/death/C4 events.
- Measured multi-point map calibration based on real server positions and the operator's exact local map image.
- Explainable detection candidates with event evidence and manual operator review.
- Reader, operator and server credentials separated by role.
- HMAC-SHA256 signed server ingestion with timestamp validation and persistent nonce replay protection.
- CSV/JSON exports, audit history and bounded retention.

## Quick start — overlay only

1. Download `ProjectB-Overlay-0.12.0.exe` and double-click it. No .NET runtime, API, server plugin or terminal command is needed.
2. On first launch the overlay creates its own GSI token and writes a separate `gamestate_integration_projectb.cfg` in your CS2 config folder. Approve the Windows UAC copy prompt if it appears; it copies only the Project B file and leaves Logitech untouched.
3. Start or restart CS2 so it loads the new GSI config. The HUD should change to **GSI CONECTADO**.
4. Run CS2 in borderless/windowed mode if the overlay is not visible over exclusive fullscreen.
5. `Ctrl+Shift+O` hides/shows the HUD; `Ctrl+Shift+E` opens/hides the offline ESP Lab; `Ctrl+Shift+Q` closes the app.

## Full Project B stack

1. Download and run `ProjectB-Setup-0.11.0-rc1.exe`.
2. Choose **Instalação completa** or **Personalizada** only when you also need the existing Observer, API or dedicated-server adapter.
3. Open Start menu → **Configurar credenciais (API ou desktop)**. Use `Combined` on one machine, `ApiHost` on the API machine or `Desktop` on a separate operator workstation.
4. On the API host, set four different secrets (32+ characters each). The desktop-only mode asks for only the operator token.
5. Start **Iniciar API do Project B** on the API host and leave the console window open.
6. Confirm `http://127.0.0.1:5098/health` returns `status: ok`.
7. Open **Project B Observer**.
7. Put the exact top-down map image in `%LOCALAPPDATA%\ProjectB\maps`.
8. Install the adapter on the authorized CS2 dedicated server and use matching server token, signing secret and server ID.

The installer publishes self-contained win-x64 application binaries; the operator machine does not need a separately installed .NET runtime. The .NET 10 SDK is required only to build from source.

## Credentials

The API requires four distinct environment variables on its host:

| Variable | Permission |
|---|---|
| `PROJECTB_API_TOKEN` | Operator: telemetry reads, detection reviews, audit, storage and exports |
| `PROJECTB_READER_TOKEN` | Read-only telemetry and SignalR |
| `PROJECTB_SERVER_TOKEN` | Snapshot and event-batch ingestion only |
| `PROJECTB_SIGNING_SECRET` | Independent HMAC key for server request signatures |

The API also requires `PROJECTB_SERVER_ID`. The desktop uses the operator token, `PROJECTB_API_URL` and the server ID. The game server's local `ProjectBObserver.json` must contain `serverToken`, `signingSecret` and the same `serverId`. Do not put real secrets in Git or chat.

## Network and data

The API binds to `127.0.0.1:5098` by default. HTTP is allowed only on loopback. For remote dedicated servers or remote operators, deploy a trusted HTTPS reverse proxy or private VPN TLS endpoint and restrict access to authorized hosts. The installer does not configure public networking, DNS or certificates.

SQLite is stored by default at:

`%LOCALAPPDATA%\ProjectB\data\projectb-telemetry.sqlite3`

This location belongs to the Windows account running the API. Keep the folder outside Program Files. Uninstalling Project B does not delete the database or local map images.

## CS2 overlay

The installer creates a desktop shortcut named **Project B CS2 Overlay** and automatically opens it after setup. Start **Project B CS2 Overlay** from the Start menu if you close it. On first launch it creates a separate `gamestate_integration_projectb.cfg` for the game path configured in the app. It uses a random local GSI token and a loopback receiver on `127.0.0.1:5105`; the existing Logitech configuration on port 5000 is left untouched. If Windows blocks writing under Program Files, approve the one-time UAC copy prompt. Start CS2; use Ctrl+Shift+O to hide/show the overlay and Ctrl+Shift+Q to exit. Run CS2 in borderless/windowed mode if a topmost desktop overlay does not appear above exclusive fullscreen. The overlay subscribes to local/currently observed player state only; it does not request allplayers positions or hidden enemy information. Full details: `docs/OVERLAY-COMMANDS-1-3.md`. The ESP Lab is a separate synthetic 2D training scene and does not receive enemy positions from GSI; see `docs/ESP-LAB.md`.

## CS2 adapter

Install the adapter files from `cs2-adapter/` into:

`game/csgo/addons/counterstrikesharp/plugins/ProjectB.Cs2Adapter/`

Copy `server-config/ProjectBObserver.example.json` into:

`game/csgo/addons/counterstrikesharp/configs/ProjectBObserver.json`

Use matching server identity and server/signing secrets. Keep `allowLiveMatchTelemetry` false until the dedicated server is private/authorized, HTTPS is ready and a measured map calibration has passed.

The complete Portuguese execution tutorial is in `docs/COMMAND-11.md`. Release, security, calibration and acceptance references: `docs/COMMAND-10.md`, `docs/COMMAND-9.md`, `docs/COMMAND-5.md` and `docs/DEPLOYMENT-CHECKLIST.md`.

## Build and validation

```powershell
dotnet restore ProjectB.sln
dotnet run --project .\tests\ProjectB.SmokeTests\ProjectB.SmokeTests.csproj
```

GitHub Actions publishes the API, desktop and CounterStrikeSharp adapter, compiles the Inno Setup installer and verifies the release contents. A passing CI run verifies compilation and automated tests; it does not claim that a real dedicated server, proxy, certificate, map or live match has already been configured.

The setup executable is currently unsigned because no Authenticode code-signing certificate was supplied. Windows may display an unknown-publisher warning.
