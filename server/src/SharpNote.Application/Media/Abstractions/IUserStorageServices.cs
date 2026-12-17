using SharpNote.Domain.Media;

namespace SharpNote.Application.Media.Abstractions;

public interface IUserStorageConfigRepository
{
    Task<UserStorageConfig?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken);

    void Add(UserStorageConfig config);

    void Remove(UserStorageConfig config);
}

public interface IStorageSecretProtector
{
    string Protect(Guid userId, string secretAccessKey);

    string Unprotect(Guid userId, string protectedValue);
}

public interface IS3Presigner
{
    string PresignPut(UserStorageConfig config, string secretAccessKey, string objectKey, string contentType, int expiresSeconds);

    string PresignGet(UserStorageConfig config, string secretAccessKey, string objectKey, int expiresSeconds);
}
