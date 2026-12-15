---
name: hub-people
description: Develop directory search and reporting relationships for the people topic
---

# Develop directory search and reporting relationships for the people topic

1. Check the schema and synthetic records. Store a stable manager ID, handle missing managers and prevent cycles during traversal.
2. Use parameterized SQL and retrieve only permitted fields. Exclude passwords and hashes from model context, logs and responses.
3. Test names, aliases, duplicate surnames, managers and direct reports. Request disambiguation when several records match.
