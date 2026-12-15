# AgenticRAG-hub

An internal knowledge assistant with English sample content. All policies, people and bank projects are fictional. This is a local prototype, unsuitable for confidential data.

[Delivery board](https://github.com/users/aarbabaev/projects/4/views/2) · [Agent profiles and skills](AGENTS.md) · [Azure design and costs](docs/Azure.md)

## Run locally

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
  Hub --> Entra[Entra ID]
  Hub -->|Check grants on every request| People
  People --> DB[(SQLite)]
  Hub -->|Authorized topics| Router[Router]
  Router --> People
  Router --> Policy[Client policies]
  Router --> HR[HR procedures]
  Router --> Bank[ZhopPromBank]
  Router -.-> AI[Azure OpenAI]
  People -.-> AI
  HR -.-> AI
  Policy -.-> AI
  Bank -.-> AI
```

Hub serves the React build and handles the session. Each request resolves an employee from the Entra object ID in a single tenant. Only granted catalog entries reach the browser and model. A manual topic skips classification but still requires permission. No model can supply a target URL. An unavailable permission service blocks access. Reload to refresh a stale sidebar after a grant change.

| Topic ID | Local port | Example | Retrieval |
| --- | --- | --- | --- |
| people | 5211 | Who is Vasya Pupkin? | Employee profiles with manager and direct reports |
| policy | 5212 | What are the policies for working with clients? | Client engagement and compliance documents |
| hr | 5213 | How do I request annual leave? | Internal procedures |
| bank-zpb | 5214 | What projects are active at ZhopPromBank? | Client project briefs |

Each topic runs a separate Specialist instance. Offline routing matches configured phrases and asks for clarification on ambiguity. The specialist retrieves up to three top-scoring sources by keyword. Without a model it returns extracts. With AI enabled it sends those extracts and the question to the configured deployment. The service attaches titles from retrieval. Conversations are displayed locally and questions are processed independently. There is no vector index, multi-step planner or file ingestion yet.

## Database permissions

People owns `Specialist/people.db`. Employees contain FirstName, LastName, Email, nullable PasswordHash, JobTitle and ManagerId. SSO owns authentication. Never store plaintext passwords. Reporting lines do not imply access. Identities maps a subject to an employee. TopicGrants grants one topic per row. Unknown users and disabled identities have no permissions.

Run the following statements individually against the local demo database to grant and then revoke policy access for Ivan. No application restart is needed.

```sql
INSERT OR IGNORE INTO TopicGrants(EmployeeId, TopicId) VALUES (5, 'policy');
DELETE FROM TopicGrants WHERE EmployeeId = 5 AND TopicId = 'policy';
```

## Admin panel

Sign in as Anna Volkova in the local demo. Ivan Petrov has no admin rights. The Administrators table maps a trusted identity subject to admin privileges. An enabled identity is required. Bootstrap a real administrator separately through a trusted database migration. The panel cannot grant the administrator role. An administrator can assign topic access to themselves, so restrict this role to trusted staff.

- **Employees** creates an employee with an optional manager. This does not create an Entra account.
- **Access** links an unlinked employee to an existing Microsoft Entra object ID and grants or revokes topics immediately. Closing the panel after edits refreshes the catalog and clears the current conversation.
- **Banks** binds a unique bank name to an unused service slot. Each slot is dedicated to one bank. The demo has one spare instance, bank-01 on port 5215. No access is granted automatically. Assign permissions under Access.
- **Documents** manages plain text and comma-separated keywords within granted document topics. Titles identify sources. Publishing replaces the local per-topic snapshot atomically. Edited snapshots under Specialist/.local/documents take precedence over seed files. PDF and DOCX ingestion is tracked separately.

To provision more capacity, add a Topics entry matching bank-01 in Hub/appsettings.json with a unique ID and URL. Keep Slot true and include the empty metadata fields. Restart the demo launcher. For Azure provision a dedicated instance with a matching Topic, isolated persistent DocumentStore, unique ServiceKey and AI deployment. Use one writer per store until a transactional shared storage provider is available. Never reassign a used slot or ship real client data in an image.

Next candidates include IT help desk, expenses and travel, product documentation, learning, procurement and legal templates. Separate topics when ownership or permissions differ.
