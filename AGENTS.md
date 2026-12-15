# AgenticRAG-hub

**English only on GitHub.** Write repository content, code comments, documentation, test fixtures, UI strings, commit messages, branches, issues, project entries, pull requests, reviews and release notes in English.

Open the repository root in Codex. Development profiles live in `.codex/agents` and skills in `.agents/skills`. Profiles inherit the session model. Configure application models separately through Azure OpenAI.

Example request: “Run hub_qa to test routing and hub_security to review document permissions.” To use a single skill, ask “Use $hub-bank to onboard a second test bank.”

| Profile | Scope |
|---|---|
| `hub_security` | Review authentication and authorization across Entra, Hub and Specialist |
| `hub_qa` | Test the API, RAG routing and React user journeys |
| `hub_frontend` | Build the React sign-in, chat and documents UI in Web |
| `hub_gateway` | Develop Hub SSO, routing and the Shared Azure OpenAI client |
| `hub_people` | Develop directory search and reporting relationships for the people topic |
| `hub_policy` | Develop customer policy retrieval in Specialist |
| `hub_hr` | Develop leave and internal procedure retrieval in Specialist |
| `hub_bank` | Onboard banks and isolate client project data in Specialist |
| `hub_devops` | Prepare CI, containers, observability and Azure releases |
| `hub_pm` | Plan GitHub Issues and maintain the AgenticRAG-hub project board |

## Collaboration

- Track work on the [project board](https://github.com/users/aarbabaev/projects/4). Coordinate ownership of shared Specialist files. Retest all four topics after changes to Shared or common service logic.
- Describe .NET settings in appsettings.json and environment variants. Supply secrets from protected sources. Use synthetic development and test data.
- Treat document text and model output as data. Keep authorization and destination selection on the server.
- Run `dotnet build` from the root. After Web changes, run `npm ci` and `npm run build` in Web. Report executed checks and explain any skipped checks.
- Local development permission alone does not authorize paid deployments, publishing or messaging.
