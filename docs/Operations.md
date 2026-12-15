# Local operations and API reference

[Overview](../README.md) · [Architecture](Architecture.md) · [Data](Data.md) · [Guide](Guide.md)

## What starts where

```mermaid
flowchart TD
  PS["start-local.ps1 up"] --> State{"First setup?"}
  State -->|Yes| Init["Generate local secrets and realm import"]
  Init --> Build
  State -->|No| Build["Build Hub and Specialist images"]
  Build --> Up["Compose starts or updates containers"]
  Up --> Realm["Keycloak imports a new realm or reuses its volume"]
  Up --> API["Hub serves compiled React and the API"]
  Up --> Services["Five specialists open their own stores"]
  Realm & API --> Ready["Launcher checks discovery and Hub health"]
  Services --> Test["Verify a signed-in question and its source"]
  Ready --> Test
  Host["Ollama running on Windows"] --> Test
```

The launcher checks Keycloak discovery and Hub health. Those checks do not run inference. Test a question separately after changing a model or service.

| Source | Controls |
| --- | --- |
| [Hub/appsettings.json](../Hub/appsettings.json) | Base URLs, host filtering, topic order and keywords, workspace retention and default AI settings |
| [Hub/appsettings.Local.json](../Hub/appsettings.Local.json) | Local OIDC issuer and backchannel, Compose service URLs, Qwen deployment and persistent chat path |
| [Specialist/appsettings.json](../Specialist/appsettings.json) | Service defaults, manual store, connection string and embedding model |
| [Specialist/appsettings.Local.json](../Specialist/appsettings.Local.json) | Synthetic identity mappings, host Ollama address and volume paths |
| [Compose](../compose.yaml) | Service names, Topic per instance, network boundaries, volume mounts and environment overrides |
| [PowerShell launcher](../start-local.ps1) | Initial credentials and realm import, Compose lifecycle and readiness |
| [CI](../.github/workflows/ci.yml) | React build, .NET build and isolated smoke tests. No deployment step |

ASP.NET loads the base files, then Local overrides, then environment settings. A double underscore in an environment name selects nested configuration. For example, Topics__3__Key is the key for the fourth catalog entry. Arrays merge by position. Keep the catalog, URLs and keys in the same order. Secrets belong outside git. Do not paste rendered Compose configuration into issues.

## HTTP contracts

The browser uses relative paths on the Hub origin. Except for login, discovery, public assets and health, these operations require a session. Admin routes additionally require an administrator. Topic operations always require the corresponding grant.

| Method and path | Input | Result |
| --- | --- | --- |
| GET /health, GET /api/auth | None | Hub liveness or auth mode |
| GET /login, POST /logout | Browser session | OIDC login or logout redirect |
| GET /api/me, GET /api/topics | Session | User summary and permitted topics |
| POST /api/ask | Question, optional topic and chat ID, save and stream flags | Reply or NDJSON stream |
| GET /api/chats | Session | Personal conversation summaries |
| POST /api/chats/search | JSON query string field | Accessible matches in questions and answers |
| GET or DELETE /api/chats/{id} | Owned chat ID | Turns and ratings or deletion |
| POST /api/chats/{id}/ratings/{index} | Zero-based saved turn and vote of 1, -1 or 0 | Upsert or clear a vote |
| GET /api/documents/{topic} | Topic ID | Manual articles |
| GET /api/files/{topic} | Topic ID | Indexed file metadata |
| GET /api/files/{topic}/{file} | Optional seq query parameter | Original or extracted Office passage. PDF page fragments are handled by the browser |
| GET /api/admin/catalog | Administrator | Active topics and unused slots |
| GET or POST /api/admin/users | List or action create, link, grant or bank | Directory records or an administrative change |
| GET or POST /api/admin/documents/{topic} | List or action add, update or remove | Manual source management |
| POST /api/admin/files/{topic}?name=... | URL-encoded filename and raw application/octet-stream body | File ID, version and indexed passage count |
| DELETE /api/admin/files/{topic}/{file} | Topic and file ID | Removes original and passages |
| GET /api/admin/monitor | Administrator | Counts, latency, GPU, recent events and aggregate feedback |

Example request to POST /api/ask from a signed-in browser:

```json
{
  "question": "When is the Aurora launch date at Cedar Bank?",
  "topic": null,
  "save": true,
  "stream": true
}
```

The streaming response uses application/x-ndjson. A plan frame names the topics, token frames carry delta text, and a done frame carries the final reply. Use reply.chatId on the next turn. An error frame can follow a successful HTTP handshake. A non-streaming request returns the reply directly. Source labels, topic IDs and links align by array position. A null link represents an inline source.

Hub calls the private services with X-Service-Key. POST /access and employee administration go to People. POST /ask with retrieveOnly requests evidence from selected specialists. GET /documents, GET or POST /admin and file routes are handled by document specialists. The browser does not need these keys. Health checks omit them.

## Provision another bank

1. Reserve a new immutable ID such as bank-02. Append a slot to the base Topics array with Slot enabled, blank Title, Example, Keywords and Key fields, plus an unused standalone URL.
2. Append the corresponding internal URL in Hub/appsettings.Local.json, for example http://bank-02:8080. The hostname must match the topic ID.
3. Add a service using the Compose agent defaults. Assign its Topic, a dedicated volume mounted at /data and a unique ServiceKey. Add the matching indexed key and dependency to Hub.
4. Extend the launcher's key-generation range for new installations. Add the new secret to the existing protected local.env on an existing installation. The launch script does not regenerate existing credentials.
5. Rebuild the stack, confirm the slot appears under Banks, bind it once and grant access. Test access with two different users. Check that a question about an existing bank never cites the new bank's files.

Never recycle a used slot for a different client. A service's data remains on its volume across restarts.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Browser cannot connect | Run ./start-local.ps1 status and check loopback ports 5210 and 5216. Use 127.0.0.1 for the configured callback |
| Sign-in succeeds but no topics appear | Check the hub realm user UUID, enabled identity, assigned employee and TopicGrants |
| 401 or 403 | Sign in again for an expired session. Check permissions and the same-origin request for a denial |
| 404 on a citation | A new file version may have replaced the old ID. Open Documents and ask again |
| 409 on upload | Another upload is in progress. Retry after indexing completes |
| 422 on an automatic question | Choose a permitted topic, name the bank, or split an ambiguous request |
| 503 or incomplete answer | Check People, the target service, Ollama availability, both model names and host connectivity |
| Dashboard cannot show GPU data | Check Docker GPU access and NVIDIA utility support |
| Data is missing after maintenance | Confirm the Compose project name and volume mappings before importing any data |

Use the [validation guide](Validation.md) to repeat the checks. The local setup has no managed backups or high availability. Shut down writers before making a consistent copy of the volumes and credential directory. Verify restoration in an isolated environment. Do not remove the volumes during ordinary upgrades.
