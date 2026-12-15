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

Open http://127.0.0.1:5210 and choose Anna Volkova (all four topics) or Ivan Petrov (People and HR). Sign out to switch profiles. Stop with Ctrl+C. The launcher starts five .NET processes. It only uses Node for orchestration. The test creates an isolated SQLite database and checks authorization in an active session.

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

## Add a bank

1. Create a new JSON file in Specialist/Documents using bank-zpb.json as the schema. Use a unique ID such as bank-north.
2. Append a Hub/appsettings.json Topics entry with that ID, title, example, distinct keywords, URL and a secret reference supplied at deployment. The demo launcher starts one process per entry.
3. For Azure, deploy a separate Specialist with its own Topic, data mount, ServiceKey and AI settings. Package only its authorized documents. Never ship client data in the common image.
4. Grant the new ID explicitly in TopicGrants. Test a permitted and a denied employee. Update the test fixtures for the new catalog. No React changes are required.

Next candidates include IT help desk, expenses and travel, product documentation, learning, procurement and legal templates. Separate topics when ownership or permissions differ.

