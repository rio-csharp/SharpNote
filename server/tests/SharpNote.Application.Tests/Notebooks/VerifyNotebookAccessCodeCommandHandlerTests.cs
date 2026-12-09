using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.VerifyNotebookAccessCode;
using SharpNote.Domain.Notebooks;
using SharpNote.Application.Tests.Fakes;

namespace SharpNote.Application.Tests.Notebooks;

public class VerifyNotebookAccessCodeCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task A_correct_code_is_accepted()
    {
        var notebook = _scenario.AddNotebook("my-notes");
        _scenario.AddAccessCode(notebook);

        Assert.True((await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode)).IsSuccess);
    }

    [Fact]
    public async Task The_code_is_accepted_with_any_case_or_separator()
    {
        var notebook = _scenario.AddNotebook("my-notes");
        _scenario.AddAccessCode(notebook);

        Assert.True((await Handle("tom", "my-notes", "  abcd efgh jkmn pqrs ")).IsSuccess);
    }

    [Fact]
    public async Task A_wrong_code_is_not_found()
        => Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes", "ZZZZ-ZZZZ-ZZZZ-ZZZZ")).Error);

    [Fact]
    public async Task A_malformed_code_is_not_found()
    {
        var notebook = _scenario.AddNotebook("my-notes");
        _scenario.AddAccessCode(notebook);

        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes", "too-short")).Error);
    }

    [Fact]
    public async Task A_notebook_without_a_code_is_not_found()
    {
        _scenario.AddNotebook("my-notes");

        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode)).Error);
    }

    [Fact]
    public async Task A_public_notebook_cannot_be_verified_with_an_access_code()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public, "my-notes");
        _scenario.AddAccessCode(notebook);

        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode)).Error);
    }

    [Fact]
    public async Task An_unknown_notebook_is_not_found()
    {
        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode)).Error);
        Assert.Equal(NotebookErrors.NotFound, (await Handle("nobody", "my-notes", FakeAccessSecretService.DefaultCode)).Error);
    }

    [Fact]
    public async Task A_trashed_notebook_cannot_be_unlocked()
    {
        var notebook = _scenario.AddNotebook("my-notes");
        _scenario.AddAccessCode(notebook);
        notebook.MoveToTrash(_scenario.Clock.Now);

        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode)).Error);
    }

    [Fact]
    public async Task Verifying_writes_nothing()
    {
        var notebook = _scenario.AddNotebook("my-notes");
        _scenario.AddAccessCode(notebook);

        await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode);
        await Handle("tom", "my-notes", "ZZZZ-ZZZZ-ZZZZ-ZZZZ");

        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    private Task<Result> Handle(string userName, string slug, string code)
        => new VerifyNotebookAccessCodeCommandHandler(
                _scenario.Users,
                _scenario.Notebooks,
                _scenario.Access,
                _scenario.Secrets)
            .Handle(new VerifyNotebookAccessCodeCommand(userName, slug, code), CancellationToken.None);
}
