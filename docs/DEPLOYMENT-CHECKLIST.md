# Deployment and operator acceptance checklist

Use this checklist on the Windows operator machine and the authorized CS2 dedicated server. The full step-by-step guide is `docs/COMMAND-11.md`. Do not enable live export until the credential, HTTPS and map-calibration checks are complete.

## A. Windows release installation

- [ ] Confirm Windows x64.
- [ ] For the overlay-only use case, keep the default **Somente Overlay CS2 (recomendado)** setup type.
- [ ] Select and install the **Project B CS2 Overlay** component.
- [ ] Download the Project B setup executable from the official private GitHub Actions artifact.
- [ ] Verify the downloaded file came from the Project B repository workflow. The current release candidate is not Authenticode-signed; Windows may display an unknown-publisher warning.
- [ ] Run setup and choose the components required on this machine: desktop, API, CS2 adapter files and/or documentation.
- [ ] Open the Start menu and locate the Project B shortcuts.
- [ ] Run `Test-ProjectBInstallation.ps1` from the installed `scripts` folder.
- [ ] Keep the SQLite data folder outside Program Files. Default: `%LOCALAPPDATA%\ProjectB\data\projectb-telemetry.sqlite3`.

## B. API host credentials

- [ ] Run `Configure-ProjectB.ps1 -Role ApiHost` under the Windows account that will run the API (or use `Combined` for one local API+desktop host).
- [ ] Set one server ID, no longer than 80 characters.
- [ ] Set four different secrets, each at least 32 characters: operator, reader, server and signing.
- [ ] Protect the Windows account and do not share the credential values in chat or commit them to Git.
- [ ] Sign out and sign back in if Windows-launched shortcuts do not see the newly saved user environment variables.
- [ ] Start the API using the Start menu shortcut.
- [ ] Confirm `http://127.0.0.1:5098/health` returns `status: ok`.
- [ ] Confirm the API window remains open and there are no missing-secret errors.
- [ ] Confirm SQLite is created under the API process account's Local AppData or the configured `PROJECTB_DATA_DIR`/`PROJECTB_DATABASE_PATH`.

## C. CS2 overlay

- [ ] Start **Project B CS2 Overlay** from the Start menu.
- [ ] Approve the one-time UAC prompt if Windows must copy its dedicated GSI config into the protected CS2 folder.
- [ ] Confirm `%LOCALAPPDATA%\\ProjectB\\gsi-token.txt` exists; do not share it.
- [ ] Confirm the separate `gamestate_integration_projectb.cfg` was written under `game\\csgo\\cfg`.
- [ ] Start CS2 and confirm the overlay status changes to GSI connected.
- [ ] Use Ctrl+Shift+O to hide/show and Ctrl+Shift+Q to exit.
- [ ] For best compatibility, run CS2 in borderless/windowed mode; topmost desktop windows are not guaranteed above exclusive fullscreen.
- [ ] The GSI config intentionally requests the local/currently observed player only, not allplayers or hidden positions.

## C. Operator desktop

- [ ] Open Project B Observer under the same Windows account configured above.
- [ ] Confirm it uses `PROJECTB_API_URL`, `PROJECTB_API_TOKEN` and `PROJECTB_SERVER_ID`.
- [ ] Confirm the status panel reports the API reachable.
- [ ] Confirm SignalR connects or the HTTP fallback remains active.
- [ ] Keep the desktop operator token separate from the read-only token.

For a separate operator workstation, run `Configure-ProjectB.ps1 -Role Desktop`. It asks only for the API URL, server ID and operator token. Never copy the server token or HMAC signing secret to a workstation that does not run the dedicated server or API.

## D. HTTPS and network

- [ ] Keep loopback HTTP only when all components communicate on the same machine.
- [ ] For remote server/operator access, put the API behind a trusted HTTPS reverse proxy or private VPN TLS endpoint.
- [ ] Restrict inbound network access to the dedicated server and operator hosts.
- [ ] Do not expose the API over public plain HTTP.
- [ ] Confirm the dedicated server clock is synchronized; signed requests tolerate at most 90 seconds of skew.

The API itself binds to `127.0.0.1:5098` by default. Remote HTTPS termination is an operator deployment responsibility and must be configured before using a remote CS2 server.

## E. CS2 dedicated server

- [ ] Confirm the server is private and administered by the operator.
- [ ] Install Metamod:Source and a compatible CounterStrikeSharp runtime.
- [ ] Copy the adapter DLL, contracts DLL and dependency manifest into the CounterStrikeSharp plugin folder.
- [ ] Copy the example config into the CounterStrikeSharp configs folder.
- [ ] Set `apiUrl`, `serverToken`, `signingSecret`, `serverId` and `matchId` in the server-local config.
- [ ] Use exactly the same server token and signing secret as the API host.
- [ ] Keep `allowLiveMatchTelemetry` false until calibration and network verification are complete.
- [ ] Grant `@projectb/calibrate` only to the authorized administrator who will record landmarks.
- [ ] Reload the plugin and confirm it loads without configuration or version errors.

## F. Calibration and live acceptance

- [ ] Put the exact top-down map image in the operator's local maps folder.
- [ ] Record at least four non-collinear landmarks, preferably six to ten, using the real server-side admin position.
- [ ] Finish calibration and confirm the transform passes the residual checks.
- [ ] Enable live telemetry in the server-local config only after the previous steps pass.
- [ ] Confirm the API receives fresh snapshots from the correct server ID.
- [ ] Confirm player positions are mapped plausibly and no fabricated map transform is being used.
- [ ] Confirm round, damage, death and objective events arrive with server tick metadata.
- [ ] Confirm events and snapshots survive an API restart.
- [ ] Confirm detection signals show evidence and are manually reviewed; never treat a candidate signal as proof on its own.
- [ ] Confirm CSV/JSON export works and audit entries are recorded.

## G. Upgrade and rollback

- [ ] Back up the SQLite database using a WAL-aware SQLite backup procedure while the API is running.
- [ ] Stop the API and reload/stop the CS2 adapter before replacing binaries.
- [ ] Preserve `%LOCALAPPDATA%\ProjectB\data` and the server's local config/calibration.
- [ ] Install the new release candidate over the existing application folder.
- [ ] Restart the API and adapter, then repeat health, transport and telemetry checks.
- [ ] If rollback is required, reinstall the previous package and restore only a verified SQLite backup. Do not delete user data as part of normal uninstall.

## Acceptance boundary

CI proves that the source compiles, automated smoke tests pass and the Windows artifacts can be published. It does not prove that a particular CS2 server, reverse proxy, certificate, private firewall, map image or match has been configured. Those items must be checked on the actual deployment.
