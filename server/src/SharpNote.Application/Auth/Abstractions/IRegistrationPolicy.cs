namespace SharpNote.Application.Auth.Abstractions;

public interface IRegistrationPolicy
{
    bool AllowsNewUsers { get; }
}
