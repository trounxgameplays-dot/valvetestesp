# Security baseline

## Separate credentials and roles

The API requires four distinct secrets, each with at least 32 characters:

- `PROJECTB_API_TOKEN`: operator credential for the WPF desktop. It can review detections, inspect audit/storage data and export records.
- `PROJECTB_READER_TOKEN`: read-only access to snapshots, events, detections and the read-only SignalR stream. It cannot review, inspect audit/storage or export.
- `PROJECTB_SERVER_TOKEN`: server-adapter credential. It can only submit snapshot and event batches.
- `PROJECTB_SIGNING_SECRET`: independent HMAC key used to sign each adapter request. It must not equal any bearer token.

The API refuses startup when a credential is missing, shorter than 32 characters or reused for another role. These are role-level shared credentials, not individual user accounts; do not treat audit labels as personal attribution.

Keep operator/reader secrets on trusted desktop hosts. Put only the server token and signing secret in the dedicated server's local `ProjectBObserver.json`. Never commit actual credentials or paste them into chat. Use separate secrets for each deployment.

## Signed server requests and replay protection

Every snapshot and event-batch POST is serialized once and signed over the exact body bytes, HTTP method, request path/query, server ID, Unix timestamp and a cryptographically random nonce. The API checks the HMAC in constant time, requires the configured server ID, and rejects timestamps outside a 90-second window. Nonces are stored transactionally in SQLite and remain rejected across API restarts until their three-minute expiry.

The adapter sends these headers: `X-ProjectB-ServerId`, `X-ProjectB-Timestamp`, `X-ProjectB-Nonce` and `X-ProjectB-Signature`. The bearer token and HMAC secret are independent controls: both are required for server ingestion.

## Network and server boundaries

- Install the CounterStrikeSharp adapter only on a private CS2 dedicated server you own or are authorized to administer.
- Keep telemetry server-to-server; never collect player passwords, session tokens or raw Steam IDs.
- Set `PROJECTB_SERVER_ID` on the API host and use exactly the same ID in the plugin config and `X-ProjectB-ServerId` header.
- The API binds to `127.0.0.1:5098` by default.
- The Bot ESP receiver defaults to `127.0.0.1:5106`. Remote mode is optional and binds only to one selected private/VPN IPv4 address while accepting one exact dedicated-server source IP.
- Bot ESP remote transport is plain HTTP with a bearer token, not TLS. Use an encrypted VPN tunnel (WireGuard/Tailscale) or an isolated test network; never port-forward TCP 5106 or expose it to the public internet.
- The server config's `botEspEndpoint` is the overlay computer's private/VPN IP. The dedicated-server IP in the overlay settings is the allowlisted source address.
- Remote API and SignalR connections must use HTTPS. Prefer a private VPN and restrict the TLS endpoint to the dedicated server and operator host.
- The desktop uses `PROJECTB_API_TOKEN`; a read-only integration may use `PROJECTB_READER_TOKEN`.
- The dedicated server uses `serverToken` and `signingSecret` in its local config. Do not put the operator or reader token on the game server.
- SignalR subscriptions are server-scoped. Reader and operator credentials can subscribe; the hub exposes telemetry events and no operator mutation methods.
- Calibration commands are protected by the dedicated CounterStrikeSharp permission `@projectb/calibrate`. Give it only to named administrators of the private server.
- Calibration marks are captured from the authorized admin's server-side pawn only. Do not enable calibration or telemetry features on public/third-party matches.
- Map images remain on the operator workstation and are not uploaded to the server or API.
- The affine calibration is saved only after the minimum four measured landmarks pass residual error checks.
- Firewall the API to authorized adapter and operator hosts only; restrict the SQLite folder to the API service identity and trusted administrators.
- Use server-scoped HMAC pseudonymous player IDs; do not transmit raw Steam IDs.
- Live export is disabled by default. Enable it only after verifying that the server is private/authorized, credentials are protected and map calibration is correct.
- Rotate all four secrets together when a deployment is suspected to be compromised. Update API environment variables and server-local config as one coordinated change, then restart the API and reload the adapter.
- Preserve server tick and source metadata so observations can be reproduced.

## Generate independent secrets on Windows

Run this PowerShell command four times and keep each generated value separate:

```powershell
[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
```

Do not share the values in chat or store them in Git. See `docs/COMMAND-9.md` for the exact environment variable setup and server config fields.
