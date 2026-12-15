# Data sources, retrieval and storage

[Overview](../README.md) · [Architecture](Architecture.md) · [User guide](Guide.md) · [Operations](Operations.md)

## Where each value comes from

| Data in the interface | Origin | How it gets there |
| --- | --- | --- |
| Signed-in name and email | Keycloak claims | Hub reads the session in GET /api/me |
| Employee details | Employees rows | People joins the employee, manager and direct reports, then matches a name, alias or email |
| Visible topics | App settings, Banks and TopicGrants | The gateway checks the signed-in subject through People and filters the catalog |
| Manual guidance | [Seed JSON](../Specialist/Documents) or a newer topic snapshot | The specialist loads its snapshot on startup. Admin changes replace the file and update the in-memory copy |
| Uploaded sources | Original PDF, DOCX or XLSX | The owning specialist extracts passages and stores their vectors with the original in SQLite |
| Answer | Authorized specialist evidence and the current question | Hub sends selected passages to local Qwen. It attaches source labels and links independently of the generated prose |
| Recent chats | Chats table | Owner-scoped history filtered against current grants. Search matches both questions and answers |
| Helpful and not helpful counts | Ratings table | A vote contributes once to each topic in the answer |
| Latency and errors | Events table | Gateway timing and outcomes grouped by action and topic |
| GPU reading | NVIDIA utility | Hub runs a fixed nvidia-smi query when an administrator requests monitoring data |

The local [fixture generator](../fixtures/generate.py) creates nine fictional files. The [loader](../fixtures/seed.mjs) authenticates as the sample administrator and uses the same APIs as the UI. Eight starter employees plus sixteen fixture employees give 24 profiles on a clean seeded installation. Only Anna and Ivan have sign-in accounts by default.

## Directory and permissions

```mermaid
erDiagram
    EMPLOYEES ||--o{ IDENTITIES : maps
    EMPLOYEES o|--o{ EMPLOYEES : manages
    EMPLOYEES ||--o{ TOPICGRANTS : receives
    IDENTITIES ||--o| ADMINISTRATORS : authorizes
    EMPLOYEES {
        int Id PK
        string FirstName
        string LastName
        string Email UK
        string JobTitle
        int ManagerId FK
        string Alias
        string PasswordHash
    }
    IDENTITIES {
        string Subject PK
        int EmployeeId FK
        int Enabled
    }
    TOPICGRANTS {
        int EmployeeId PK,FK
        string TopicId PK
    }
    ADMINISTRATORS {
        string Subject PK,FK
    }
```

The database is owned by [People](../Specialist/People.cs). The nullable PasswordHash field is unused in Keycloak mode. The Banks table maps a slot ID to a unique bank title. TopicId is an application-level catalog key. LocalSetup records initial bootstrap so restarting the service does not restore revoked permissions.

## File ingestion

```mermaid
flowchart TD
  A["Admin chooses a topic and file"] --> B{"Administrator and topic grant?"}
  B -->|No| X["Deny without forwarding bytes"]
  B -->|Yes| C["Hub streams bytes to one specialist"]
  C --> D{"File type"}
  D -->|PDF| P["PdfPig extracts page text"]
  D -->|DOCX| W["Read paragraph XML and headings"]
  D -->|XLSX| E["Resolve sheet, row and header cells"]
  P & W & E --> F["Split long passages and preserve location"]
  F --> G["Ollama embeddings in batches of 16"]
  G --> H{"All vectors available?"}
  H -->|No| I["Reject upload and retain prior version"]
  H -->|Yes| J["Commit original and chunks in one transaction"]
  J --> K["Available for search and download"]
```

[Extraction](../Specialist/Extraction.cs) creates windows up to 1,150 characters with a 1,000-character stride inside a source unit. The maximum overlap is 150 characters. The upload limit is 10 MiB, 500 passages and 250 PDF pages. Office archives are limited to 2,000 entries and 40 million expanded bytes. Only one writer can index a file per specialist at a time.

| Format | Extracted content | Citation behavior | Limits |
| --- | --- | --- | --- |
| PDF | Text in page order | Opens the original with a page fragment such as #page=2 | No built-in OCR. A page without readable text contributes no passage |
| DOCX | Main document paragraphs with heading context | Opens extracted text and paragraph number | Page layout, drawing text and headers are not reliable search inputs |
| XLSX | Visible worksheets and non-hidden rows with the first populated row as headers | Opens extracted text with sheet name and row number | Uses cached values, ignores charts and does not evaluate formulas. Hidden columns may still be read |

