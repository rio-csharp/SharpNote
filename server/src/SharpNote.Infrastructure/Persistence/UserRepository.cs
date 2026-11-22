using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Infrastructure.Persistence.Configurations;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class UserRepository(SharpNoteDbContext dbContext, IUnitOfWork unitOfWork) : IUserRepository
{
    public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken)
        => dbContext.Users.AnyAsync(user => user.Email == email, cancellationToken);

    public Task<bool> UserNameExistsAsync(string userName, CancellationToken cancellationToken)
        => dbContext.Users.AnyAsync(user => user.UserName == userName, cancellationToken);

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken)
        => dbContext.Users.FirstOrDefaultAsync(user => user.Id == id, cancellationToken);

    public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken)
        => dbContext.Users.FirstOrDefaultAsync(user => user.Email == email, cancellationToken);

    public Task<User?> FindByUserNameAsync(string userName, CancellationToken cancellationToken)
        => dbContext.Users.FirstOrDefaultAsync(user => user.UserName == userName, cancellationToken);

    public void Add(User user) => dbContext.Users.Add(user);

    public async Task<UserSaveResult> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return UserSaveResult.Success;
        }
        catch (DbUpdateException exception)
        {
            if (exception.InnerException is SqlException sqlException && IsDuplicateKey(sqlException))
            {
                if (sqlException.Message.Contains(UserIndexNames.Email, StringComparison.OrdinalIgnoreCase))
                {
                    return UserSaveResult.EmailConflict;
                }

                if (sqlException.Message.Contains(UserIndexNames.UserName, StringComparison.OrdinalIgnoreCase))
                {
                    return UserSaveResult.UserNameConflict;
                }
            }

            throw;
        }
    }

    private static bool IsDuplicateKey(SqlException exception)
        => exception.Number is 2601 or 2627;
}
