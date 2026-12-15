# AgenticRAG-hub

An internal knowledge assistant with English sample content. All policies, people and bank projects are fictional. This is a local prototype, unsuitable for confidential data.

[Delivery board](https://github.com/users/aarbabaev/projects/4/views/2) · [Agent profiles and skills](AGENTS.md) · [Previous Azure concept](docs/Azure.md)

## Local hosting on Windows

The active stack uses Docker Desktop with Linux containers, PowerShell 7 and Ollama on the same computer. No Azure resource, cloud inference key or external identity tenant is required. Initial setup downloads missing container images and packages. Start Docker Desktop and Ollama, then run from the repository root:

```powershell
ollama list
# Only if the model is missing:
# ollama pull qwen3:14b
./start-local.ps1 up
```

Open [AI Hub](http://127.0.0.1:5210) and select **Sign in with Keycloak**. Use the generated credentials in `%LOCALAPPDATA%\AgenticRAG-hub\accounts.txt`. Anna (username `anna`) manages the hub. Ivan (`ivan`) has People and HR. Keycloak administration uses a separate master realm account at http://127.0.0.1:5216/admin/. For a new employee create a user in the hub realm, then link the Keycloak user UUID under Access.

Only Hub and Keycloak publish loopback ports. The five specialist containers use private Compose DNS. Ollama is reached through host.docker.internal. The two appsettings.Local.json files select the model and provider. The launcher generates independent service credentials and the OIDC client secret outside the checkout. Protect the local state directory, which contains plaintext bootstrap passwords. Do not use these HTTP development settings on a shared network.

Use `./start-local.ps1 status`, `./start-local.ps1 restart` and `./start-local.ps1 down`. Run `up` after code or configuration changes. Docker named volumes retain the SQLite directory, source edits and Keycloak data across restarts and shutdowns. Preserve those volumes and the local state directory together. Avoid removing volumes. Keep Docker Desktop and Ollama running for inference. A cold model may take longer to answer.

## Standalone development and CI

Stop Compose first because both launchers use port 5210. This separate developer mode uses simulated identities, independent test data and no local model.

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
  People --> DB[(SQLite)]
  Hub -->|Authorized topics| Router[Router]
  Router --> People
  Router --> Policy[Client policies]
  Router --> HR[HR procedures]
  Router --> Bank[ZhopPromBank]
  Router -.-> AI[Local Ollama]
  People -.-> AI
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
| bank-zpb | 5214 | What projects are active at ZhopPromBank? | Client project briefs |

Each topic runs a separate Specialist instance. Offline routing matches configured phrases and asks for clarification on ambiguity. The specialist retrieves up to three top-scoring sources by keyword. Without a model it returns extracts. With AI enabled it sends those extracts and the question to the configured deployment. The service attaches titles from retrieval. Conversations are displayed locally and questions are processed independently. There is no vector index, multi-step planner or file ingestion yet.

## Database permissions

People owns `/data/people.db` in Compose and `Specialist/people.db` in standalone mode. Employees contain FirstName, LastName, Email, nullable PasswordHash, JobTitle and ManagerId. SSO owns authentication. Never store plaintext passwords. Reporting lines do not imply access. Identities maps a subject to an employee. TopicGrants grants one topic per row. Unknown users and disabled identities have no permissions.

Run the following statements individually against the local demo database to grant and then revoke policy access for Ivan. No application restart is needed.

```sql
INSERT OR IGNORE INTO TopicGrants(EmployeeId, TopicId) VALUES (5, 'policy');
DELETE FROM TopicGrants WHERE EmployeeId = 5 AND TopicId = 'policy';
```

## Admin panel

Sign in as Anna Volkova in the local demo. Ivan Petrov has no admin rights. The Administrators table maps a trusted identity subject to admin privileges. An enabled identity is required. Bootstrap a real administrator separately through a trusted database migration. The panel cannot grant the administrator role. An administrator can assign topic access to themselves, so restrict this role to trusted staff.

- **Employees** creates an employee with an optional manager. Create the Keycloak account separately.
- **Access** links an unlinked employee to an existing SSO user UUID and grants or revokes topics immediately. Closing the panel after edits refreshes the catalog and clears the current conversation.
- **Banks** binds a unique bank name to an unused service slot. Each slot is dedicated to one bank. The demo has one spare instance, bank-01 on port 5215. No access is granted automatically. Assign permissions under Access.
- **Documents** manages plain text and comma-separated keywords within granted document topics. Titles identify sources. Publishing replaces the local per-topic snapshot atomically. Edited snapshots under Specialist/.local/documents take precedence over seed files. PDF and DOCX ingestion is tracked separately.

To provision more capacity, add a Topics entry matching bank-01 in Hub/appsettings.json with a unique ID and URL. Keep Slot true and include the empty metadata fields. Restart the demo launcher. For Compose add the service, data volume, corresponding Local URL and a unique service key to both the launcher and the local environment file. Use one writer per store until a transactional shared storage provider is available. Never reassign a used slot or ship real client data in an image.

Next candidates include IT help desk, expenses and travel, product documentation, learning, procurement and legal templates. Separate topics when ownership or permissions differ.

