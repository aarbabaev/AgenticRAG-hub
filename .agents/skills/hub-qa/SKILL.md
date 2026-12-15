---
name: hub-qa
description: Test the API, RAG routing and React user journeys
---

# Test the API, RAG routing and React user journeys

1. Run offline questions about a seeded employee, customer policy, leave and bank projects. Check the returned topic and facts against service data, including source attribution and absence of unrelated records.
2. Repeat with explicit topics, an unknown bank and empty input. Test session expiry, unavailable services and account changes.
3. Stub the model transport for predictable tests. Report live Azure OpenAI checks separately. Distinguish compilation from test execution.
