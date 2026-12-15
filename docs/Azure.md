# Azure pilot design

## Hosting and identity

Use a single environment in a region approved by the data owner. UAE North is the provisional pilot region pending confirmation. East US below is a pricing example only. Unused bank slots should scale to zero. Host Hub and the compiled React assets together on Azure Container Apps. Give Hub the only external ingress. Use private ingress for four active Specialist apps and optional preconfigured bank slots. Keep the directory available during traffic because every protected request checks permissions. Use one managed PostgreSQL Flexible Server for directory and permissions before adding replicas. SQLite is for the local prototype. The PostgreSQL provider and migration are tracked in #16.

1. Register a single-tenant confidential web application in Microsoft Entra ID with HTTPS redirect path /signin-oidc. Set Entra:TenantId, Entra:ClientId, Entra:ClientSecret, AllowedHosts and Urls. Run outside Development. Set up trusted proxy forwarding for HTTPS and shared, protected ASP.NET Data Protection keys before running multiple Hub replicas. Logout currently clears only the local session.
2. Map the tenant object ID (oid) to an employee in Identities and grant explicit topic IDs. Disable synthetic seeding and replace sample data before any real deployment. Never infer access from an email or reporting line.
3. Supply each Topics entry with the internal HTTPS endpoint and unique Key matching that instance's ServiceKey. Keep secrets in Key Vault, injected as configuration overrides such as Topics__3__Key. Settings and defaults live in the .NET appsettings files. Rotate service credentials and replace shared keys with workload identities before production.
4. Give each workload a managed identity with Cognitive Services OpenAI User on its approved resource. Configure AI:Enabled, AI:Endpoint (https://RESOURCE.openai.azure.com) and AI:Deployment independently for Hub and every Specialist. The deployment name is defined in Azure. A small model can serve several domains during evaluation. The [chat completions client](https://learn.microsoft.com/en-us/rest/api/aifoundry/azureopenai/chat) uses DefaultAzureCredential and the v1 endpoint. Validate model lifecycle, data processing geography, quotas and latency before sending any real data.
5. Require pre-retrieval document permissions, client-specific storage, versioned citations, audit trails without raw prompts, rate limits, prompt injection tests, backups and a tested restore. Start with Blob Storage and PostgreSQL full-text search plus pgvector for ingestion. Reassess managed search after measuring quality. A topic currently grants access to all its documents.

## Monthly planning estimate

USD pay-as-you-go, East US, 730 hours, one pilot environment, before taxes and enterprise discounts. Illustrative rates from the [Azure Retail Prices API](https://prices.azure.com/api/retail/prices) using armRegionName eastus and type Consumption. This is a planning model, not a reserved price.

| Component | Assumption | USD/month |
| --- | --- | ---: |
| [PostgreSQL](https://azure.microsoft.com/en-us/pricing/details/postgresql/flexible-server/) | B1ms at $0.017/hour plus 32 GiB at $0.115 | 16.09 |
| Container Registry | Basic at $0.1666/day, 30 days | 5.00 |
| [Container Apps](https://azure.microsoft.com/en-us/pricing/details/container-apps/) | Scale to zero with available grants through two always active 0.25 vCPU / 0.5 GiB replicas and brief specialist bursts | 0–45 |
| Storage, secrets and monitoring | Low-volume planning allowance, enforce log retention and alerts | 5–20 |
| [Azure OpenAI](https://azure.microsoft.com/en-us/pricing/details/cognitive-services/openai-service/) | 10,000 questions, 3,000 input and 400 output tokens total per question | 18.40 |
| **Total** | **10,000 questions** | **44.49–104.49** |

Model benchmark uses GPT-4.1 mini Global Standard meters at $0.40 per million input and $1.60 per million output tokens. This is a reference rate, not a guarantee that this model can be deployed in the chosen subscription. Router and specialist calls are counted together. At 100,000 questions the model line becomes $184 and the total is about $210–270 if other usage stays in range.

Active compute example before free grants: 730 × 3,600 × (0.25 × $0.000024 + 0.5 × $0.000003) = $19.71 per continuously active replica. Five continuously active replicas would cost $98.55 for compute alone. Cold starts affect the scale-to-zero option. Actual billing depends on active and idle seconds and shared subscription grants.

Excludes private networking appliances, high availability, paid identity licenses, document extraction, embeddings, dedicated search, staging, egress and support. Reprice with the [Azure calculator](https://azure.microsoft.com/en-us/pricing/calculator/) after choosing a region, model and availability target. No resources are provisioned by this repository.
