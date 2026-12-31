# Shared architecture

[Feature guide](README.md)

SharpNote separates HTTP and MCP entry points, application use cases, domain rules and infrastructure. Each feature has one set of requirements and separate client and server designs.

## Project references

An arrow means a direct project reference, not a runtime call. All four projects live under `server/src/`.

```text
SharpNote.Host           → SharpNote.Application, SharpNote.Domain, SharpNote.Infrastructure
SharpNote.Infrastructure → SharpNote.Application
SharpNote.Application    → SharpNote.Domain
SharpNote.Domain         → no other SharpNote project
```

## Runtime dependencies

```text
First-party clients → HTTP controller ─┐
MCP clients         → MCP tool adapter ┴→ Application use case → Domain rules
                                           ├→ ISessionStore → SessionStore → PostgreSQL
                                           ├→ IMediaUploadTicketService → issue or verify a ticket
                                           └→ IMediaStorage → S3MediaStorage → instance S3
```

- **Host** wires interfaces to infrastructure implementations in `Program.cs`. `Hosting/AuthenticationExtensions.cs` separates first-party, OAuth and PAT credentials. `Controllers/` handles HTTP; `Mcp/` adapts MCP calls.
- **Application** owns use cases, transaction boundaries, and interfaces. It does not call EF Core or S3 directly. **Domain** owns entities and state rules.
- **Infrastructure** implements persistence, token services and storage. `Persistence/SharpNoteDbContext.cs` and `Persistence/Configurations/` define database access, keys and constraints.
- **Web** calls the HTTP API from `clients/web/src/`. See the [API contract rules](../AGENTS.md#code-and-contracts) for generated types.

The built-in [AI assistant](features/ai-chat/backend-design.md) also calls application tools. Its permission mode limits what it can do on behalf of the signed-in user. It does not need an external MCP credential.

## Access boundaries

Official web, desktop and mobile clients share the same JSON access-token and refresh-token protocol. See [web session ownership](features/accounts/frontend-design.md) and the [first-party API contract](features/accounts/backend-design.md#http-contracts). Client persistence is separate from the wire protocol.

| Caller | Credential | Limit |
| --- | --- | --- |
| Official web, desktop or mobile app | [First-party session](features/accounts/backend-design.md) | User identity; independent sign-ins |
| MCP client using browser consent | [OAuth grant](features/oauth/backend-design.md) | Approved app, resource and scopes |
| Personal tool or script | [PAT](features/personal-access-tokens/backend-design.md) | Token scope; no refresh session |
| Local file transfer tool | [Upload ticket](features/mcp-uploads/backend-design.md) | Upload only, within the approved target and time window |

OAuth and PAT credentials work only on endpoints that explicitly accept them. Access is limited by both the credential and the user's rights to the target. A ticket cannot broaden either.

| Endpoint group | First-party JWT | OAuth access JWT | PAT |
| --- | --- | --- | --- |
| Protected first-party REST, account and credential management | Yes | No | No |
| MCP tool calls | No | Within scope | Within scope |
| Media: GET /api/media/quota | Yes | Read | Read |
| Media: POST /api/media, DELETE /api/media/{id} | Yes | Write | Write |

The listed scopes are minimums. Manage includes Write and Read, not access to first-party management APIs. Public resources, browser consent, token exchange and upload tickets have separate access rules. Upload tickets do not grant media read access. Media reads follow the [storage access rules](features/storage/backend-design.md); SharpNote does not sign media read URLs. When the [Media Worker](deployment.md#55-media-worker) serves a file, the backend still decides whether the caller may read it. [Pronunciation audio](features/pronunciations/backend-design.md) is public and has a separate cache policy.

## Reading the designs

Paths under a project name are relative to that project. Database fields use PostgreSQL types: `uuid` maps to C# `Guid`; `timestamptz` maps to UTC `DateTimeOffset`. A trailing `?` means nullable or optional. PK, FK and UQ mean primary key, foreign key and unique constraint. Grouped fields share the listed type unless specified separately.
