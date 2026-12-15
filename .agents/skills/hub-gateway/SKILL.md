---
name: hub-gateway
description: Develop Hub SSO, routing and the Shared Azure OpenAI client
---

# Develop Hub SSO, routing and the Shared Azure OpenAI client

1. Determine the topics available to a user before routing. Apply the same access rules to /api/topics, /api/documents and /api/ask.
2. Accept only a permitted topic ID from the classifier. Resolve destinations from server configuration. Ask for clarification if multiple banks could match.
3. Bound request duration and pass CancellationToken. Test unknown IDs, invalid classifier output, disabled AI and unavailable specialists.
