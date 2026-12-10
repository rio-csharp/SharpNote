using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.ChangeNotebookVisibility;
using SharpNote.Application.Notebooks.CreateNotebook;
using SharpNote.Application.Notebooks.GetNotebookByUrl;
using SharpNote.Application.Notebooks.GetPublicNotebook;
using SharpNote.Application.Notebooks.ListNotebooks;
using SharpNote.Application.Notebooks.ListPublicNotebooks;
using SharpNote.Application.Notebooks.ListSharedNotebooks;
using SharpNote.Application.Notebooks.RenameNotebook;
using SharpNote.Application.Notebooks.RevokeNotebookShare;
using SharpNote.Application.Notebooks.ShareNotebook;
using SharpNote.Application.Notebooks.UpdateNotebook;
using SharpNote.Application.Notebooks.VerifyNotebookAccessCode;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class NotebookValidatorsTests
{
    private readonly CreateNotebookCommandValidator _create = new();
    private readonly UpdateNotebookCommandValidator _update = new();
    private readonly RenameNotebookCommandValidator _rename = new();
    private readonly ChangeNotebookVisibilityCommandValidator _visibility = new();
    private readonly ListNotebooksQueryValidator _list = new();
    private readonly ListPublicNotebooksQueryValidator _publicList = new();
    private readonly ListSharedNotebooksQueryValidator _sharedList = new();
    private readonly VerifyNotebookAccessCodeCommandValidator _verifyCode = new();
    private readonly GetNotebookByUrlQueryValidator _byUrl = new();
    private readonly GetPublicNotebookQueryValidator _publicByUrl = new();
    private readonly ShareNotebookCommandValidator _share = new();
    private readonly RevokeNotebookShareCommandValidator _revoke = new();

    [Fact]
    public void A_create_command_needs_a_title() => Assert.False(_create.Validate(new CreateNotebookCommand("  ", null, "notes")).IsValid);

    [Fact]
    public void A_create_command_rejects_an_overlong_title_and_description()
    {
        var title = new CreateNotebookCommand(new string('a', Notebook.MaxTitleLength + 1), null, "notes");
        var description = new CreateNotebookCommand("Notes", new string('a', Notebook.MaxDescriptionLength + 1), "notes");

        Assert.False(_create.Validate(title).IsValid);
        Assert.False(_create.Validate(description).IsValid);
    }

    [Fact]
    public void Notebook_commands_accept_a_missing_description()
    {
        Assert.True(_create.Validate(new CreateNotebookCommand("Notes", null, "notes")).IsValid);
        Assert.True(_update.Validate(new UpdateNotebookCommand(Guid.NewGuid(), "Notes", null)).IsValid);
    }

    [Theory]
    [InlineData("Bad\0title", null, "Title")]
    [InlineData("Notes", "Bad\0description", "Description")]
    public void Notebook_commands_reject_nul_in_title_or_description(string title, string? description, string property)
    {
        var create = _create.Validate(new CreateNotebookCommand(title, description, "notes"));
        var update = _update.Validate(new UpdateNotebookCommand(Guid.NewGuid(), title, description));

        Assert.Equal(property, Assert.Single(create.Errors).PropertyName);
        Assert.Equal(property, Assert.Single(update.Errors).PropertyName);
    }

    [Fact]
    public void A_create_command_validates_optional_visibility()
    {
        Assert.True(_create.Validate(new CreateNotebookCommand("Notes", null, "notes", "public")).IsValid);
        Assert.False(_create.Validate(new CreateNotebookCommand("Notes", null, "notes", "secret")).IsValid);
        Assert.False(_create.Validate(new CreateNotebookCommand("Notes", null, "notes", "")).IsValid);
    }

    [Fact]
    public void An_update_command_needs_a_title() =>
        Assert.False(_update.Validate(new UpdateNotebookCommand(Guid.CreateVersion7(), "", null)).IsValid);

    [Theory]
    [InlineData("my-notes")]
    [InlineData("  NOTES  ")]
    [InlineData("2026-report")]
    public void A_slug_is_accepted_with_any_case_or_padding(string slug) =>
        Assert.True(_rename.Validate(new RenameNotebookCommand(Guid.CreateVersion7(), slug)).IsValid);

    [Theory]
    [InlineData("")]
    [InlineData("my notes")]
    [InlineData("notes_2")]
    [InlineData("notes/2")]
    public void An_unusable_slug_is_rejected(string slug) =>
        Assert.False(_rename.Validate(new RenameNotebookCommand(Guid.CreateVersion7(), slug)).IsValid);

    [Fact]
    public void An_overlong_slug_is_rejected() =>
        Assert.False(
            _rename.Validate(new RenameNotebookCommand(Guid.CreateVersion7(), new string('a', NotebookSlug.MaxLength + 1))).IsValid
        );

    [Theory]
    [InlineData("private")]
    [InlineData("PUBLIC")]
    public void A_known_visibility_is_accepted(string visibility) =>
        Assert.True(_visibility.Validate(new ChangeNotebookVisibilityCommand(Guid.CreateVersion7(), visibility)).IsValid);

    [Theory]
    [InlineData("unlisted")]
    [InlineData("")]
    public void An_unknown_visibility_is_rejected(string visibility) =>
        Assert.False(_visibility.Validate(new ChangeNotebookVisibilityCommand(Guid.CreateVersion7(), visibility)).IsValid);

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    [InlineData(Paging.MaxPage + 1, 20)]
    public void Out_of_range_paging_is_rejected(int page, int pageSize)
    {
        Assert.False(_list.Validate(new ListNotebooksQuery(NotebookListScope.Active, page, pageSize)).IsValid);
        Assert.False(_publicList.Validate(new ListPublicNotebooksQuery(page, pageSize)).IsValid);
        Assert.False(_sharedList.Validate(new ListSharedNotebooksQuery(page, pageSize)).IsValid);
    }

    [Fact]
    public void The_default_paging_is_valid()
    {
        Assert.True(_list.Validate(new ListNotebooksQuery(NotebookListScope.Active, 1, Paging.DefaultPageSize)).IsValid);
        Assert.True(_publicList.Validate(new ListPublicNotebooksQuery(1, Paging.DefaultPageSize)).IsValid);
        Assert.True(_sharedList.Validate(new ListSharedNotebooksQuery(1, Paging.DefaultPageSize)).IsValid);
    }

    [Fact]
    public void Notebook_list_queries_reject_nul_in_search()
    {
        const string search = "note\0book";

        Assert.Equal(
            "Search",
            Assert.Single(_list.Validate(new ListNotebooksQuery(NotebookListScope.Active, 1, 20, search)).Errors).PropertyName
        );
        Assert.Equal("Search", Assert.Single(_publicList.Validate(new ListPublicNotebooksQuery(1, 20, search)).Errors).PropertyName);
        Assert.Equal("Search", Assert.Single(_sharedList.Validate(new ListSharedNotebooksQuery(1, 20, search)).Errors).PropertyName);
    }

    [Fact]
    public void Verifying_an_access_code_needs_the_code()
    {
        Assert.False(_verifyCode.Validate(new VerifyNotebookAccessCodeCommand("tom", "notes", "  ")).IsValid);
        Assert.False(
            _verifyCode
                .Validate(
                    new VerifyNotebookAccessCodeCommand(
                        "tom",
                        "notes",
                        new string('A', VerifyNotebookAccessCodeCommandValidator.MaxCodeLength + 1)
                    )
                )
                .IsValid
        );
        Assert.True(_verifyCode.Validate(new VerifyNotebookAccessCodeCommand("tom", "notes", "ABCD-EFGH-JKMN-PQRS")).IsValid);
    }

    [Fact]
    public void A_share_command_validates_recipient_and_role()
    {
        Assert.False(_share.Validate(new ShareNotebookCommand(Guid.CreateVersion7(), "  ", NotebookRoleNames.Read)).IsValid);
        Assert.False(_share.Validate(new ShareNotebookCommand(Guid.Empty, "sam", NotebookRoleNames.Read)).IsValid);
        Assert.False(_share.Validate(new ShareNotebookCommand(Guid.CreateVersion7(), "sam", "admin")).IsValid);
        Assert.False(_share.Validate(new ShareNotebookCommand(Guid.CreateVersion7(), "bad recipient", NotebookRoleNames.Read)).IsValid);
        Assert.False(
            _share
                .Validate(
                    new ShareNotebookCommand(
                        Guid.CreateVersion7(),
                        new string('a', NotebookShare.MaxRecipientIdentifierLength + 1),
                        NotebookRoleNames.Read
                    )
                )
                .IsValid
        );
        Assert.True(_share.Validate(new ShareNotebookCommand(Guid.CreateVersion7(), "sam", NotebookRoleNames.Read)).IsValid);
        Assert.True(_share.Validate(new ShareNotebookCommand(Guid.CreateVersion7(), "sam@example.com", NotebookRoleNames.Read)).IsValid);
    }

    [Fact]
    public void Sharing_commands_reject_nul_in_recipient()
    {
        const string recipient = "sam\0@example.com";
        var notebookId = Guid.NewGuid();

        var share = _share.Validate(new ShareNotebookCommand(notebookId, recipient, NotebookRoleNames.Read));
        var revoke = _revoke.Validate(new RevokeNotebookShareCommand(notebookId, recipient));

        Assert.Equal("Recipient", Assert.Single(share.Errors).PropertyName);
        Assert.Equal("Recipient", Assert.Single(revoke.Errors).PropertyName);
    }

    [Theory]
    [InlineData("tom\0", "notes", "UserName")]
    [InlineData("tom", "no\0tes", "Slug")]
    public void Notebook_lookups_reject_nul_in_url_parameters(string userName, string slug, string property)
    {
        var byUrl = _byUrl.Validate(new GetNotebookByUrlQuery(userName, slug, null));
        var publicByUrl = _publicByUrl.Validate(new GetPublicNotebookQuery(userName, slug));
        var verifyCode = _verifyCode.Validate(new VerifyNotebookAccessCodeCommand(userName, slug, "ABCD-EFGH-JKMN-PQRS"));

        Assert.Equal(property, Assert.Single(byUrl.Errors).PropertyName);
        Assert.Equal(property, Assert.Single(publicByUrl.Errors).PropertyName);
        Assert.Equal(property, Assert.Single(verifyCode.Errors).PropertyName);
    }

    [Fact]
    public void By_url_and_public_queries_validate_parameters_and_code_length()
    {
        Assert.False(_publicByUrl.Validate(new GetPublicNotebookQuery(new string('a', User.MaxUserNameLength + 1), "notes")).IsValid);
        Assert.False(
            _byUrl
                .Validate(
                    new GetNotebookByUrlQuery("tom", "notes", new string('A', VerifyNotebookAccessCodeCommandValidator.MaxCodeLength + 1))
                )
                .IsValid
        );
        Assert.True(_byUrl.Validate(new GetNotebookByUrlQuery("tom", "notes", "ABCD-EFGH-JKMN-PQRS")).IsValid);
    }

    [Fact]
    public void A_revoke_command_needs_a_recipient()
    {
        Assert.False(_revoke.Validate(new RevokeNotebookShareCommand(Guid.CreateVersion7(), "  ")).IsValid);
        Assert.True(_revoke.Validate(new RevokeNotebookShareCommand(Guid.CreateVersion7(), "sam")).IsValid);
        Assert.True(_revoke.Validate(new RevokeNotebookShareCommand(Guid.CreateVersion7(), "sam@example.com")).IsValid);
    }
}
