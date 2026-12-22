# File storage — backend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Frontend design](frontend-design.md) · [Architecture](../../architecture.md)

**Proposed design:** FILE-01, FILE-02

**Review scope:** Authentication, storage ownership and the media signing boundary are settled. File layouts, fields and the media delivery mechanism remain proposals for a later feature review.

**Media delivery:** SharpNote does not issue signed media read URLs or require a `MediaUrlSigning` key. Enforce notebook and file access rules for media reads. The delivery mechanism is a separate decision from [MCP upload tickets](../mcp-uploads/backend-design.md).

## Files and dependencies

```text
SharpNote.Application/Media/
  UploadMedia/UploadMediaCommandHandler.cs
  Abstractions/IMediaStorage.cs
SharpNote.Domain/Media/MediaAsset.cs
SharpNote.Infrastructure/
  Media/S3MediaStorage.cs
  Persistence/SharpNoteDbContext.cs
  Persistence/Configurations/
```

Only the instance operator manages the S3 bucket and service credentials. Neither first-party clients nor MCP clients receive those credentials. There is no server-local file backend, personal bucket configuration or S3 vault unlock flow.

The application checks notebook rights, file access rules and caller scope. Publishing a notebook never means making the bucket public. An approved upload passes through the storage interface; the client does not choose the object key.

## MediaAsset fields

| Fields | Type | Meaning |
| --- | --- | --- |
| Id | uuid | PK; distinct reference for each successful upload |
| UploadedByUserId, NotebookId | uuid | FKs → User.Id and Notebook.Id; from verified authorization, not form fields |
| ObjectKey | text | UQ; server-assigned S3 key, not the original file name |
| OriginalFileName, ContentType | text | Display name and validated media type |
| SizeBytes | bigint | Actual bytes received |
| CreatedAtUtc | timestamptz | Registration time |

## Write flow

The [upload entry point](../mcp-uploads/backend-design.md) supplies a validated target and file stream. The proposed flow transfers bytes through SharpNote.

```text
UploadMediaCommandHandler → allocate Id and ObjectKey
  → IMediaStorage → S3MediaStorage → write object to S3
  → PostgreSQL → insert MediaAsset metadata
  → return assetId, fileName, contentType, sizeBytes
```

PostgreSQL stores ownership and references; S3 stores bytes. They do not share a transaction. Only return success after both writes succeed.

## Failure handling

| Failure | Expected behavior |
| --- | --- |
| Permission or file validation fails | Do not write an object |
| S3 write fails | Return no successful file reference; never fall back to local disk |
| Metadata commit fails after the S3 write | Report failure. Proposed recovery: delete the unregistered object. |

**Open:** how to retry cleanup when compensation fails.
