# Arm.AI Hub architecture

[Overview](../README.md) · [Data and retrieval](Data.md) · [User guide](Guide.md) · [Operations and API](Operations.md) · [Validation](Validation.md)

## Deployment boundary

This diagram covers the internal environment. The [public demo](PublicDemo.md) has a separate gateway, service keys, synthetic specialists, temporary storage and login host.

The local installation runs **eight containers**. The React bundle is served by Hub. The Windows host runs Ollama. Two model weights serve the whole installation. There is no separate model process for each bank. The ten [development profiles](../AGENTS.md) help maintain the repository and are separate from the runtime services.

```mermaid
flowchart TB
  Browser["Browser · React"] -->|127.0.0.1:5210| Hub
  Browser <-->|127.0.0.1:5216| SSO
  subgraph Compose["Private Compose network"]
    SSO["identity · Keycloak"]
    Hub["hub · .NET 10 gateway and orchestrator"]
    Hub <-->|OIDC| SSO
    Hub -->|Access and profiles| People["people"]
    Hub --> Policy["policy"]
    Hub --> HR["hr"]
    Hub --> AMB["bank-zpb"]
    Hub --> Cedar["bank-01"]
    Hub --- Chats[(Chats and events)]
    People --- Directory[(directory-db · PostgreSQL)]
  end
  subgraph Host["Local Ollama · port 11434"]
    Chat["qwen3:14b"]
    Vector["nomic-embed-text"]
  end
  Hub -->|Rewrite, route, synthesize| Chat
  Policy & HR & AMB & Cedar -->|Index and query| Vector
```

Only the Hub and Keycloak ports are published by Compose. Internal .NET services listen on port 8080 under their Compose names. The browser never receives a service key or selects a backend URL. See [compose.yaml](../compose.yaml), the [Dockerfile](../Dockerfile) and [launch script](../start-local.ps1).

## Service inventory

| Component | Input and responsibility | Output and state |
| --- | --- | --- |
| [Web](../Web/main.jsx) | Browser actions, typed questions and topic choices | Same-origin requests, streamed text and clickable citations. No direct database access |
| [hub](../Hub/Program.cs) | Authenticated session, catalog, topic permissions, history | Dispatches tasks, serves the UI and stores private conversations, ratings and events in hub-data |
| identity | OIDC login and logout for the hub realm | Signed identity claims and local realm state in identity-data |
| [people](../Specialist/People.cs) | Names, aliases, subject IDs and [administrative changes](../Specialist/Administration.cs) | Employee profiles, manager and report lists, grants, admin status and bank bindings in PostgreSQL |
| directory-db | Directory queries and transactional updates over port 5432 | Private PostgreSQL database in directory-data. [Migration and restore](Operations.md) |
| policy | Client procedures, delivery rules and uploaded policies | Policy evidence from policy-data |
| hr | Internal procedures, benefits and training files | HR evidence from hr-data |
| bank-zpb | ArMoney Bank briefs and portfolio files | Project evidence from bank-zpb-data |
| bank-01 | Reserved service on a fresh install. Assigned to Cedar Bank by the sample loader | Separate project evidence in bank-01-data |
| [Ollama chat client](../Shared/Model.cs) | System instruction, question and authorized passages | Local model output. The Hub streams generated text to the browser |
| [Ollama embeddings client](../Specialist/FileIndex.cs) | Search query or batch of extracted passages | Numeric vectors. Document vectors are persisted by the owning specialist |

All five specialists run [the same .NET application](../Specialist/Program.cs). The Topic setting selects the data source. The people instance owns identity mappings and directory search. The four others each own a separate manual collection and file index. There is no central vector database. Every protected API call depends on the people service.

## Sign-in and topic permissions

```mermaid
sequenceDiagram
  actor U as Employee
  participant B as Browser
  participant H as Hub
  participant K as Keycloak
  participant P as People
  U->>B: Sign in with Keycloak
  B->>H: GET /login
  H-->>B: Redirect to hub realm
  B->>K: Authenticate
  K-->>B: Authorization code
  B->>H: Callback at /signin-oidc
  H->>K: Exchange code with PKCE
  K-->>H: Identity with subject
  H-->>B: HTTP-only session cookie
  B->>H: GET /api/topics
  H->>P: POST /access with subject
  P-->>H: Grants, admin flag, bank bindings
  H-->>B: Authorized topic IDs, titles and examples
```

Keycloak knows who signed in. People determines what that identity may access. The gateway maps the Keycloak subject to an enabled directory identity for every protected request. A missing mapping grants no topics. The Admin panel requires a separate administrator record. Being someone's manager grants no extra permissions.

The topic catalog comes from [Hub defaults](../Hub/appsettings.json) merged with [local settings](../Hub/appsettings.Local.json). Bank slots receive a display name only after assignment. The gateway intersects active topics with the employee's grants. A hidden topic stays protected when requested by URL. If permissions cannot be checked, the gateway returns 503. A stale sidebar can be refreshed independently of server enforcement.

## A question involving three services

> Who is responsible for the Aurora project at Cedar Bank, who is their manager, and what is the client escalation policy?

```mermaid
sequenceDiagram
  participant B as React
  participant H as Hub
  participant D as People
  participant C as Cedar Bank
  participant P as Policy
  participant O as Ollama
  B->>H: POST /api/ask
  H->>D: Resolve current permissions
  D-->>H: Allowed topics
  H-->>B: Plan with three topic IDs
  par Independent project lookup
    H->>C: Project question
    C->>O: Embed search query
    C-->>H: Portfolio row with lead Elena Orlova
  and Independent policy lookup
    H->>P: Escalation question
    P->>O: Embed search query
    P-->>H: Client delivery standards, page 2
  end
  H->>D: Lookup Elena Orlova
  D-->>H: Manager Anna Volkova
  H->>O: Question plus retrieved evidence
  loop Generated text
    O-->>H: Token
    H-->>B: NDJSON delta
  end
  H->>H: Save completed answer when requested
  H-->>B: Final reply with topic-specific citations
```

The [orchestrator](../Hub/Orchestrator.cs) uses a bounded plan. It rewrites follow-ups with up to four recent turns, checks explicitly named banks and uses the requested topic when pinned. In automatic mode it splits clauses, matches bank names and topic cues, then asks the local model for IDs only when rules find no route. Only allowed IDs can resolve to services. A plan must contain one to six topics.

For dependent lookups the Hub looks for a structured lead field in retrieved bank text. It extracts up to three distinct two-part names. This cannot resolve every name format or arbitrary dependency. Other independent steps run concurrently. The gateway requests raw evidence from the specialists and performs one synthesis. If the plan has no evidence it returns a no-match message. Model text cannot create service destinations or citation URLs.

## Source attribution in the sample

| Question fragment | Evidence | Value |
| --- | --- | --- |
| Who leads Aurora at Cedar Bank? | [Cedar Bank portfolio](../fixtures/bank-01/Cedar%20Bank%20portfolio.xlsx), Milestones row 2 | Elena Orlova |
| Who is her manager? | Employee 4 joined to employee 2 through ManagerId | Anna Volkova |
| What is the escalation window? | [Client delivery standards](../fixtures/policy/Client%20delivery%20standards.pdf), page 2 | Four working hours for a red delivery milestone |
| What if the bank changes? | [ArMoney Bank portfolio](../fixtures/bank-zpb/ArMoney Bank%20portfolio.xlsx), Milestones row 2 | Vasya Pupkin leads that bank's Aurora project |

The UI shows retrieved sources. A listed source can be relevant to only part of a reply. Check the underlying row, page or paragraph before relying on a detail.
