using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeAccessSecretService : IAccessCodeGenerator, IAccessCodeProtector
{
    public const string DefaultCode = "ABCD-EFGH-JKMN-PQRS";

    public string NextCode { get; set; } = DefaultCode;

    public List<string> IssuedCodes { get; } = [];

    public AccessCode Generate()
    {
        IssuedCodes.Add(NextCode);

        return AccessCode.Parse(NextCode);
    }

    public string Protect(Guid notebookId, AccessCode code) => $"fake:{notebookId:N}:{code.Reveal()}";

    public bool TryUnprotect(Guid notebookId, string protectedCode, out AccessCode code)
    {
        var prefix = $"fake:{notebookId:N}:";
        if (protectedCode.StartsWith(prefix, StringComparison.Ordinal) && AccessCode.TryParse(protectedCode[prefix.Length..], out code))
        {
            return true;
        }

        code = null!;
        return false;
    }
}
