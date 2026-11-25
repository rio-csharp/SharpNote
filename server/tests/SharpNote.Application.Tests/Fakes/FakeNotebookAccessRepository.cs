using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeNotebookAccessRepository : INotebookAccessRepository
{
    private readonly List<NotebookAccessCode> _accessCodes = [];

    public List<Guid> DeletedAccessCodeNotebookIds { get; } = [];

    public void Seed(NotebookAccessCode accessCode) => _accessCodes.Add(accessCode);

    public Task<NotebookAccessCode?> FindAccessCodeAsync(Guid notebookId, CancellationToken cancellationToken)
        => Task.FromResult(_accessCodes.FirstOrDefault(accessCode => accessCode.NotebookId == notebookId));

    public void AddAccessCode(NotebookAccessCode accessCode) => _accessCodes.Add(accessCode);

    public Task<int> DeleteAccessCodeAsync(Guid notebookId, CancellationToken cancellationToken)
    {
        DeletedAccessCodeNotebookIds.Add(notebookId);

        return Task.FromResult(_accessCodes.RemoveAll(accessCode => accessCode.NotebookId == notebookId));
    }
}
