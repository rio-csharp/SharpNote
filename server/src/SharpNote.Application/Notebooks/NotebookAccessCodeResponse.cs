namespace SharpNote.Application.Notebooks;

public sealed record NotebookAccessCodeResponse(string Code, DateTimeOffset IssuedAtUtc)
{
    public override string ToString() => $"NotebookAccessCodeResponse(Code = ***, IssuedAtUtc = {IssuedAtUtc:O})";
}
