using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Domain.Security;

namespace SharpNote.Application.Vault;

public sealed record GetVaultStatusQuery : IRequest<Result<VaultStatusResponse>>;

public sealed record SetupVaultCommand(string Passphrase) : IRequest<Result<VaultStatusResponse>>;

public sealed record UnlockVaultCommand(string Passphrase) : IRequest<Result<VaultStatusResponse>>;

public sealed record LockVaultCommand : IRequest<Result<VaultStatusResponse>>;

public sealed record ResetVaultCommand : IRequest<Result>;

public sealed class GetVaultStatusHandler(
    ICurrentUserService currentUserService,
    IUserVaultRepository vaults,
    IUserVaultSessionStore sessions
) : IRequestHandler<GetVaultStatusQuery, Result<VaultStatusResponse>>
{
    public async Task<Result<VaultStatusResponse>> Handle(GetVaultStatusQuery request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var userId = userResult.Value!.Id;
        var vault = await vaults.FindByUserIdAsync(userId, cancellationToken);
        var isConfigured = vault is not null;
        var isUnlocked = isConfigured && sessions.TryGetKey(userId) is not null;

        return Result.Success(new VaultStatusResponse(isConfigured, isUnlocked));
    }
}

public sealed class SetupVaultHandler(
    ICurrentUserService currentUserService,
    IUserVaultRepository vaults,
    IUserVaultCrypto crypto,
    IUserVaultSessionStore sessions,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : IRequestHandler<SetupVaultCommand, Result<VaultStatusResponse>>
{
    private static readonly TimeSpan DefaultSessionTtl = TimeSpan.FromHours(8);

    public async Task<Result<VaultStatusResponse>> Handle(SetupVaultCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var passphrase = request.Passphrase ?? string.Empty;
        if (passphrase.Length < 8 || passphrase.Length > 256)
        {
            return VaultErrors.WeakPassphrase();
        }

        var userId = userResult.Value!.Id;
        if (await vaults.FindByUserIdAsync(userId, cancellationToken) is not null)
        {
            return VaultErrors.AlreadyConfigured();
        }

        var salt = crypto.GenerateSaltBase64();
        var iterations = crypto.DefaultIterations;
        var key = crypto.DeriveKey(passphrase, salt, iterations);
        var verifier = crypto.CreateVerifier(key, userId);

        vaults.Add(UserVault.Create(userId, salt, iterations, verifier, timeProvider.GetUtcNow()));
        await unitOfWork.SaveChangesAsync(cancellationToken);

        sessions.SetKey(userId, key, DefaultSessionTtl);
        return Result.Success(new VaultStatusResponse(true, true));
    }
}

public sealed class UnlockVaultHandler(
    ICurrentUserService currentUserService,
    IUserVaultRepository vaults,
    IUserVaultCrypto crypto,
    IUserVaultSessionStore sessions
) : IRequestHandler<UnlockVaultCommand, Result<VaultStatusResponse>>
{
    private static readonly TimeSpan DefaultSessionTtl = TimeSpan.FromHours(8);

    public async Task<Result<VaultStatusResponse>> Handle(UnlockVaultCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var userId = userResult.Value!.Id;
        var vault = await vaults.FindByUserIdAsync(userId, cancellationToken);
        if (vault is null)
        {
            return VaultErrors.NotConfigured();
        }

        var key = crypto.DeriveKey(request.Passphrase ?? string.Empty, vault.SaltBase64, vault.Iterations);
        if (!crypto.VerifyKey(key, userId, vault.KeyVerifierCiphertext))
        {
            return VaultErrors.InvalidPassphrase();
        }

        sessions.SetKey(userId, key, DefaultSessionTtl);
        return Result.Success(new VaultStatusResponse(true, true));
    }
}

public sealed class LockVaultHandler(ICurrentUserService currentUserService, IUserVaultRepository vaults, IUserVaultSessionStore sessions)
    : IRequestHandler<LockVaultCommand, Result<VaultStatusResponse>>
{
    public async Task<Result<VaultStatusResponse>> Handle(LockVaultCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var userId = userResult.Value!.Id;
        sessions.Clear(userId);
        var isConfigured = await vaults.FindByUserIdAsync(userId, cancellationToken) is not null;
        return Result.Success(new VaultStatusResponse(isConfigured, false));
    }
}

public sealed class ResetVaultHandler(
    ICurrentUserService currentUserService,
    IUserVaultRepository vaults,
    IUserStorageConfigRepository storageConfigs,
    IUserVaultSessionStore sessions,
    IUnitOfWork unitOfWork
) : IRequestHandler<ResetVaultCommand, Result>
{
    public async Task<Result> Handle(ResetVaultCommand request, CancellationToken cancellationToken)
    {
        var userResult = await currentUserService.RequireAsync(cancellationToken);
        if (userResult.Error is { } userError)
        {
            return userError;
        }

        var userId = userResult.Value!.Id;
        sessions.Clear(userId);

        var vault = await vaults.FindByUserIdAsync(userId, cancellationToken);
        if (vault is not null)
        {
            vaults.Remove(vault);
        }

        var storage = await storageConfigs.FindByUserIdAsync(userId, cancellationToken);
        if (storage is not null)
        {
            storageConfigs.Remove(storage);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
