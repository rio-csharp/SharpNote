using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeUserRepository : IUserRepository
{
    public List<User> Users { get; } = [];

    public bool Saved { get; set; }

    public UserSaveResult SaveResult { get; set; } = UserSaveResult.Success;

    public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken)
        => Task.FromResult(Users.Any(user => user.Email == email));

    public Task<bool> UserNameExistsAsync(string userName, CancellationToken cancellationToken)
        => Task.FromResult(Users.Any(user => user.UserName == userName));

    public void Add(User user) => Users.Add(user);

    public Task<UserSaveResult> SaveChangesAsync(CancellationToken cancellationToken)
    {
        Saved = true;
        return Task.FromResult(SaveResult);
    }
}
