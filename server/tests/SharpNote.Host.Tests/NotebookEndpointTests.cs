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
    [InlineData(nameof(NotebooksController.Create), "POST", null)]
    [InlineData(nameof(NotebooksController.List), "GET", null)]
    [InlineData(nameof(NotebooksController.ListTrash), "GET", "trash")]
    [InlineData(nameof(NotebooksController.ListPublic), "GET", "public")]
    [InlineData(nameof(NotebooksController.GetPublic), "GET", "public/{userName}/{slug}")]
    [InlineData(nameof(NotebooksController.Get), "GET", "{id:guid}")]
    [InlineData(nameof(NotebooksController.Update), "PUT", "{id:guid}")]
    [InlineData(nameof(NotebooksController.Rename), "PUT", "{id:guid}/slug")]
    [InlineData(nameof(NotebooksController.ChangeVisibility), "PUT", "{id:guid}/visibility")]
    [InlineData(nameof(NotebooksController.Trash), "POST", "{id:guid}/trash")]
    [InlineData(nameof(NotebooksController.Restore), "POST", "{id:guid}/restore")]
    [InlineData(nameof(NotebooksController.Delete), "DELETE", "{id:guid}")]
    [InlineData(nameof(NotebooksController.ListShared), "GET", "shared")]
    [InlineData(nameof(NotebooksController.ListInvitations), "GET", "shared/invitations")]
    [InlineData(nameof(NotebooksController.AcceptInvitation), "POST", "{id:guid}/invitations/{invitationId:guid}/accept")]
    [InlineData(nameof(NotebooksController.GetByUrl), "GET", "by-url/{userName}/{slug}")]
    [InlineData(nameof(NotebooksController.VerifyAccessCode), "POST", "by-url/{userName}/{slug}/access-code")]
    [InlineData(nameof(NotebooksController.ListShares), "GET", "{id:guid}/shares")]
    [InlineData(nameof(NotebooksController.Share), "POST", "{id:guid}/shares")]
    [InlineData(nameof(NotebooksController.RevokeShare), "POST", "{id:guid}/shares/revoke")]
    [InlineData(nameof(NotebooksController.GetAccessCode), "GET", "{id:guid}/access-code")]
    [InlineData(nameof(NotebooksController.IssueAccessCode), "POST", "{id:guid}/access-code")]
    [InlineData(nameof(NotebooksController.DisableAccessCode), "DELETE", "{id:guid}/access-code")]
    public void Notebook_routes_are_stable(string action, string method, string? template)
    {
        var attribute = Assert.Single(
            Action(action).GetCustomAttributes(typeof(HttpMethodAttribute), inherit: true).Cast<HttpMethodAttribute>()
        );

        Assert.Equal([method], attribute.HttpMethods);
        Assert.Equal(template, attribute.Template);

        var controller = Assert.Single(
            typeof(NotebooksController).GetCustomAttributes(typeof(RouteAttribute), inherit: true).Cast<RouteAttribute>()
        );
        Assert.Equal("api/notebooks", controller.Template);
    }

    [Theory]
    [InlineData(nameof(NotebooksController.ListPublic))]
    [InlineData(nameof(NotebooksController.GetPublic))]
    [InlineData(nameof(NotebooksController.GetByUrl))]
    [InlineData(nameof(NotebooksController.VerifyAccessCode))]
    public void Anonymous_read_routes_are_open(string action) =>
        Assert.Single(Action(action).GetCustomAttributes(typeof(AllowAnonymousAttribute), inherit: true));

    [Theory]
    [InlineData(nameof(NotebooksController.Create))]
    [InlineData(nameof(NotebooksController.List))]
    [InlineData(nameof(NotebooksController.ListTrash))]
    [InlineData(nameof(NotebooksController.Get))]
    [InlineData(nameof(NotebooksController.Update))]
    [InlineData(nameof(NotebooksController.Rename))]
    [InlineData(nameof(NotebooksController.ChangeVisibility))]
    [InlineData(nameof(NotebooksController.Trash))]
    [InlineData(nameof(NotebooksController.Restore))]
    [InlineData(nameof(NotebooksController.Delete))]
    [InlineData(nameof(NotebooksController.ListShared))]
    [InlineData(nameof(NotebooksController.ListInvitations))]
    [InlineData(nameof(NotebooksController.AcceptInvitation))]
    [InlineData(nameof(NotebooksController.ListShares))]
    [InlineData(nameof(NotebooksController.Share))]
    [InlineData(nameof(NotebooksController.RevokeShare))]
    [InlineData(nameof(NotebooksController.GetAccessCode))]
    [InlineData(nameof(NotebooksController.IssueAccessCode))]
    [InlineData(nameof(NotebooksController.DisableAccessCode))]
    public void Owner_routes_require_authentication(string action) =>
        Assert.Empty(Action(action).GetCustomAttributes(typeof(AllowAnonymousAttribute), inherit: true));

    private static System.Reflection.MethodInfo Action(string name) => typeof(NotebooksController).GetMethod(name)!;

    private static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        return document.RootElement.GetProperty("code").GetString();
    }
}
