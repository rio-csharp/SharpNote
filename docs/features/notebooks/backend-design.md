# Notebooks — backend design

[Requirements](requirements.md) · [Frontend design](frontend-design.md) · [Access boundaries](../../architecture.md#access-boundaries)

**Scope:** NB-01 through NB-34. This design covers metadata, addresses, ownership, read-only sharing, trash and notebook lists.

## Data and ownership

The notebook module owns exactly three tables: `Notebooks`, `NotebookShares` and `NotebookAccessCodes`. Each notebook has one owner, zero or more direct recipients and at most one active access code. Pages, blocks and media belong to their own modules.

| Entity | Fields and constraints |
| --- | --- |
| Notebook | `Id` uuid PK, `OwnerId` uuid FK to user, `Title` varchar(120), `Slug` varchar(60), `Description` varchar(2000)?, `Icon` text?, `Visibility` varchar(16) default `Private`, `IsPinned` boolean default false, `CreatedAtUtc` and `UpdatedAtUtc` timestamptz, `TrashedAtUtc` timestamptz?. Only fields marked `?` are nullable. |
| NotebookShare | `NotebookId` uuid FK, `RecipientId` uuid FK to a registered user, `GrantedAtUtc` timestamptz. All required. Composite PK (`NotebookId`, `RecipientId`); index by recipient and grant order (NB-T11). |

The third table stores the [access code](#link-and-code-sharing-nb-03) for a private notebook when enabled.

### Domain and persistence decisions

| ID | Decision |
| --- | --- |
| NB-T01 | Store the owner's pin preference in `Notebook.IsPinned`. Pinning does not require a timestamp or a manual rank. |
| NB-T02 | Map the `NotebookVisibility` enum to the strings `Private` and `Public` in PostgreSQL. |
| NB-T03 | Derive `IsTrashed` from `TrashedAtUtc is not null`. Do not persist a second flag. |
| NB-T04 | Keep metadata, visibility and pinning on the notebook itself. There is no independent settings or preferences table. |
| NB-T05 | Map the three notebook tables above. A share link uses the notebook's access code and has no separate row. |

The owner is not a recipient. A `NotebookShare` row grants read access immediately. The username is lookup input, not the stored identity. Resolve recipient names for display from user records. There is no role, invitation identifier, pending state or separate acceptance operation. Revocation and leaving delete the same relationship.

### PostgreSQL constraints and indexes

The three tables use seven indexes, including their primary keys. `Notebooks` has a primary key on `Id`. Both owner-scoped unique indexes include trashed rows so a title or slug is released only on permanent deletion.

| ID | Decision |
| --- | --- |
| NB-T06 | Trim titles before persistence and preserve the display case. Create a unique expression index on `Notebooks ("OwnerId", lower("Title"))`. Use PostgreSQL's same case conversion and collation for conflict checks. |
| NB-T07 | Enforce uniqueness on `Notebooks ("OwnerId", "Slug")` using the normalized lowercase slug. |
| NB-T08 | Use the leading owner key of the unique indexes to support owned and trash queries. Neither list needs a dedicated ordering index. |
| NB-T09 | Index public discovery with `("UpdatedAtUtc" DESC, "Id" DESC) WHERE "Visibility" = 'Public' AND "TrashedAtUtc" IS NULL` on `Notebooks`. This partial index does not supply the computed activity order. Check its usefulness against representative public queries. |
| NB-T10 | Use literal substring filters without notebook-specific trigram GIN indexes on title or description. |
| NB-T11 | Use the `NotebookShares` primary key `("NotebookId", "RecipientId")` and one secondary index `("RecipientId", "GrantedAtUtc" DESC, "NotebookId" DESC)`. |
| NB-T12 | Use `NotebookAccessCodes."NotebookId"` as both primary key and foreign key to the notebook. No separate ID or secondary index is needed. |

Verify the physical indexes in PostgreSQL, including the expression and partial predicate. Test concurrent title and slug conflicts, and inspect the public list query plan with representative data before drawing performance conclusions.

## Metadata and addresses (NB-06 through NB-10)

`SharpNote.Host/Controllers/NotebooksController.cs` exposes the following first-party operations. Creation returns 201 and the saved notebook. Updates return 200 and the saved notebook unless marked 204.

| Operation | Request | Behavior |
| --- | --- | --- |
| POST `/api/notebooks` | `{ title, description?, icon?, slug? }` | Create a private notebook for the authenticated owner. Missing or blank slug requests automatic generation. |
| PUT `/api/notebooks/{id}` | `{ title, description?, icon? }` | Owner updates metadata without changing the slug. |
| PUT `/api/notebooks/{id}/slug` | `{ slug }` | Owner explicitly selects a new address. Do not keep historical slugs or redirects. |
| PUT `/api/notebooks/{id}/visibility` | `{ visibility }` | Owner sets `private` or `public`. Publish and remove any access code atomically. |
| PUT `/api/notebooks/{id}/pin` | `{ isPinned }` | Owner sets the desired boolean on an active notebook. Return 204, including on a no-op. |

### Management boundaries

| ID | Decision |
| --- | --- |
| NB-T55 | Pinning sets a required boolean, never toggles the current value. A repeated request does not change timestamps or create a second effect. |
| NB-T56 | The domain creates private notebooks. The REST creation DTO and the MCP creation tool have no visibility input. Only an explicit visibility change can publish a notebook. |
| NB-T57 | Permanent deletion requires first-party authentication, ownership and a trashed notebook. MCP may trash and restore within scope but must not advertise or dispatch `delete_notebook` or offer an equivalent permanent-delete operation. Manage does not bypass this boundary. |

- Trim titles and preserve display case. Reject blank titles. Normalize blank descriptions to null. Validate an optional icon as a single emoji, allowing multi-code-point sequences. There is no cover field.
- Use the PostgreSQL unique indexes in NB-T06 and NB-T07 as the final authority for title and slug conflicts. Distinguish title and slug conflicts, including concurrent writes. Report reserved names in trash to the owner.
- `NotebookSlug.cs` normalizes to lowercase. Allow ASCII letters and digits separated by single hyphens, up to 60 characters. Derive a readable slug from the title when possible; otherwise generate a short random identifier. On a generated collision append a random suffix within the length limit and retry. Reject conflicting custom values without rewriting them.

### Timestamps and list activity

| ID | Decision |
| --- | --- |
| NB-T39 | Advance `Notebook.UpdatedAtUtc` only for actual changes to title, description, icon, slug or explicit visibility changes. Reads, no-ops, pinning, sharing, access codes and unattached uploads do not count. |
| NB-T40 | Project `LastActivityAtUtc` in the backend list query. Do not store it or ask clients to load pages to calculate it. |
| NB-T41 | Page and block edits, including imports and MCP writes, maintain the affected pages' own timestamps. Do not write to the notebook row for activity tracking. |
| NB-T42 | Both notebooks and pages persist immutable `CreatedAtUtc` and independent `UpdatedAtUtc`. Initialize both to the same instant, even if creation time is not displayed. |
| NB-T43 | Notebook trash and restore preserve its metadata timestamp, including the forced visibility and pin changes on trash. |
| NB-T44 | Use `TimeProvider.GetUtcNow()` after acquiring necessary locks. Reuse the instant within the operation and do not regress a stored update timestamp. |
| NB-T45 | Compute the later of `Notebook.UpdatedAtUtc` and the latest `Page.UpdatedAtUtc` for that notebook where `TrashedAtUtc IS NULL`. With no matching page, use the notebook timestamp. |
| NB-T46 | On `Pages`, use a partial index on `("NotebookId", "UpdatedAtUtc" DESC) WHERE "TrashedAtUtc" IS NULL` for latest-page lookup. This index belongs to the page module. |
| NB-T47 | Activity reflects current data, not an audit trail. It may move backward when the newest page is no longer included. |
| NB-T48 | Do not synchronize activity through triggers, interceptors, domain events, background jobs or materialized summaries. |

In the read stores, use a single SQL projection with a correlated latest-page lookup. For owned and public lists, compute activity across matching notebooks before ordering and pagination. Do not fetch pages per notebook in application code. Verify query plans with representative data: the page index supports individual lookups, not the final cross-notebook sort. Accept this query cost without precomputing activity.

### Notebook concurrency and transactions

| ID | Decision |
| --- | --- |
| NB-T49 | Map PostgreSQL `xmin` as the EF Core concurrency token for `Notebook`. Do not add a business version column. |
| NB-T50 | Do not expose a client version for notebook edits. A change committed before the handler loads the row is not detected as a stale form submission. |
| NB-T51 | Use the repository's `lockForUpdate` flag for notebook coordination. Ordinary reads do not request a row lock. |
| NB-T52 | A single EF Core save normally suffices for creation, metadata, slug, pinning and restoration. Use an explicit transaction for row locks, multiple saves or coordinated bulk and tracked writes. |
| NB-T53 | For visibility changes, access-code management, owner grants and revocations, trash and permanent deletion, lock the target notebook with `FOR NO KEY UPDATE` inside the transaction. Validate current ownership and state under the lock before dependent writes. Commit all changes together. |
| NB-T54 | For detected write conflicts, roll back and return 409. Do not automatically merge, overwrite or retry the conflicting change. Duplicate grants retain their specified idempotent behavior. |

Test publication against code issuance, trash against sharing, and permanent deletion against restoration. A successful restore must not be followed by deletion based on a stale trash check.

## Files and dependencies

Paths are relative to each project under `server/src/`.

| File or directory | Responsibility |
| --- | --- |
| `SharpNote.Domain/Notebooks/Notebook.cs`, `NotebookShare.cs` | Ownership, visibility and the direct read grant. |
| `SharpNote.Application/Notebooks/Shared/NotebookReadAccessEvaluator.cs` | Determine whether the caller can read. Reject trashed content first, then evaluate owner, public, shared and access-code paths in order. |
| `SharpNote.Application/Notebooks/Shared/NotebookAccessResolver.cs` | Centralize authenticated ownership checks for notebook, content and sharing changes. |
| `SharpNote.Application/Notebooks/{CreateNotebook,UpdateNotebook,RenameNotebook,ChangeNotebookVisibility,SetNotebookPin}/` | Validate metadata and apply explicit owner changes. Pinning and visibility are not part of a metadata save. |
| `SharpNote.Infrastructure/Persistence/{NotebookReadStore,NotebookShareReadStore}.cs` | Filter by membership, project list fields and apply ordering before pagination. |
| `SharpNote.Application/Notebooks/{ShareNotebook,ListNotebookShares,RevokeNotebookShare,ListSharedNotebooks,LeaveSharedNotebook}/` | Resolve the caller, enforce access, execute queries and manage write transactions through application interfaces. |
| `SharpNote.Infrastructure/Persistence/Configurations/NotebookShareConfiguration.cs` | Map the required relationships, composite key and recipient index in EF Core. |
| `SharpNote.Host/Controllers/{Notebooks,PublicNotebooks,NotebookShares,NotebookAccessCodes}Controller.cs` | Bind the corresponding HTTP contracts, enforce authentication where required and map application results. |

## Notebook lists and pinning (NB-19 through NB-25)

- Under `/api/notebooks`, the base GET lists active notebooks owned by the caller, `/shared` lists active notebooks joined through the caller's direct grants, `/public` lists all active public notebooks without requiring authentication, and `/trash` lists the caller's trashed notebooks. Public visibility does not exclude a direct grant. Access codes never create list membership.
- Only the owner may change the pin preference for an active notebook. Treat it as a private ordering preference, not a metadata edit. Do not advance `UpdatedAtUtc` or expose the preference to readers.
- In `NotebookReadStore.cs`, order the active owned query by pinned first, then apply the list order within each group before pagination. Public, shared and trash ordering must ignore pinning.

### Read and list responses

- The common list summary contains `id`, `ownerUserName`, `ownerDisplayName`, `slug`, `title`, nullable `description` and `icon`, `visibility` and `lastActivityAtUtc`. Only the owned active list includes `isPinned`. Trash summaries include `trashedAtUtc`. Public and shared summaries never reveal private pin preferences.
- A saved notebook response contains the notebook identity, owner names, metadata, visibility and the stored `createdAtUtc` and `updatedAtUtc`. These are not the computed list activity. Read responses also report `accessKind`: `owner`, `public`, `shared` or `access-code`. No response exposes a collaborator role.
- `GET /api/notebooks/{id}` is an authenticated read. `GET /api/notebooks/by-url/{userName}/{slug}` supports anonymous reads. Evaluate access to the resolved notebook before returning details. Only the dedicated owner code endpoints return access-code plaintext.

## Filtering and pagination (NB-26 through NB-34)

All four list endpoints accept optional `search`, `page` and `pageSize`, with no `sort` parameter. Return `items`, `page`, `pageSize`, `totalCount` and `totalPages`. Use the shared paging limits. The web client requests 12 items explicitly. Notebook list tools in `SharpNote.Application/Tools/NotebookTools.cs` use the same fixed ordering and query inputs.

Apply access and list membership constraints before filtering. Trim the search term and treat blank input as no filter. Use case-insensitive substring matching against title or description only. Escape PostgreSQL pattern characters so the input is literal. Count and page the same filtered query. Do not join page content or rank matches.

| List | Order before applying offset and limit |
| --- | --- |
| My notebooks | Pinned first, then `LastActivityAtUtc` descending within each group |
| Shared with me | `NotebookShare.GrantedAtUtc` descending |
| Public notebooks | `LastActivityAtUtc` descending |
| Trash | `TrashedAtUtc` descending |

Use notebook ID descending as the final tie-breaker in every list. Return an empty page with the filtered count if the requested offset exceeds the result set.

## Trash and restoration

- Use `TrashedAtUtc` to distinguish trashed notebooks from active ones. Do not schedule automatic deletion.
- `POST /api/notebooks/{id}/trash`: return 204 on success. The owner-only trash handler locks the notebook, sets the trash timestamp and private visibility, clears the pin, and deletes all direct grants and the access code in one transaction. Serialize this with sharing and publication changes.
- `GET /api/notebooks/trash`: return only the caller's trashed notebook summaries. Exclude trashed notebooks from public and shared lists, content search and all ordinary content access, including owner and MCP requests.
- `POST /api/notebooks/{id}/restore`: return 200 on success. The owner-only restore handler clears the trash timestamp and returns the private notebook. Preserve its content, title and slug. Do not recreate grants, codes or pins.
- `DELETE /api/notebooks/{id}`: the first-party delete handler requires ownership and a trashed notebook (NB-T57). Reject active notebooks with 409. Enforce the trash precondition at deletion time so a concurrent restore cannot result in deleting an active notebook. Remove the notebook, pages, blocks and related database records atomically. Return 204 on success. Do not require a title parameter or provide a bulk endpoint.
- Trashing does not release storage quota. Account for file storage until it is actually freed. Physical object cleanup and quota accounting belong to the storage subsystem.

## Authorization

| ID | Decision |
| --- | --- |
| NB-T13 | Do not model notebook roles or role inheritance. A direct grant permits reading only. |
| NB-T14 | Use `NotebookAccessResolver.RequireOwnerAsync` for notebook and content writes, uploads and management. Check lifecycle preconditions separately. Leaving a share affects only the caller's own grant. |
| NB-T15 | `NotebookReadAccessEvaluator.EvaluateAsync` returns `NotebookAccessKind?`. The result describes the successful read path, not a role or list membership. Null denies access. |
| NB-T16 | Deny trashed content first, including for the owner. For active notebooks, stop at the first match: Owner → Public → Shared → AccessCode. Skip share lookups for anonymous readers and for public reads. Verify the code only if no other path grants access. |
| NB-T17 | Return `accessKind` on the notebook read response, not a set of per-action permission flags. Enforce each operation independently on the server. |
| NB-T18 | Return the same 404 for a missing notebook, denied resource access, unavailable content or an incorrect code. Do not disclose whether a code exists. Use 401 for missing authentication on protected endpoints, 400 for malformed input and 409 for conflicts such as an invalid lifecycle transition by the verified owner. |
| NB-T19 | Reuse an authorization decision only within one request for the same caller, resource and operation while its inputs remain valid. Do not cache grants across requests. |
| NB-T20 | Enforce OAuth or PAT scopes at the MCP boundary independently of notebook authorization. Both checks must succeed. A Manage scope does not confer ownership. |

A public notebook can also appear in a recipient's shared list. Its read result is Public for that recipient. If the owner makes it private again, the same recipient reads through Shared while the grant remains active. Test this transition, denial after revocation, and the absence of share lookups on public reads.

- A private notebook is not publicly discoverable. A visitor may read a public notebook without signing in. Public discovery and direct grants are separate queries.
- Reject ordinary reads of trashed notebooks. For an active notebook, use the read evaluator for the notebook, page tree, pages and associated media. A valid direct share needs no additional code.
- No protected sharing REST route accepts an MCP credential.

## Link and code sharing (NB-03)

`SharpNote.Domain/Notebooks/NotebookAccessCode.cs` represents one active credential per private notebook. Use `NotebookId` (uuid PK and FK) as the credential row identity. Store the recoverable, encrypted `ProtectedCode` and UTC creation and update times. Absence of a row means disabled. A link has no separate record, grant or expiry.

### Share link and read contract

| ID | Decision |
| --- | --- |
| NB-T21 | Use the ordinary notebook address with a fragment, e.g. `/n/rio/english-learning#code=ABCD-EFGH-JKMP-QRST`. Do not put credentials in a query string or path. |
| NB-T22 | Extract and remove the code from the current history entry before routing, analytics, return URL generation or API calls. |
| NB-T23 | Both entry paths use `GET /api/notebooks/by-url/{userName}/{slug}` with the candidate code. The normal read evaluator verifies it when needed. There is no separate verification endpoint. |
| NB-T24 | Only a successful response with `accessKind: "access-code"` confirms the candidate. An owner, public or direct-grant read does not validate it. |
| NB-T25 | Remember confirmed codes in the visitor's tab using `sessionStorage`, with an in-memory fallback for that page lifetime only. This does not establish an account session. |
| NB-T26 | Send `X-Notebook-Code` only for relevant reads of the target notebook. A bearer token may accompany it. Neither credential replaces the other. |
| NB-T27 | Use 16 Crockford Base32 characters (`0123456789ABCDEFGHJKMNPQRSTVWXYZ`). Ignore spaces and hyphens, uppercase ASCII letters and reject other characters or incorrect length. Group by four for display and links; use the ungrouped canonical form in headers and browser storage. |
| NB-T28 | Changing a slug changes the share URL, not the credential. Never redirect the old address or transfer authorization if the old slug is reused. Resolve the target first and check only that notebook's credential. |

### Access code protection and deployment

| ID | Decision |
| --- | --- |
| NB-T29 | `SharpNote.Infrastructure/Notebooks/AccessCodeProtector.cs` uses .NET `AesGcm` with a 32-byte key, a fresh random 12-byte nonce per encryption and a 16-byte authentication tag. |
| NB-T30 | Bind each encrypted code to its immutable notebook ID as associated data. A slug change does not require re-encryption. |
| NB-T31 | Reserve `AccessCodeEncryption` keys exclusively for notebook codes. Media upload tickets and other services must not depend on these options or reuse the keys. |
| NB-T32 | `KeyId` names the active `Key`. Encrypt only with the active key. Store the format version, key ID and Base64-encoded nonce, tag and ciphertext in `ProtectedCode`. Resolve the indicated key from the active key or the read-only `PreviousKeys` dictionary. |
| NB-T33 | Operators rotate keys manually. Retain keys needed by stored records and restorable backups. There is no automatic rotation or background re-encryption job. Treat compromise separately from routine rotation. |
| NB-T34 | Provide all key settings through environment variables or Kubernetes Secrets. Support historical keys in Helm. The `appsettings.json` template contains empty `KeyId` and `Key` strings and an empty `PreviousKeys` object. Never commit real keys. |
| NB-T35 | Validate at startup. Reject missing or invalid active settings, invalid historical entries and active/historical key ID collisions. Keys must decode from Base64 to exactly 32 bytes. |
| NB-T36 | Isolate an unreadable credential. Preserve the row, log a diagnostic without secrets and deny code-dependent reads with the generic 404. Allow independent access. Tell the owner the code is unavailable and allow explicit regeneration or disable without decrypting the old value. |
| NB-T37 | Store no additional code hash. Decrypt only when needed and compare canonical code bytes in fixed time. Do not cache plaintext on the server. |
| NB-T38 | `NotebookAccessCodes` has four required fields: `NotebookId` uuid PK/FK, `ProtectedCode` text, `CreatedAtUtc` and `UpdatedAtUtc` timestamptz. Insert on enable, replace the ciphertext and update time on regeneration, and physically delete on disable, publication or trash. No credential history. |

Check active and historical key reads, notebook binding, rotation without changing links, rejected startup configuration and owner recovery from an unreadable record.

### Owner operations

`SharpNote.Application/Notebooks/` owns issue, status and disable operations. Infrastructure supplies random generation and reversible protection. Generate 16 Crockford Base32 characters, displayed in four groups separated by hyphens. Use `NotebookAccessCodeFormat` for consistent input normalization. Only the owner may retrieve the code. Keep secrets out of logs and prevent HTTP caching of code-bearing responses.

`SharpNote.Host/Controllers/NotebookAccessCodesController.cs` exposes these paths relative to `/api/notebooks`:

| Operation | Caller and input | Success |
| --- | --- | --- |
| GET `/{id}/access-code` | Owner | 200, `{ isEnabled, code, createdAtUtc, updatedAtUtc }`; the last three fields are null when disabled |
| POST `/{id}/access-code` | Owner of a private notebook | 200, `{ code, issuedAtUtc }`; issue or replace the single code |
| DELETE `/{id}/access-code` | Owner | 204, delete the credential |

- Require first-party authentication for management (401 if absent); reject non-owners with 404. Reject issuance on a public notebook with 409. Return 404 for an unavailable notebook or a failed read with no independent access path.
- Serialize issuance, disable and publication against the notebook. Commit deletion of the code in the same transaction as publication. Returning to private never reactivates an old credential. These changes do not alter direct grants.
- `Shared/NotebookAccessCodeVerifier.cs` checks the same credential for either entry path. Verification is not a lasting authorization. On protected reads relying on a code, validate `X-Notebook-Code` against the target notebook's active credential. The next such request after regeneration or deletion must reject the old code. Evaluate independent public, owner and account access separately.

## Direct sharing HTTP contracts

All paths below are relative to `/api/notebooks` and require first-party authentication. `recipient` is a username. A share response contains `{ notebookId, recipient, grantedAtUtc }`.

| Operation | Input | Success |
| --- | --- | --- |
| GET `/{id}/shares` | Owner only | 200, array of direct shares |
| POST `/{id}/shares` | Owner, `{ recipient }` | 200, one share |
| POST `/{id}/shares/revoke` | Owner, `{ recipient }` | 204, recipient grant removed |
| GET `/shared` | Current user; optional search, page and pageSize | 200, paged notebook summaries for this recipient |
| POST `/{id}/shares/leave` | Current recipient; no target user in the request | 204, caller's grant removed |

## Direct share request flow

1. Authenticate the caller (401 if missing or invalid). Check ownership before resolving a recipient for share administration. Return 404 for an unavailable notebook or an unauthorized management request.
2. For a grant, resolve the username using the account lookup rules. Reject empty input, self-sharing and unknown accounts without storing any row. Do not reserve a username for future registration.
3. Insert the grant atomically. Duplicate requests, including concurrent requests, return the same grant without changing its original timestamp. Do not expose a database constraint error.
4. For revoke or leave, delete only the matching pair. Derive the recipient from the authenticated caller on leave. After commit, the next list and read requests must reflect the change. Re-evaluate any independent read path rather than treating revocation as a global ban.

Test both directions of removal, cross-account isolation, concurrent duplicate grants, rejected writes by readers and the absence of account grants for anonymous readers.

## Errors and acceptance checks

Use the shared problem response with a stable code. Map invalid fields to 400 and missing first-party credentials to 401. Use 404 `notebook_not_found` for missing or inaccessible notebooks. For an authorized owner, distinguish these 409 cases:

| Code | Client action |
| --- | --- |
| `notebook_title_taken`, `notebook_slug_taken` | Keep form input and identify the conflicting field. |
| `notebook_in_trash`, `notebook_not_in_trash` | Refresh the affected list and present the actions valid for its current state. |
| `notebook_public_access_code_not_allowed` | Refresh visibility before presenting code controls. |
| `concurrency_conflict` | Keep unsaved input; offer reload without automatically replaying the write. |

Verify the [acceptance scenarios](requirements.md#acceptance-scenarios) through the relevant HTTP and MCP entry points. Test that creation never publishes, duplicate pin requests are idempotent, private fields stay out of public results and MCP cannot permanently delete even via direct invocation. Use isolated PostgreSQL for constraint, ordering, transaction and concurrency tests.
