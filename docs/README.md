# SharpNote documentation

SharpNote is a personal notebook for managing knowledge. Users can work on several devices, publish selected notebooks, and let AI tools work with their notes through MCP. Each notebook has one owner. Other people can discover public notebooks or receive read-only access to private notebooks.

## Feature guide

Read **Requirements** for user behavior and acceptance scenarios. **Frontend** describes client state, files and interactions. **Backend** describes services, data and API contracts. Describe the product and its decisions directly. Put source-code comparisons, migration steps, deployment changes and regression checks in the implementation handoff, not in feature requirements or designs.

| Feature | Requirements | Frontend | Backend |
| --- | --- | --- | --- |
| Accounts and sessions | [Requirements](features/accounts/requirements.md) | [Frontend](features/accounts/frontend-design.md) | [Backend](features/accounts/backend-design.md) |
| OAuth app access | [Requirements](features/oauth/requirements.md) | [Frontend](features/oauth/frontend-design.md) | [Backend](features/oauth/backend-design.md) |
| Personal access tokens | [Requirements](features/personal-access-tokens/requirements.md) | [Frontend](features/personal-access-tokens/frontend-design.md) | [Backend](features/personal-access-tokens/backend-design.md) |
| Notebooks and read-only sharing | [Requirements](features/notebooks/requirements.md) | [Frontend](features/notebooks/frontend-design.md) | [Backend](features/notebooks/backend-design.md) |
| Pages and hierarchy | [Requirements](features/pages/requirements.md) | [Frontend](features/pages/frontend-design.md) | [Backend](features/pages/backend-design.md) |
| Blocks | [Requirements](features/blocks/requirements.md) | [Frontend](features/blocks/frontend-design.md) | [Backend](features/blocks/backend-design.md) |
| Search | [Requirements](features/search/requirements.md) | [Frontend](features/search/frontend-design.md) | [Backend](features/search/backend-design.md) |
| Pronunciations | [Requirements](features/pronunciations/requirements.md) | [Frontend](features/pronunciations/frontend-design.md) | [Backend](features/pronunciations/backend-design.md) |
| AI Chat | [Requirements](features/ai-chat/requirements.md) | [Frontend](features/ai-chat/frontend-design.md) | [Backend](features/ai-chat/backend-design.md) |
| File storage | [Requirements](features/storage/requirements.md) | [Frontend](features/storage/frontend-design.md) | [Backend](features/storage/backend-design.md) |
| MCP file uploads | [Requirements](features/mcp-uploads/requirements.md) | [Frontend](features/mcp-uploads/frontend-design.md) | [Backend](features/mcp-uploads/backend-design.md) |

The notebook documents cover creation, publishing, read-only sharing, lists, trash and permanent deletion. The storage and MCP upload documents define access boundaries; transfer and cleanup details remain proposals.

## Development and releases

Use `develop` for day-to-day work. Pushes to `develop` target the test environment. Reserve `main` for intentional production releases. See [deployment](deployment.md) for the release workflow.

[Shared architecture](architecture.md) · [Deployment](deployment.md)

## Adding a feature

Under `features/<feature-name>/`, keep a single shared `requirements.md` and two technical documents: `frontend-design.md` and `backend-design.md`. Write all three in English. Add one row above. Keep requirement IDs stable, link to shared rules rather than copying them, and mark unresolved decisions as open questions.
