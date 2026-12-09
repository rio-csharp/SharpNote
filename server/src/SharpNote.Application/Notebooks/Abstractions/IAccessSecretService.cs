using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

public interface IAccessSecretService
{
    AccessCode IssueCode();

    string Protect(Guid notebookId, AccessCode code);

    bool TryUnprotect(Guid notebookId, string protectedCode, out AccessCode code);
}
