namespace SharpNote.Domain.Identity;

public enum RefreshTokenRevocationReason
{
    Rotated,
    Logout,
    Compromised,
    Replaced,
    GrantRevoked,
}