A topic grant gives access to the entire uploaded file. Remove sensitive content before upload. Hiding a worksheet is insufficient.

## Storage boundaries

```mermaid
flowchart LR
  Identity[Keycloak] --> K[(identity-data)]
  Hub[Hub] --> H[(hub-data)]
  People[People] --> D[(directory-data)]
  Legacy[(people-data)] -.->|First import only| People
  Policy[Policy] --> P[(policy-data)]
  HR[HR] --> R[(hr-data)]
  Z[ArMoney Bank] --> ZV[(bank-zpb-data)]
  C[Cedar Bank] --> CV[(bank-01-data)]
```

Volume names here are Compose keys. Docker typically adds the project prefix. Files below are container paths.

| Owner | Persistent location | Contents |
| --- | --- | --- |
| Keycloak | /opt/keycloak/data | Realm, clients, users and authentication state |
| Hub | /data/chats.db | Conversations, answer feedback and event metadata |
| People | directory-db / directory | Employee data, identities, access grants, admin subjects and bank names |
| Each document topic | /data/documents/{topic}.json | Edited manual entries. Falls back to bundled JSON when absent |
| Each document topic | /data/documents/{topic}.db | Original binaries, active version metadata, text, locations and float vectors |
| Windows user profile | %LOCALAPPDATA%\AgenticRAG-hub | Local credentials, realm bootstrap and generated service keys. Excluded from the repository |
| Host Ollama | Host-managed model storage | Model weights shared by all topics. Document embeddings live with specialist data |

```mermaid
erDiagram
    FILES ||--o{ CHUNKS : contains
    FILES {
        string Id PK
        string Name UK
        int Version
        string Model
        blob Content
    }
    CHUNKS {
        string FileId PK,FK
        int Seq PK
        string Locator
        string Body
        int Page
        blob Vector
    }
    CHATS ||--o{ RATINGS : receives
    CHATS {
        string Id PK
        string Owner
        int Updated
        string Body
    }
    RATINGS {
        string ChatId PK,FK
        int TurnNo PK
        int Vote
        string Scope
        int Updated
    }
```

Files and Chunks belong to each specialist database. Chats and Ratings belong to Hub. No SQL query joins those databases. Citations carry a topic ID, file ID and optional location. Replacing a file with the same name increments its version, allocates a new ID and removes the previous chunks. Old links expire. This is current-version storage, with no rollback archive.

## Ranking, evidence and response

1. [FileIndex](../Specialist/FileIndex.cs) sends each passage to Ollama with a search_document prefix. At query time it uses a search_query prefix. Both must use the same model and vector dimensions.
2. The specialist scans matching vectors. For normalized vectors, the dot product gives cosine similarity. The score adds 0.24 times the fraction of distinct query terms also present in the passage.
3. A score below 0.56 is rejected. Without a shared term, cosine must reach 0.64. Normally the specialist keeps up to three results within 0.095 of the best score. Portfolio queries containing “projects” can return up to six structured project rows.
4. [Specialist routing](../Specialist/Program.cs) combines ranked passages and manual keyword matches. A strong direct title match can take precedence. Directory lookups use SQL profiles and exact profile keywords.
5. [Hub](../Hub/Orchestrator.cs) bounds passage length and asks Qwen to synthesize the evidence. The UI uses the source topic for each link, including answers assembled from multiple banks.

The index performs a linear scan and suits small collections. After changing embedding models, re-upload each source to regenerate vectors. Identical dimensions alone do not make vectors interchangeable.

## History and deletion

The browser saves completed turns. The server uses a maximum of four prior questions and up to 600 characters per prior answer to rewrite follow-ups. Saved chats stop at 80 turns. A user can list, search, open or rate a chat only when they own it and still have all required grants. An owner can delete their own chat. Restoring access may make an older chat visible again.

The [workspace store](../Hub/WorkspaceStore.cs) removes expired events and inactive chats on startup and hourly. The default window is 30 days. Deleting a chat also removes its ratings. Source deletion leaves prior answer text in retained chats. Audit events contain identity, action, scope, status and elapsed time, without prompt or answer bodies.
