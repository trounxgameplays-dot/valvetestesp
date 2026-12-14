# Security baseline

- Keep telemetry server-to-server; never collect player credentials or Steam session tokens.
- Use a high-entropy `PROJECTB_API_TOKEN` (32+ characters) and rotate it when staff access changes.
- The API binds to `127.0.0.1:5098` by default.
- Remote deployments must use a private VPN and TLS reverse proxy; do not expose the API port directly to the public Internet.
- Firewall the API to authorized adapter and operator hosts only.
- Use server-scoped pseudonymous player IDs.
- Preserve server tick and source metadata so observations can be reproduced.
- Add role-based access control, audit logging, retention limits, and signed adapter payloads before production deployment.
