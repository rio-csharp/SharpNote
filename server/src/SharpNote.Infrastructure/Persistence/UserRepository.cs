using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class UserRepository(SharpNoteDbContext dbContext) : IUserRepository
{
    public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken)
        => dbContext.Users.AnyAsync(user => user.Email == email, cancellationToken);

    public Task<bool> UserNameExistsAsync(string userName, CancellationToken cancellationToken)
        => dbContext.Users.AnyAsync(user => user.UserName == userName, cancellationToken);

    public void Add(User user) => dbContext.Users.Add(user);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}
