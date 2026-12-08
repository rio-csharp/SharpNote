using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeAccessSecretService : IAccessSecretService
{
    public const string DefaultCode = "ABCD-EFGH-JKMN-PQRS";

    public string NextCode { get; set; } = DefaultCode;

    public List<string> IssuedCodes { get; } = [];

    public AccessCode IssueCode()
    {
        IssuedCodes.Add(NextCode);

        return AccessCode.Parse(NextCode);
    }
}
