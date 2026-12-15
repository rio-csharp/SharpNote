namespace SharpNote.Application.Auth.Abstractions;

public interface IRefreshTokenPolicy
{
    int LifetimeDays { get; }
}
