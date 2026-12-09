namespace SharpNote.Application.Auth.Register;

public sealed record RegisterRequest(string Email, string UserName, string Password, string DisplayName);
