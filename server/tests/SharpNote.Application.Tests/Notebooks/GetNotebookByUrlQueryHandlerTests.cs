using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.GetNotebookByUrl;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class GetNotebookByUrlQueryHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task Evaluates_access_order_owner_then_public_without_share_lookup_then_shared_then_code()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public, "notes", "Notes");
        var reader = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, reader);
        _scenario.CurrentUser.UserId = reader.Id;

        var publicRead = await Handle("tom", "notes", "WRONG-CODE");
        Assert.True(publicRead.IsSuccess);
        Assert.Equal("public", publicRead.Value!.AccessKind);
        Assert.Equal(0, _scenario.Shares.ExistsCallCount);

        notebook.ChangeVisibility(NotebookVisibility.Private, _scenario.Clock.Now.AddMinutes(1));
        var sharedRead = await Handle("tom", "notes");
        Assert.True(sharedRead.IsSuccess);
        Assert.Equal("shared", sharedRead.Value!.AccessKind);
        Assert.Equal(1, _scenario.Shares.ExistsCallCount);

        _scenario.Shares.Shares.Clear();
        _scenario.AddAccessCode(notebook);
        var codeRead = await Handle("tom", "notes", FakeAccessSecretService.DefaultCode);
        Assert.True(codeRead.IsSuccess);
        Assert.Equal("access-code", codeRead.Value!.AccessKind);

        var wrongCode = await Handle("tom", "notes", "ZYXW-VTSR-QPNM-KJHG");
        Assert.Equal(NotebookErrors.NotFound, wrongCode.Error);
    }

    [Fact]
    public async Task Trashed_notebook_is_denied_even_to_owner()
    {
        var notebook = _scenario.AddNotebook("notes", "Notes");
        notebook.MoveToTrash(_scenario.Clock.Now);

        var result = await Handle("tom", "notes");
        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    private Task<Result<NotebookReadResponse>> Handle(string userName, string slug, string? code = null) =>
        new GetNotebookByUrlQueryHandler(
            _scenario.CurrentUserService,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.ReadAccessEvaluator
        ).Handle(new GetNotebookByUrlQuery(userName, slug, code), CancellationToken.None);
}
