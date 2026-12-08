using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

public interface IAccessSecretService
{
    AccessCode IssueCode();
}
