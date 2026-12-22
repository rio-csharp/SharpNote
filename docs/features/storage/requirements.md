# File storage — requirements

[Feature guide](../../README.md) · [Frontend design](frontend-design.md) · [Backend design](backend-design.md)

**Product draft:** FILE-01, FILE-02

## User needs

| ID | Expected behavior |
| --- | --- |
| FILE-01 | The operator provides S3 storage for the entire instance. Users do not supply a bucket, configure storage credentials or unlock a personal key vault. Server-local disk is not a file storage option or a fallback. |
| FILE-02 | Sharing storage never grants access to another user's files. File access depends on the notebook, the file's rules and the caller's permissions. |

## Acceptance scenarios

- Upload a permitted file without configuring personal storage.
- Publish a notebook. This does not expose the entire bucket or unrelated private files.
- If S3 is unavailable, the upload does not report success and the server does not persist the file on local disk.
- Notebook write permission does not allow a user or MCP client to change the instance's storage settings.
