# File storage — frontend design

[Feature guide](../../README.md) · [Requirements](requirements.md) · [Backend design](backend-design.md) · [Architecture](../../architecture.md)

**Proposed design:** FILE-01, FILE-02

## Scope: access boundaries only

The storage feature has not had a full product or frontend review. The instance provides S3 storage. The web client does not ask users to configure buckets, enter storage keys or unlock an S3 vault.

The client works with authorized file references, not operator credentials. A public notebook does not make unrelated files accessible. Do not report a failed storage operation as successful.

## Deferred

File selection, upload progress, downloads, retry behavior, component paths and ordinary web upload contracts belong to the storage review. The [backend draft](backend-design.md) does not commit the web UI to a specific transfer path.
