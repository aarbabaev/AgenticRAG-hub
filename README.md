# Arm.AI Hub

Founded by [Arman](https://github.com/aarbabaev).

[Open the public demo](https://arm.ai-hub.aarbabaev.dev/) · [Guest login](https://auth.arm.ai-hub.aarbabaev.dev/) · [Deployment and isolation](docs/PublicDemo.md) · [Domain roadmap](docs/Roadmap.md)

The shared demo login is **guest** with password **TryArmAI**. Each browser session has its own chat history. Use fictional data only. The internal Keycloak environment stays on loopback. Run `./start-guest.ps1 up` to enable the separate local preview at http://127.0.0.1:5218.

An internal knowledge assistant with English sample content. All policies, people and bank projects are fictional. This is a local prototype, unsuitable for confidential data.

[Delivery board](https://github.com/users/aarbabaev/projects/4/views/2) · [Agent profiles and skills](AGENTS.md) · [Previous Azure concept](docs/Azure.md)

![Arm.AI Hub workspace with the five seeded topics](docs/images/workspace.png)

## Documentation

| Start here | What you will find |
| --- | --- |
| [User and admin guide](docs/Guide.md) | Screenshots, login, chat search, feedback, permissions and document publishing |
| [Architecture](docs/Architecture.md) | All runtime services, Keycloak, model selection and an end-to-end Aurora request |
| [Data sources and retrieval](docs/Data.md) | PostgreSQL relationships, original files, indexing, ranking, citations and retention |
| [Operations and API](docs/Operations.md) | Startup, configuration, endpoints, adding a bank and troubleshooting |
| [Security review and tests](docs/Validation.md) | Tested controls, evaluation results and remaining risks |

## Local hosting on Windows

The active stack uses Docker Desktop with Linux containers, PowerShell 7 and Ollama on the same computer. No Azure resource, cloud inference key or external identity tenant is required. Initial setup downloads missing container images and packages. Start Docker Desktop and Ollama, then run from the repository root:

```powershell
ollama list
# Only if the model is missing:
# ollama pull qwen3:14b
# ollama pull nomic-embed-text
./start-local.ps1 up
```

Open [Arm.AI Hub](http://127.0.0.1:5210) and select **Sign in with Keycloak**. Use the generated credentials in `%LOCALAPPDATA%\AgenticRAG-hub\accounts.txt`. Anna (username `anna`) manages the hub. Ivan (`ivan`) has People and HR. Keycloak administration uses a separate master realm account at http://127.0.0.1:5216/admin/. For a new employee create a user in the hub realm, then link the Keycloak user UUID under Access.

Only Hub and Keycloak publish loopback ports. The five specialist containers use private Compose DNS. Ollama is reached through host.docker.internal. The two appsettings.Local.json files select the model and provider. The launcher generates independent service credentials and the OIDC client secret outside the checkout. Protect the local state directory, which contains plaintext bootstrap passwords. Do not use these HTTP development settings on a shared network.

Use `./start-local.ps1 status`, `./start-local.ps1 restart` and `./start-local.ps1 down`. Run `up` after code or configuration changes. Docker named volumes retain chats, ratings, the PostgreSQL directory, source edits and Keycloak data across restarts and shutdowns. Preserve those volumes and the local state directory together. Avoid removing volumes. Keep Docker Desktop and Ollama running for inference. A cold model may take longer to answer.

## Standalone development and CI

Smoke tests use ports 15210–15215 and a local embedding stub. Stop Compose before running the standalone demo because both interactive launchers use port 5210. This separate developer mode uses simulated identities, independent test data and no local model.

Use .NET 10 SDK and Node.js 24 with npm. From the repository root:

```sh
cd Web
npm ci
npm run build
cd ..
dotnet build
node demo.mjs --test
node demo.mjs
```

Open http://127.0.0.1:5210 and choose Anna Volkova (all four topics) or Ivan Petrov (People and HR). Sign out to switch profiles. Stop with Ctrl+C. The launcher starts six .NET processes including a spare bank service. It only uses Node for orchestration. The test creates an isolated SQLite database and checks authorization in an active session.

## Request flow

```mermaid
flowchart LR
  UI[React] --> Hub[.NET Hub]
  Hub --> Keycloak[Local Keycloak SSO]
  Hub -->|Check grants on every request| People
  People --> DB[(PostgreSQL)]
  Hub -->|Authorized topics| Router[Router]
  Router --> People
  Router --> Policy[Client policies]
  Router --> HR[HR procedures]
  Router --> Bank[ArMoney Bank]
  Router -.-> AI[Local Ollama]
  Router --> Cedar[Cedar Bank]
  Cedar -.-> AI
  HR -.-> AI
  Policy -.-> AI
  Bank -.-> AI
```

Hub serves the React build and handles the session. Each request resolves an employee from the Keycloak subject in the local realm. Only granted catalog entries reach the browser and model. A manual topic skips classification but still requires permission. No model can supply a target URL. An unavailable permission service blocks access. Reload to refresh a stale sidebar after a grant change.

| Topic ID | Standalone port | Example | Retrieval |
| --- | --- | --- | --- |
| people | 5211 | Who is Vasya Pupkin? | Employee profiles with manager and direct reports |
| policy | 5212 | What are the policies for working with clients? | Client engagement and compliance documents |
| hr | 5213 | How do I request annual leave? | Internal procedures |
| bank-zpb | 5214 | What projects are active at ArMoney Bank? | Client project briefs |
| bank-01 | 5215 | When does Aurora launch at Cedar Bank? | Reserved until assigned. The sample loader binds Cedar Bank |

Each topic runs a separate Specialist instance. The Hub builds a bounded plan of up to six unique topics from the accessible catalog. It uses named banks and configured phrases first and asks the model for a list of IDs when no rule matches. Independent retrieval runs concurrently. For a project lead and manager lookup, Hub extracts the lead name from a structured bank result before querying People. The local Hub model synthesizes one answer from the returned passages. Each citation retains its source topic. Selecting a topic explicitly confines the request to that topic.

Try **Who is responsible for the Aurora project at Cedar Bank, who is their manager, and what is the client escalation policy?** Then ask **What is the email of that project lead?**

## Chats and monitoring

The browser streams newline-delimited JSON from POST /api/ask with stream and save enabled. The API also accepts non-streaming calls. Supply chatId to continue an existing conversation. Inference uses the last four turns to rewrite follow-ups. Conversations are capped at 80 turns. Stop cancels the current request. The server persists completed answers in the hub-data volume. Select an item under Recent chats to reopen it or use the trash icon to delete it. Switching topics starts a separate chat.

Admin panel → Monitoring shows requests, errors, denials, P95 latency, topic counts, recent audit events and live GPU readings. The dashboard samples the latest 10,000 events in 24 hours. The NVIDIA utility capability requires Docker Desktop GPU support on this workstation. Settings for workspace storage and the 30-day retention window are in Hub/appsettings files.

See [security review and validation](docs/Validation.md) for limitations and reproducible tests.

## Indexed files and citations

Under Admin panel → Documents choose a topic, select a file and press **Upload and index**. An administrator also needs a grant for the selected topic. Every member of that topic can read the entire original file, including content omitted from search. Only upload trusted, sanitized samples. Never rely on hidden workbook cells for confidentiality.

- Text PDFs link directly to the original page. Scanned images need OCR before upload.
- DOCX citations open the extracted paragraph. Layout-dependent page numbers are unavailable.
- XLSX citations show a worksheet row with header context. Use one header row per sheet. Formulas use saved values. Formatting and charts are not interpreted.
- The Documents view opens or downloads originals. Replacing a filename increments its version and invalidates old links. Only the current version is retained. Deleting a file removes its chunks and original in the same SQLite transaction.
- Limits per upload are 10 MiB, 250 PDF pages, 500 passages and 40 MB expanded Office data. Legacy DOC and XLS are unsupported.

Each Specialist keeps a separate SQLite index alongside its manual snapshot. Ollama computes nomic-embed-text embeddings locally. Search ranks passages by cosine similarity and keyword overlap, combines them with relevant manual entries and sends the selected text to the local chat model. Exact vector scanning is intended for small collections. The links identify retrieved evidence. Verify the answer against the source.

## Reproducible synthetic data

The nine files in [fixtures](fixtures) contain fictional data. With the Windows Compose stack running and Chrome installed, run these from the repository root:

```powershell
npm ci --prefix fixtures
node fixtures/seed.mjs --seed --verify
```

Seeding uses the local Anna test account. It creates missing employees, connects Cedar Bank to bank-01, assigns Anna access and skips existing filenames. It refuses to reuse a slot assigned to another bank. Verification checks four answers and citations, replaces and deletes a unique temporary file and tests Ivan's restrictions. To regenerate binary fixtures, run fixtures/generate.py with python-docx, openpyxl and reportlab installed.

Try these questions in the matching topic or with automatic routing:

- What is the home office equipment reimbursement cap?
- How early should I request an interpreter for a client workshop?
- When is the Aurora launch date at ArMoney Bank?
- When is the Aurora launch date at Cedar Bank?
- Who is Maya Chen?

## Database permissions

People uses a private PostgreSQL database in Compose and `Specialist/people.db` in standalone mode. Employees contain FirstName, LastName, Email, nullable PasswordHash, JobTitle and ManagerId. SSO owns authentication. Never store plaintext passwords. Reporting lines do not imply access. Identities maps a subject to an employee. TopicGrants grants one topic per row. Unknown users and disabled identities have no permissions.

Run the following statements individually against the local demo database to grant and then revoke policy access for Ivan. No application restart is needed.

```sql
INSERT OR IGNORE INTO TopicGrants(EmployeeId, TopicId) VALUES (5, 'policy');
DELETE FROM TopicGrants WHERE EmployeeId = 5 AND TopicId = 'policy';
```

## Admin panel

Sign in as Anna Volkova in the local demo. Ivan Petrov has no admin rights. The Administrators table maps a trusted identity subject to admin privileges. An enabled identity is required. Bootstrap a real administrator separately through a trusted database migration. The panel cannot grant the administrator role. An administrator can assign topic access to themselves, so restrict this role to trusted staff.

- **Employees** creates an employee with an optional manager. Create the Keycloak account separately.
- **Access** links an unlinked employee to an existing SSO user UUID and grants or revokes topics immediately. Closing the panel after edits refreshes the workspace. Saved conversations remain subject to current permissions.
- **Banks** binds a unique bank name to an unused service slot. Each slot is dedicated to one bank. A clean install has one spare instance, bank-01. The fixtures assign it to Cedar Bank. No access is granted automatically. Assign permissions under Access.
- **Documents** manages plain text and comma-separated keywords within granted document topics. Titles identify sources. Publishing replaces the local per-topic snapshot atomically. Edited snapshots under /data/documents in Compose or Specialist/.local/documents in standalone mode take precedence over seed files. Use the Indexed files section for PDF, DOCX and XLSX.

To provision more capacity, add a Topics entry matching bank-01 in Hub/appsettings.json with a unique ID and URL. Keep Slot true and include the empty metadata fields. Restart the demo launcher. For Compose add the service, data volume, corresponding Local URL and a unique service key to both the launcher and the local environment file. Use one writer per store until a transactional shared storage provider is available. Never reassign a used slot or ship real client data in an image.

Next candidates include IT help desk, expenses and travel, product documentation, learning, procurement and legal templates. Separate topics when ownership or permissions differ.
