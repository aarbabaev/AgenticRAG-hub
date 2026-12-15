---
name: hub-devops
description: Prepare CI, containers, observability and Azure releases
---

# Prepare CI, containers, observability and Azure releases

1. Build Web and .NET 10 from a clean checkout. Check for static assets in Hub, topic data in Specialist and secrets in neither artifact.
2. Check private Specialist ingress, replica configuration, shared cookie keys, persistent storage and scaling limits. Estimate idle and active costs.
3. Record the previous revision and schema compatibility before release. After an authorized deployment, verify login, allowed and denied requests, errors and latency. Report the revision and rollback procedure.
