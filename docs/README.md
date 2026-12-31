# SharpNote documentation

SharpNote is a personal notebook for managing knowledge. Users can work on several devices, publish selected notebooks, and let AI tools work with their notes through MCP. Each notebook has one owner. Other people can discover public notebooks or receive read-only access to private notebooks.

## Feature guide

Start with **Requirements** for user behavior and acceptance scenarios. **Frontend** explains client state and interactions. **Backend** covers use cases, data and API contracts. These documents describe intended behavior, not a release checklist. A proposal is not a commitment or evidence that a feature has shipped.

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

For file uploads, distinguish the [ticket and transfer flow](features/mcp-uploads/backend-design.md) from [storage and cleanup](features/storage/backend-design.md). Both describe current mechanisms as well as decisions that are still open.

## Development and releases

See [AGENTS.md](../AGENTS.md) for development rules, [shared architecture](architecture.md) for boundaries across features, and [deployment](deployment.md) for environment setup, releases and recovery.

## Adding a feature

Each row in the guide links to one feature directory with shared requirements and separate frontend and backend designs. See [documentation conventions](../AGENTS.md#documentation) for the file layout and when to update it.
