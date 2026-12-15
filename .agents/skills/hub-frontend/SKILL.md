---
name: hub-frontend
description: Build the React sign-in, chat and documents UI in Web
---

# Build the React sign-in, chat and documents UI in Web

1. Check /api/me and /api/auth before selecting a sign-in flow. Populate navigation from /api/topics. Send a topic ID or null for automatic routing.
2. Discard stale responses when the topic changes. Clear private data after logout or a 401 response. Render untrusted content as text.
3. Build using package.json. Check the empty catalog, long citations, keyboard navigation, narrow screens and service failures.
