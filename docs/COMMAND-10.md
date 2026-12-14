# Command 10 — Windows x64 release candidate and installer

Release candidate: **0.10.0-rc1**

Command 10 packages the API, desktop observer and CS2 adapter into a Windows x64 release. The setup executable is built by Inno Setup during GitHub Actions; it is not a mock installer or a manually assembled placeholder.

## Deliverables

- `ProjectB-Setup-0.10.0-rc1.exe`: Windows x64 installer with selectable components.
- `ProjectB-Release-Candidate-0.10.0-rc1.zip`: installer plus server adapter, server config template, README and operator documentation.
- Self-contained .NET 10 API executable and WPF desktop executable.
- CounterStrikeSharp adapter DLLs and dependency manifest.
- Credential configuration, API startup/shutdown and installation verification PowerShell scripts.
- Deployment checklist and security/deployment documentation.

## Installer components

The installer offers:
- Project B Observer desktop.
- Local telemetry API.
- CS2 dedicated-server adapter files.
- Documentation, configuration examples and scripts.

The installer places application files under Program Files. User match data and SQLite stay outside the install folder, under the API process account's Local AppData by default. Uninstalling the application does not delete the database or map images.

## Initial setup

1. Install the components required on the Windows host.
2. Open the Start menu and run **Configurar credenciais**.
3. Set the server ID, API URL and four different secrets. Each secret must be at least 32 characters.
4. Start **Iniciar API do Project B** and keep the console open.
5. Confirm `http://127.0.0.1:5098/health` returns status `ok`.
6. Open **Project B Observer**.
7. Place the exact top-down map image in `%LOCALAPPDATA%\ProjectB\maps`.
8. Configure the dedicated server plugin with matching `serverToken`, `signingSecret` and `serverId`.

For a separate API host, desktop workstation and CS2 server, set the credentials in the Windows account that runs each process. The API process must receive all four API secrets. The desktop needs only the operator token, API URL and server ID. The CS2 server config needs only the server token, signing secret and server identity.

## Important network boundary

The API binds to `127.0.0.1:5098` by default. This is intentional. For a remote CS2 server or remote operator workstation, configure a trusted HTTPS reverse proxy or private VPN TLS endpoint and firewall access to authorized hosts. Do not change to public plain HTTP. The installer does not automatically create DNS, certificates, firewall rules or an internet-facing endpoint.

## Runtime and data

Both Windows executables are published self-contained for win-x64, so the operator machine does not need a separately installed .NET runtime. Building from source requires the .NET 10 SDK.

SQLite defaults to `%LOCALAPPDATA%\ProjectB\data\projectb-telemetry.sqlite3` for the Windows account running the API. Do not copy only the main database file while WAL mode is active. Uninstalling does not remove user data.

## Build pipeline and verification

GitHub Actions:
1. Restores the solution and runs smoke tests.
2. Builds the CounterStrikeSharp adapter.
3. Publishes self-contained API and desktop executables.
4. Assembles the installer input folders.
5. Compiles the Inno Setup installer executable.
6. Verifies required executables and package outputs exist.
7. Produces the release ZIP and uploads all Windows x64 artifacts.

The workflow does not sign the setup executable. An Authenticode signing certificate and protected CI signing secret were not provided, so Windows may show an unknown-publisher warning. Obtain and configure a code-signing certificate before public distribution.

See `docs/DEPLOYMENT-CHECKLIST.md` for the operator acceptance, calibration, rollback and live-server checks.


## Separate-host configuration modes

The credential helper supports three modes:

- `Combined` (default): one Windows account runs both the API and desktop; configure all four different API secrets.
- `ApiHost`: run on the Windows account that starts the API; configure the operator, reader, server and HMAC secrets.
- `Desktop`: run on a separate operator workstation; configure only the operator token, API URL and server ID. This mode does not request or store the server token or HMAC secret.

Examples:

```powershell
.\Configure-ProjectB.ps1 -Role ApiHost
.\Configure-ProjectB.ps1 -Role Desktop
```

The API reads user-scoped environment variables from the account that launches it. When installed as a Windows service running under another account, configure the required variables for that service account instead. User-scoped environment values are not encrypted by this helper; protect the Windows profile and the host with normal Windows account controls.
