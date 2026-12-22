# SharpNote documentation

SharpNote is a personal notebook for managing knowledge. Users can work on several devices, publish selected notebooks, and let AI tools work with their notes through MCP. Accounts and data ownership must support multiple users. Collaboration roles, invitations, and a third-party developer platform are outside this draft.

## Feature guide

Read **Requirements** for user behavior and acceptance scenarios. **Frontend** describes client state, files and interactions. **Backend** describes services, data and API contracts. Describe the product and its decisions directly. Put source-code comparisons, migration steps, deployment changes and regression checks in the implementation handoff, not in feature requirements or designs.

| Feature | Requirements | Frontend | Backend |
| --- | --- | --- | --- |
| Accounts and sessions | [Requirements](features/accounts/requirements.md) | [Frontend](features/accounts/frontend-design.md) | [Backend](features/accounts/backend-design.md) |
| OAuth app access | [Requirements](features/oauth/requirements.md) | [Frontend](features/oauth/frontend-design.md) | [Backend](features/oauth/backend-design.md) |
| Personal access tokens | [Requirements](features/personal-access-tokens/requirements.md) | [Frontend](features/personal-access-tokens/frontend-design.md) | [Backend](features/personal-access-tokens/backend-design.md) |
| File storage | [Requirements](features/storage/requirements.md) | [Frontend](features/storage/frontend-design.md) | [Backend](features/storage/backend-design.md) |
| MCP file uploads | [Requirements](features/mcp-uploads/requirements.md) | [Frontend](features/mcp-uploads/frontend-design.md) | [Backend](features/mcp-uploads/backend-design.md) |

The current review focuses on authentication. File storage and MCP uploads record related access boundaries only; their full feature reviews are still pending.

[Shared architecture](architecture.md) · [Deployment](deployment.md)

## Adding a feature

Under `features/<feature-name>/`, keep a single shared `requirements.md` and two technical documents: `frontend-design.md` and `backend-design.md`. Write all three in English. Add one row above. Keep requirement IDs stable, link to shared rules rather than copying them, and mark unresolved decisions as open questions.
