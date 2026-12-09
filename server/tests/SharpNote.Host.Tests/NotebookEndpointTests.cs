using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using SharpNote.Host.Controllers;

namespace SharpNote.Host.Tests;

public class NotebookEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Anonymous_callers_cannot_create_a_notebook()
    {
        using var content = new StringContent("""{"title":"Notes"}""", Encoding.UTF8, "application/json");
        using var response = await _client.PostAsync("/api/notebooks", content);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("missing_token", await CodeAsync(response));
    }

    [Fact]
    public async Task Anonymous_callers_cannot_list_their_own_notebooks()
    {
        using var response = await _client.GetAsync("/api/notebooks");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_callers_cannot_list_the_trash()
    {
        using var response = await _client.GetAsync("/api/notebooks/trash");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_callers_cannot_trash_a_notebook()
    {
        using var response = await _client.PostAsync($"/api/notebooks/{Guid.CreateVersion7()}/trash", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_callers_cannot_manage_shares_or_access_codes()
    {
        var notebookId = Guid.CreateVersion7();

        using var listShares = await _client.GetAsync($"/api/notebooks/{notebookId}/shares");
        Assert.Equal(HttpStatusCode.Unauthorized, listShares.StatusCode);

        using var issueCode = await _client.PostAsync($"/api/notebooks/{notebookId}/access-code", null);
        Assert.Equal(HttpStatusCode.Unauthorized, issueCode.StatusCode);

        using var listShared = await _client.GetAsync("/api/notebooks/shared");
        Assert.Equal(HttpStatusCode.Unauthorized, listShared.StatusCode);
    }

    [Theory]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Create), "POST", null)]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.List), "GET", null)]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.ListTrash), "GET", "trash")]
    [InlineData(typeof(PublicNotebooksController), nameof(PublicNotebooksController.ListPublic), "GET", "public")]
    [InlineData(typeof(PublicNotebooksController), nameof(PublicNotebooksController.GetPublic), "GET", "public/{userName}/{slug}")]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Get), "GET", "{id:guid}")]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Update), "PUT", "{id:guid}")]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Rename), "PUT", "{id:guid}/slug")]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.ChangeVisibility), "PUT", "{id:guid}/visibility")]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Trash), "POST", "{id:guid}/trash")]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Restore), "POST", "{id:guid}/restore")]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Delete), "DELETE", "{id:guid}")]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.ListShared), "GET", "shared")]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.ListInvitations), "GET", "shared/invitations")]
    [InlineData(
        typeof(NotebookSharesController),
        nameof(NotebookSharesController.AcceptInvitation),
        "POST",
        "{id:guid}/invitations/{invitationId:guid}/accept"
    )]
    [InlineData(typeof(PublicNotebooksController), nameof(PublicNotebooksController.GetByUrl), "GET", "by-url/{userName}/{slug}")]
    [InlineData(
        typeof(NotebookAccessCodesController),
        nameof(NotebookAccessCodesController.VerifyAccessCode),
        "POST",
        "by-url/{userName}/{slug}/access-code"
    )]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.ListShares), "GET", "{id:guid}/shares")]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.Share), "POST", "{id:guid}/shares")]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.RevokeShare), "POST", "{id:guid}/shares/revoke")]
    [InlineData(typeof(NotebookAccessCodesController), nameof(NotebookAccessCodesController.GetAccessCode), "GET", "{id:guid}/access-code")]
    [InlineData(
        typeof(NotebookAccessCodesController),
        nameof(NotebookAccessCodesController.IssueAccessCode),
        "POST",
        "{id:guid}/access-code"
    )]
    [InlineData(
        typeof(NotebookAccessCodesController),
        nameof(NotebookAccessCodesController.DisableAccessCode),
        "DELETE",
        "{id:guid}/access-code"
    )]
    public void Notebook_routes_are_stable(Type controllerType, string action, string method, string? template)
    {
        var attribute = Assert.Single(
            Action(controllerType, action).GetCustomAttributes(typeof(HttpMethodAttribute), inherit: true).Cast<HttpMethodAttribute>()
        );

        Assert.Equal([method], attribute.HttpMethods);
        Assert.Equal(template, attribute.Template);

        var controller = Assert.Single(controllerType.GetCustomAttributes(typeof(RouteAttribute), inherit: true).Cast<RouteAttribute>());
        Assert.Equal("api/notebooks", controller.Template);
    }

    [Theory]
    [InlineData(typeof(PublicNotebooksController), nameof(PublicNotebooksController.ListPublic))]
    [InlineData(typeof(PublicNotebooksController), nameof(PublicNotebooksController.GetPublic))]
    [InlineData(typeof(PublicNotebooksController), nameof(PublicNotebooksController.GetByUrl))]
    [InlineData(typeof(NotebookAccessCodesController), nameof(NotebookAccessCodesController.VerifyAccessCode))]
    public void Anonymous_read_routes_are_open(Type controllerType, string action) =>
        Assert.Single(Action(controllerType, action).GetCustomAttributes(typeof(AllowAnonymousAttribute), inherit: true));

    [Theory]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Create))]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.List))]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.ListTrash))]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Get))]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Update))]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Rename))]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.ChangeVisibility))]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Trash))]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Restore))]
    [InlineData(typeof(NotebooksController), nameof(NotebooksController.Delete))]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.ListShared))]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.ListInvitations))]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.AcceptInvitation))]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.ListShares))]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.Share))]
    [InlineData(typeof(NotebookSharesController), nameof(NotebookSharesController.RevokeShare))]
    [InlineData(typeof(NotebookAccessCodesController), nameof(NotebookAccessCodesController.GetAccessCode))]
    [InlineData(typeof(NotebookAccessCodesController), nameof(NotebookAccessCodesController.IssueAccessCode))]
    [InlineData(typeof(NotebookAccessCodesController), nameof(NotebookAccessCodesController.DisableAccessCode))]
    public void Owner_routes_require_authentication(Type controllerType, string action) =>
        Assert.Empty(Action(controllerType, action).GetCustomAttributes(typeof(AllowAnonymousAttribute), inherit: true));

    private static System.Reflection.MethodInfo Action(Type controllerType, string name) => controllerType.GetMethod(name)!;

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return document.RootElement.GetProperty("code").GetString();
    }
}
