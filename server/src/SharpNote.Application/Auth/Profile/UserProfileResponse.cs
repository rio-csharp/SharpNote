using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Profile;

public sealed record UserProfileResponse(Guid Id, string UserName, string Email, string DisplayName, DateTimeOffset CreatedAtUtc)
{
    public static UserProfileResponse From(User user)
        => new(user.Id, user.UserName, user.Email, user.DisplayName, user.CreatedAtUtc);
}
