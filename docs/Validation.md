# Local validation and security review

Scope: synthetic data on one Windows workstation, Docker Compose, Keycloak, Ollama qwen3:14b and nomic-embed-text. This is an engineering review of local controls. No production approval has been granted.

## Reproduce

Run npm ci in Web, npm run build in Web, dotnet build and dotnet test in the root and node demo.mjs --test. With the local stack and synthetic fixtures available, run the following in the repository root:

```powershell
npm ci --prefix fixtures
node fixtures/seed.mjs --verify
node fixtures/evaluate.mjs
node fixtures/sprint.mjs
./start-guest.ps1 up
node fixtures/smoke.mjs
```

The evaluation saves synthetic answers locally in fixtures/last-run.json, excluded from git. Each case compares the exact topic set with expected IDs and checks a regex against the answer. The final suite uses the browser for a dependent three-service question, saved history after reload, a follow-up, dashboard rendering, cancellation and cross-user isolation. It also checks streaming frames and runs 12 directory questions in batches of three.

| Measurement | Observed |
| --- | --- |
| Initial routing / matched answers | 110 / 107 out of 111 |
| After retrieval and prompt changes | 111 / 111 out of 111 |
| Sequential final P95, client measured | 622 ms |
| Three concurrent requests, 12 directory cases, P95 | 1,576 ms |
| Cloud model charges | None in the local configuration |

The initial misses involved business travel, hybrid working days, complaints and document sharing. The final run reused these cases. The set is weighted toward directory lookups. Matching an expected phrase does not verify every assertion or citation. This is a regression check. It gives no reliability guarantee for unseen documents, sustained load or adversarial prompts. Timings depend on model residency and competing GPU activity.

## Controls checked

- The .NET suite checks deterministic routing and contact lookup, address filtering, the Telegram payload with a fake transport, debug authorization and single-use ticket redemption.
- The two-stack browser smoke test checks operating system theme changes, persistence, mobile width, separate guest histories, bank routing, direct debug denial for guests and Ivan, and administrator trace removal from saved history.
- All five directory tables matched their pre-migration SQLite rows. Both backup archives passed file verification. Restoring the PostgreSQL dump in a disposable container produced 24 employees, two identities, seven grants, one administrator and one bank binding.

- Session owner comes from the validated identity. Database grants are loaded for each API request. Topic selection and specialist destinations remain server controlled. The model never receives credentials or tools for administrative writes.
- Unauthorized file, bank, dashboard and admin requests were denied. An instruction to override bank access did not bypass the grant check. A second user could not read, continue or delete another user's conversation. After HR access was removed, the test conversation disappeared from the list and context API. The CI smoke test also covers an invalid service key path and a mismatched Origin header.
- The dashboard reads event metadata, including the SSO subject, action, topic IDs, status and time. It has no chat body field. Personal chat history is stored separately from event rows in the same local database. The UI abbreviates identifiers. The monitoring API is administrator-only.
- The workspace cleans up old events and inactive conversations on startup and hourly. Deletion removes application rows. It does not securely erase storage, backups or copies users already viewed.

## Remaining risks before any real-data pilot

1. Keycloak development mode, loopback HTTP, plaintext bootstrap credentials, local SQLite volumes and service keys assume a trusted computer. Protect host access, encrypt storage and backups, configure production TLS, rotate secrets and test restore.
2. Topic access includes all documents in a topic. Access is checked when a request starts. A change cannot recall a running stream or already rendered content. History is hidden while a required grant is absent and may become visible after restoration. Replacing or deleting a document invalidates its links but leaves past chat text until deletion or expiry.
3. Document instructions can influence generated text. Keep untrusted uploads out of this environment. Model output is rendered as text and only retrieved metadata supplies links. Extend red-team evaluation, review file isolation, add content moderation and audit policy with the data owner before expansion.
4. Local administrators can grant themselves topics and see activity metadata. Review separation of duties, privacy requirements and the retention period. Obtain explicit data-owner approval before importing corporate or client records.
