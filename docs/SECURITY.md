# Security baseline

- Install the CounterStrikeSharp adapter only on a private CS2 dedicated server you own or are authorized to administer.
- Keep telemetry server-to-server; never collect player passwords, session tokens or raw Steam IDs.
- Use a high-entropy PROJECTB_API_TOKEN (32+ characters) and rotate it when staff access changes.
- Keep the API token in local environment configuration and the plugin token in the server's local ProjectBObserver.json. The desktop reads the token from its local environment. Never commit real credentials or paste them into chat.
- Set PROJECTB_SERVER_ID on the API host and use exactly the same ID in the plugin config, desktop environment and X-ProjectB-ServerId header.
- The API binds to 127.0.0.1:5098 by default.
- Remote API and SignalR connections must use HTTPS. Prefer a private VPN and restrict the TLS endpoint to the dedicated server and operator host.
- Both /api/* and /hubs/telemetry require the bearer token. SignalR connections are assigned to the group for the configured server ID; mismatched IDs are rejected.
- Server SignalR keepalive is 10 seconds and the client timeout is 35 seconds. The desktop reconnects automatically, then retries manually with a maximum 30-second delay.
- Calibration commands are protected by the dedicated CounterStrikeSharp permission @projectb/calibrate. Give it only to named administrators of the private server.
- Calibration marks are captured from the authorized admin's server-side pawn only. Do not enable calibration or telemetry features on public/third-party matches.
- Map images remain on the operator workstation and are not uploaded to the server or API.
- The affine calibration is saved only after the minimum four measured landmarks pass residual error checks. Failed/unsaved sessions are discarded without replacing a prior valid transform.
- Firewall the API to authorized adapter and operator hosts only.
- Use server-scoped HMAC pseudonymous player IDs; do not transmit raw Steam IDs.
- Live export is disabled by default. Enable it only after verifying that the server is private/authorized, the token is protected and map calibration is correct.
- Preserve server tick and source metadata so observations can be reproduced.
- Complete role-based access control, individual operator attribution and signed adapter payloads before wider production deployment. SQLite audit logging and bounded retention are implemented in Command 8.
