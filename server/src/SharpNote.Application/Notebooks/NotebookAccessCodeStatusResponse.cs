namespace SharpNote.Application.Notebooks;

public sealed record NotebookAccessCodeStatusResponse(
    bool IsEnabled,
    string? Code,
    DateTimeOffset? CreatedAtUtc,
    DateTimeOffset? UpdatedAtUtc
)
{
    public static readonly NotebookAccessCodeStatusResponse NotIssued = new(false, null, null, null);

    public override string ToString() =>
        $"NotebookAccessCodeStatusResponse(IsEnabled = {IsEnabled}, Code = {(Code is null ? "null" : "***")}, CreatedAtUtc = {CreatedAtUtc:O}, UpdatedAtUtc = {UpdatedAtUtc:O})";
}
