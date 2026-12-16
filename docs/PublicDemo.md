# Public demo

[Open the hub](https://arm.ai-hub.aarbabaev.dev/) · [Sign in](https://auth.arm.ai-hub.aarbabaev.dev/) · [Internal stack](Architecture.md)

The login hint is public by design. Use **guest** and **TryArmAI**. Do not use internal credentials, personal data or client documents. The demo is available while this computer, Docker Desktop, the Cloudflare connector and Ollama are running.

## Request flow

```mermaid
sequenceDiagram
    participant B as Browser
    participant W as Cloudflare Worker
    participant T as Cloudflare Tunnel
    participant G as Guest Hub
    participant P as Guest People
    participant S as Guest specialists
    B->>W: Open app
    W->>T: Forward host, client IP and edge key
    T->>G: Loopback port 5219
    G-->>B: Sign-in host configuration
    B->>W: Submit demo login at auth host
    W->>G: Forward through tunnel
    G-->>B: One-time code in app URL fragment
    B->>G: Exchange code at app host through Worker
    G-->>B: Host-only guest cookie
    opt Telegram configured and visitor IP differs
        G->>Telegram: Sign-in time, IP, network, location and client
    end
    B->>G: Ask a question through Worker
    G->>P: Load synthetic guest grants
    G->>S: Retrieve authorized evidence
    G->>Ollama: Compose answer
    G-->>B: Stream answer and citations
```

The [Worker](../edge/worker.js) uses an allowlist of request headers and sets the client IP from the Cloudflare request. The tunnel route is arm-hub-origin.aarbabaev.dev → http://127.0.0.1:5219. [GuestDemo](../Hub/GuestDemo.cs) validates the edge secret before accepting routing headers. Auth and app requests are separated by hostname. The browser removes the one-time code from the address bar before exchanging it. It expires after 60 seconds. The app session lasts 45 minutes.

## Data and limits

- The public Compose project is arm-public. The separate arm-guest preview listens at http://127.0.0.1:5218. Neither mounts the internal database, Keycloak realm, document volumes or internal keys. All three environments share the host GPU and model server.
- Public sessions use random chat owners and a shared synthetic directory grant. They can query People, client policies, HR and ArMoney Bank. The guest stack starts with bundled JSON and eight sample employees. It has no uploaded internal files. Admin and Debug Mode are unavailable.
- Guest application storage is temporary. Restarting the guest containers clears their in-memory volumes. Hourly cleanup removes inactive chats older than one day. Never submit private material. The public contact lookup reads AdministratorEmail from Hub settings.
- Each IP has five login and exchange requests combined per minute, twelve questions per minute and 180 other requests per minute. Three simultaneous question requests are allowed per instance. Shared NAT may cause visitors to share limits.

## Operation

Run PowerShell 7 in the repository root. Keep credentials outside the checkout. Use `./start-guest.ps1 init` for a local preview configuration and `./start-guest.ps1 up` to start it. For a public instance, use separate random service keys in **%LOCALAPPDATA%/AgenticRAG-hub/public.env**. Copy the preview template only on initial setup, regenerate GUEST_KEY_0 through GUEST_KEY_3 and set these additional values.

| Variable | Setting |
| --- | --- |
| DEMO_PORT | 5219 |
| DEMO_HOST | arm-hub-origin.aarbabaev.dev |
| DEMO_ORIGIN | https://arm.ai-hub.aarbabaev.dev |
| AUTH_ORIGIN | https://auth.arm.ai-hub.aarbabaev.dev |
| EDGE_KEY | Random 32-byte hex value shared only with the Worker secret binding |
| EXCLUDED_IP | Owner's public IPv4 or IPv6 address |
| TELEGRAM_TOKEN, TELEGRAM_CHAT_ID | Optional bot token and private recipient chat ID |

Create a Telegram bot through BotFather, start a conversation with it and set both values in the local file. The bot sends the guest login, source IP, approximate country and city, network operator, HTTPS method, recognized browser and OS, and Dubai time (UTC+4). Cloudflare supplies the network data at ticket exchange. A VPN may identify its exit network. Missing details appear as a dash. The message excludes raw user agents, questions and answers. Restrict the Telegram chat to the owner. Optional TELEGRAM_FORMAT placeholders are {0} for IP, {1} for location, {2} for network, {3} for client and {4:yyyy-MM-dd HH:mm:ss} for Dubai time. TELEGRAM_LOCALE selects en or ru country names. TELEGRAM_CITY_NAMES supports pipe-separated city aliases such as Dubai=DXB. The owner exclusion is an exact address match. Update it if the address changes. Missing settings disable notifications. Delivery failures produce a generic warning and leave sign-in working.

```powershell
./start-guest.ps1 up -Public
./start-guest.ps1 status -Public
node fixtures/public-smoke.mjs
```

The public smoke test creates a guest session and can trigger a notification. To stop public service run `./start-guest.ps1 down -Public`. Leave the shared tunnel and other applications intact. To change the Worker, place only the matching EDGE_KEY in the local edge.json file, then run `wrangler deploy -c edge/wrangler.jsonc --secrets-file "$env:LOCALAPPDATA/AgenticRAG-hub/edge.json"` with a Cloudflare account authorized for this zone. The custom domain settings are in [wrangler.jsonc](../edge/wrangler.jsonc). Restrict access to local state files. Never publish Compose configuration output.
