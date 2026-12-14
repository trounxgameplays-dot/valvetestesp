# Security baseline

- Install the CounterStrikeSharp adapter only on a CS2 dedicated server you own or are authorized to administer.
- Keep telemetry server-to-server; never collect player passwords, session tokens or raw Steam IDs.
- Use a high-entropy PROJECTB_API_TOKEN (32+ characters) and rotate it when staff access changes.
- Keep the API token in local environment configuration and the plugin token in the server's local ProjectBObserver.json. Never commit real credentials or paste them into chat.
- Set PROJECTB_SERVER_ID on the API host and use exactly the same ID in the plugin config and X-ProjectB-ServerId header.
- The API binds to 127.0.0.1:5098 by default.
- Remote API requests must use HTTPS. Prefer a private VPN and restrict the TLS endpoint to the dedicated server and operator host.
- Firewall the API to authorized adapter and operator hosts only.
- Use server-scoped HMAC pseudonymous player IDs; do not transmit raw Steam IDs.
- Live export is disabled by default. Enable it only after verifying that the server is private/authorized, the token is protected and map calibration is correct.
- Preserve server tick and source metadata so observations can be reproduced.
- Add role-based access control, audit logging, retention limits, and signed adapter payloads before wider production deployment.
