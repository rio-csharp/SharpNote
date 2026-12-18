using System.Security.Cryptography;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Vault;

namespace SharpNote.Application.Media.Shared;

public interface IUserStorageSecretService
{
    Task<Result<string>> ProtectForUserAsync(Guid userId, string plaintextSecret, CancellationToken cancellationToken);

    Result<string> UnprotectForUser(Guid userId, string encryptedSecret, bool returnForbiddenWhenLocked = false);
}

internal sealed class UserStorageSecretService(
    IUserVaultRepository vaults,
    IUserVaultSessionStore vaultSessions,
    IUserVaultCrypto vaultCrypto,
    IStorageSecretProtector legacyProtector
) : IUserStorageSecretService
{
    public async Task<Result<string>> ProtectForUserAsync(Guid userId, string plaintextSecret, CancellationToken cancellationToken)
    {
        if (await vaults.FindByUserIdAsync(userId, cancellationToken) is null)
        {
            return VaultErrors.NotConfigured();
        }

        var vaultKey = vaultSessions.TryGetKey(userId);
        if (vaultKey is null)
        {
            return VaultErrors.Locked();
        }

        return Result.Success(vaultCrypto.Encrypt(vaultKey, userId, "s3", plaintextSecret));
    }

    public Result<string> UnprotectForUser(Guid userId, string encryptedSecret, bool returnForbiddenWhenLocked = false)
    {
        try
        {
            if (encryptedSecret.StartsWith("v2:", StringComparison.Ordinal))
            {
                var vaultKey = vaultSessions.TryGetKey(userId);
                if (vaultKey is null)
                {
                    return returnForbiddenWhenLocked ? MediaErrors.Forbidden() : VaultErrors.Locked();
                }

                return Result.Success(vaultCrypto.Decrypt(vaultKey, userId, "s3", encryptedSecret));
            }

            return Result.Success(legacyProtector.Unprotect(userId, encryptedSecret));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return returnForbiddenWhenLocked
                ? MediaErrors.Forbidden()
                : Error.Validation("storage.secret_unreadable", "Stored object storage credentials could not be decrypted.");
        }
    }
}
