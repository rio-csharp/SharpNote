using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeUserRepository : IUserRepository
{
    private readonly List<User> _pending = [];

    public List<User> Users { get; } = [];

    public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Any(user => user.Email == email));

    public Task<bool> UserNameExistsAsync(string userName, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Any(user => user.UserName == userName));

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Users.FirstOrDefault(user => user.Id == id));

    public Task<User?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken) => FindByIdAsync(id, cancellationToken);

    public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(Users.FirstOrDefault(user => user.Email == email));

    public Task<User?> FindByUserNameAsync(string userName, CancellationToken cancellationToken) =>
        Task.FromResult(Users.FirstOrDefault(user => user.UserName == userName));

    public void Add(User user) => _pending.Add(user);

    public void UpdatePasswordHash(User user) { }

    public void Seed(User user) => Users.Add(user);

    public void Commit()
    {
        Users.AddRange(_pending);
        _pending.Clear();
    }
}
