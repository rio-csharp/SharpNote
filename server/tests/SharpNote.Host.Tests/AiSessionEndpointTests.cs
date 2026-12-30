using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Ai.Abstractions;
using SharpNote.Domain.Ai;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Host.Tests;

public sealed class AiSessionEndpointTests(NotebookSharingDatabase database) : IClassFixture<NotebookSharingDatabase>
{
    [Fact]
    public async Task Rename_and_delete_ai_session_work_on_postgres_and_null_out_continuation_fk()
    {
        database.SkipIfUnavailable();
        using var factory = database.NewHost(registrationEnabled: true);
        using var client = factory.CreateClient();

        var userName = $"ai_{Guid.CreateVersion7().ToString("N")[..12]}";
        using var reg = await client.PostAsync(
            "/api/auth/register",
            Json($$"""{"email":"{{userName}}@example.com","userName":"{{userName}}","password":"Passw0rd!","displayName":"AI User"}""")
        );
        Assert.Equal(HttpStatusCode.OK, reg.StatusCode);
        using var regDoc = await ReadAsync(reg);
        var token = regDoc.RootElement.GetProperty("accessToken").GetString()!;
        var userId = regDoc.RootElement.GetProperty("user").GetProperty("id").GetGuid();

        using var nbReq = new HttpRequestMessage(HttpMethod.Post, "/api/notebooks")
        {
            Content = Json("""{"title":"AI Notes","description":null,"slug":"ai-notes"}"""),
        };
        nbReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var nbRes = await client.SendAsync(nbReq);
        Assert.Equal(HttpStatusCode.Created, nbRes.StatusCode);
        using var nbDoc = await ReadAsync(nbRes);
        var notebookId = nbDoc.RootElement.GetProperty("id").GetGuid();

        var now = DateTimeOffset.UtcNow;
        var oldSession = AiSession.Create(userId, notebookId, "Original", now);
        oldSession.MarkCompacted(now);
        var continuation = AiSession.Create(userId, notebookId, "Continuation", now.AddSeconds(1), oldSession.Id);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SharpNoteDbContext>();
            db.AiSessions.AddRange(oldSession, continuation);
            await db.SaveChangesAsync();
        }

        using (
            var badRenameReq = new HttpRequestMessage(HttpMethod.Put, $"/api/ai/sessions/{oldSession.Id}/title")
            {
                Content = Json("""{"title":"   "}"""),
            }
        )
        {
            badRenameReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var badRenameRes = await client.SendAsync(badRenameReq);
            Assert.Equal(HttpStatusCode.BadRequest, badRenameRes.StatusCode);
        }

        using (
            var missingRenameReq = new HttpRequestMessage(HttpMethod.Put, $"/api/ai/sessions/{Guid.CreateVersion7()}/title")
            {
                Content = Json("""{"title":"Valid"}"""),
            }
        )
        {
            missingRenameReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var missingRenameRes = await client.SendAsync(missingRenameReq);
            Assert.Equal(HttpStatusCode.NotFound, missingRenameRes.StatusCode);
        }

        using (
            var renameReq = new HttpRequestMessage(HttpMethod.Put, $"/api/ai/sessions/{oldSession.Id}/title")
            {
                Content = Json("""{"title":"  Updated title  "}"""),
            }
        )
        {
            renameReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var renameRes = await client.SendAsync(renameReq);
            Assert.Equal(HttpStatusCode.OK, renameRes.StatusCode);
            using var renameDoc = await ReadAsync(renameRes);
            Assert.Equal("Updated title", renameDoc.RootElement.GetProperty("title").GetString());
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IAiSessionRepository>();
            Assert.True(await repo.TryLockForRequestAsync(userId, continuation.Id, default));
            using var busyReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/ai/sessions/{oldSession.Id}");
            busyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var busyRes = await client.SendAsync(busyReq);
            Assert.Equal(HttpStatusCode.Conflict, busyRes.StatusCode);
            using var problem = await ReadAsync(busyRes);
            Assert.Equal("ai_session_busy", problem.RootElement.GetProperty("code").GetString());
        }

        using (var deleteReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/ai/sessions/{oldSession.Id}"))
        {
            deleteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var deleteRes = await client.SendAsync(deleteReq);
            Assert.Equal(HttpStatusCode.NoContent, deleteRes.StatusCode);
        }

        using (var getDeletedReq = new HttpRequestMessage(HttpMethod.Get, $"/api/ai/sessions/{oldSession.Id}"))
        {
            getDeletedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var getDeletedRes = await client.SendAsync(getDeletedReq);
            Assert.Equal(HttpStatusCode.NotFound, getDeletedRes.StatusCode);
        }

        using (var getContinuationReq = new HttpRequestMessage(HttpMethod.Get, $"/api/ai/sessions/{continuation.Id}"))
        {
            getContinuationReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var getContinuationRes = await client.SendAsync(getContinuationReq);
            Assert.Equal(HttpStatusCode.OK, getContinuationRes.StatusCode);
            using var contDoc = await ReadAsync(getContinuationRes);
            Assert.Equal(JsonValueKind.Null, contDoc.RootElement.GetProperty("compactedFromSessionId").ValueKind);
        }
    }

    private static StringContent Json(string payload) => new(payload, Encoding.UTF8, "application/json");

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
