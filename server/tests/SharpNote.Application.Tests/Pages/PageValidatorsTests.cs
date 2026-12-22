using SharpNote.Application.Pages.ChangePageIcon;
using SharpNote.Application.Pages.ChangePageTitle;
using SharpNote.Application.Pages.CreatePage;
using SharpNote.Application.Pages.GetPageByUrl;

namespace SharpNote.Application.Tests.Pages;

public class PageValidatorsTests
{
    [Fact]
    public void Page_commands_reject_nul_in_title()
    {
        const string title = "Bad\0title";
        var create = new CreatePageCommandValidator().Validate(new CreatePageCommand(Guid.NewGuid(), title, null, null, null, null));
        var rename = new ChangePageTitleCommandValidator().Validate(new ChangePageTitleCommand(Guid.NewGuid(), title));

        Assert.Equal("Title", Assert.Single(create.Errors).PropertyName);
        Assert.Equal("Title", Assert.Single(rename.Errors).PropertyName);
    }

    [Theory]
    [InlineData("not-emoji")]
    [InlineData("📘📗")]
    public void Page_icon_validators_reject_invalid_emoji(string icon)
    {
        var create = new CreatePageCommandValidator().Validate(new CreatePageCommand(Guid.NewGuid(), "Valid", null, icon, null, null));
        var change = new ChangePageIconCommandValidator().Validate(new ChangePageIconCommand(Guid.NewGuid(), icon));

        Assert.Equal("Icon", Assert.Single(create.Errors).PropertyName);
        Assert.Equal("Icon", Assert.Single(change.Errors).PropertyName);
    }

    [Theory]
    [InlineData("tom\0", "notes", "page", "UserName")]
    [InlineData("tom", "no\0tes", "page", "NotebookSlug")]
    [InlineData("tom", "notes", "pa\0ge", "PageSlug")]
    public void Page_lookup_rejects_nul_in_url_parameters(string userName, string notebookSlug, string pageSlug, string property)
    {
        var result = new GetPageByUrlQueryValidator().Validate(new GetPageByUrlQuery(userName, notebookSlug, pageSlug));

        Assert.Equal(property, Assert.Single(result.Errors).PropertyName);
    }
}
