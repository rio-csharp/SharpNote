using System.Text.Json;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Blocks.Markdown;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Media.Shared;
using SharpNote.Application.Media.UserStorage;
using SharpNote.Domain.Blocks;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Media;

namespace SharpNote.Application.Tests.Media;

public sealed class UserStorageAndAudioTests
{
    [Fact]
    public async Task Upsert_storage_config_rejects_oversized_fields_and_endpoint_paths()
    {
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", DateTimeOffset.UtcNow);
        var handler = new UpsertUserStorageConfigHandler(
            new FakeCurrentUserService(user),
            new InMemoryUserStorageConfigRepository(),
            new FakeUserStorageSecretService(),
            new FakeUnitOfWork(),
            TimeProvider.System
        );

        var withPath = await handler.Handle(
            new UpsertUserStorageConfigCommand(true, "https://r2.example.com/subpath", "auto", "bucket", "ak", "sk", null, true),
            default
        );
        Assert.False(withPath.IsSuccess);
        Assert.Equal("storage.invalid_endpoint", withPath.Error!.Code);

        var longRegion = await handler.Handle(
            new UpsertUserStorageConfigCommand(true, "https://r2.example.com", new string('a', 65), "bucket", "ak", "sk", null, true),
            default
        );
        Assert.False(longRegion.IsSuccess);
        Assert.Equal("storage.invalid_region", longRegion.Error!.Code);

        var longPublicUrl = await handler.Handle(
            new UpsertUserStorageConfigCommand(
                true,
                "https://r2.example.com",
                "auto",
                "bucket",
                "ak",
                "sk",
                "https://cdn.example.com/" + new string('x', 500),
                true
            ),
            default
        );
        Assert.False(longPublicUrl.IsSuccess);
        Assert.Equal("storage.invalid_public_base_url", longPublicUrl.Error!.Code);
    }

    [Fact]
    public void Audio_block_and_pronunciation_marks_serialize_and_export_to_markdown()
    {
        var pageId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        using var audioDoc = JsonDocument.Parse(
            """{"url":"/api/media/11111111-1111-1111-1111-111111111111","title":"Lesson 1","subtitleUrl":"/api/media/22222222-2222-2222-2222-222222222222"}"""
        );
        Assert.True(BlockPayloadSerializer.TryNormalize(BlockTypes.Audio, audioDoc.RootElement, out var audioNorm, out _));

        using var paraDoc = JsonDocument.Parse(
            """{"spans":[{"text":"ephemeral","marks":[{"kind":"pronunciation"}]},{"text":" ","marks":[]},{"text":"🔊","marks":[{"kind":"audioButton","href":"/api/media/33333333-3333-3333-3333-333333333333"}]}]}"""
        );
        Assert.True(BlockPayloadSerializer.TryNormalize(BlockTypes.Paragraph, paraDoc.RootElement, out var paraNorm, out _));

        var blocks = new[]
        {
            Block.Create(pageId, null, BlockTypes.Audio, audioNorm!.ContentJson, audioNorm.PlainText, "a0", now),
            Block.Create(pageId, null, BlockTypes.Paragraph, paraNorm!.ContentJson, paraNorm.PlainText, "a1", now),
        };

        var markdown = MarkdownBlockExporter.Export(blocks);
        Assert.Contains("[Lesson 1](/api/media/11111111-1111-1111-1111-111111111111)", markdown);
        Assert.Contains("ephemeral [🔊](/api/media/33333333-3333-3333-3333-333333333333)", markdown);
    }

    private sealed class FakeCurrentUserService(User user) : ICurrentUserService
    {
        public Task<Result<User>> RequireAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Success(user));

        public Task<Result<User?>> ResolveOptionalAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success<User?>(user));
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void DiscardChanges() { }

        public Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeUserStorageSecretService : IUserStorageSecretService
    {
        public Task<Result<string>> ProtectForUserAsync(Guid userId, string plaintextSecret, CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success($"v2:{plaintextSecret}"));

        public Result<string> UnprotectForUser(Guid userId, string encryptedSecret, bool returnForbiddenWhenLocked = false) =>
            Result.Success(encryptedSecret.Replace("v2:", string.Empty));
    }

    private sealed class InMemoryUserStorageConfigRepository : IUserStorageConfigRepository
    {
        private readonly Dictionary<Guid, UserStorageConfig> _configs = [];

        public Task<UserStorageConfig?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(_configs.GetValueOrDefault(userId));

        public void Add(UserStorageConfig config) => _configs[config.UserId] = config;

        public void Remove(UserStorageConfig config) => _configs.Remove(config.UserId);
    }
}
