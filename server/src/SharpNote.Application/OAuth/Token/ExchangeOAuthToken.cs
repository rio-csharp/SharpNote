using System.Text.Json.Serialization;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Application.Sessions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.OAuth.Token;

public sealed record OAuthTokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("token_type")] string TokenType,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("scope")] string Scope
);

public sealed record ExchangeOAuthTokenCommand(
    string? GrantType,
    string? Code,
    string? RedirectUri,
    string? ClientId,
    string? CodeVerifier,
    string? RefreshToken,
    string? Resource
) : ICommand<Result<OAuthTokenResponse>>;

public sealed class ExchangeOAuthTokenCommandHandler(
    IOAuthAuthorizationCodeStore codeStore,
    IOAuthGrantStore grantStore,
    ISessionService sessions,
    IOAuthTokenGenerator tokenGenerator,
    IOAuthSettings settings,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<ExchangeOAuthTokenCommand, Result<OAuthTokenResponse>>
{
    public Task<Result<OAuthTokenResponse>> Handle(ExchangeOAuthTokenCommand command, CancellationToken cancellationToken) =>
        command.GrantType switch
        {
            "authorization_code" => HandleAuthorizationCodeAsync(command, cancellationToken),
            "refresh_token" => HandleRefreshTokenAsync(command, cancellationToken),
            _ => Task.FromResult<Result<OAuthTokenResponse>>(
                OAuthErrors.UnsupportedGrantType("Only authorization_code and refresh_token grant types are supported.")
            ),
        };

    private async Task<Result<OAuthTokenResponse>> HandleAuthorizationCodeAsync(
        ExchangeOAuthTokenCommand command,
        CancellationToken cancellationToken
    )
    {
        if (
            string.IsNullOrWhiteSpace(command.Code)
            || string.IsNullOrWhiteSpace(command.RedirectUri)
            || string.IsNullOrWhiteSpace(command.ClientId)
            || string.IsNullOrWhiteSpace(command.CodeVerifier)
        )
        {
            return OAuthErrors.InvalidRequest("code, redirect_uri, client_id, and code_verifier are required.");
        }

        if (!OAuthResourceValidator.TryNormalize(command.Resource, settings, out var normalizedResource))
        {
            return OAuthErrors.InvalidGrant("The requested resource does not match the authorized resource.");
        }

        var codeHash = tokenGenerator.TryComputeOpaqueTokenHash(command.Code.Trim());
        if (codeHash is null)
        {
            return OAuthErrors.InvalidGrant("The authorization code is invalid.");
        }

        var authCode = await codeStore.FindByHashAsync(codeHash, cancellationToken);
        var nowUtc = timeProvider.GetUtcNow();

        if (authCode is null || !authCode.IsActive(nowUtc))
        {
            return OAuthErrors.InvalidGrant("The authorization code is invalid or has expired.");
        }

        if (
            !string.Equals(authCode.ClientId, command.ClientId.Trim(), StringComparison.Ordinal)
            || !string.Equals(authCode.RedirectUri, command.RedirectUri.Trim(), StringComparison.Ordinal)
        )
        {
            return OAuthErrors.InvalidGrant("The authorization code does not match the client or redirect_uri.");
        }

        if (!tokenGenerator.VerifyPkceS256(command.CodeVerifier.Trim(), authCode.CodeChallenge))
        {
            return OAuthErrors.InvalidGrant("PKCE verification failed.");
        }

        if (!string.Equals(normalizedResource, authCode.Resource, StringComparison.OrdinalIgnoreCase))
        {
            return OAuthErrors.InvalidGrant("The requested resource does not match the authorized resource.");
        }

        var policy = new SessionPolicy(SessionType.OAuth, settings.RefreshTokenLifetime, ReuseGrace: null);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var consumed = await codeStore.TryConsumeAsync(authCode.Id, nowUtc, cancellationToken);
        if (!consumed)
        {
            return OAuthErrors.InvalidGrant("The authorization code is invalid or has already been used.");
        }

        await grantStore.AcquireUserClientLockAsync(authCode.UserId, authCode.ClientId, cancellationToken);
        await grantStore.ReplaceActiveGrantsAsync(authCode.UserId, authCode.ClientId, nowUtc, cancellationToken);

        var started = sessions.StartSession(authCode.UserId, policy);
        grantStore.Add(OAuthGrant.Create(started.SessionId, authCode.ClientId, authCode.ClientName, authCode.Scope, authCode.Resource));

        var (accessToken, expiresIn) = tokenGenerator.GenerateAccessToken(
            authCode.UserId,
            authCode.ClientId,
            authCode.Scope,
            authCode.Resource,
            timeProvider.GetUtcNow()
        );

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new OAuthTokenResponse(accessToken, "Bearer", expiresIn, started.RefreshToken.Value, authCode.Scope));
    }

    private async Task<Result<OAuthTokenResponse>> HandleRefreshTokenAsync(
        ExchangeOAuthTokenCommand command,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            return OAuthErrors.InvalidRequest("refresh_token is required.");
        }

        if (!OAuthResourceValidator.TryNormalize(command.Resource, settings, out var normalizedResource))
        {
            return OAuthErrors.InvalidGrant("The requested resource does not match the authorized resource.");
        }

        var policy = new SessionPolicy(SessionType.OAuth, settings.RefreshTokenLifetime, ReuseGrace: null);
        OAuthGrant? grant = null;

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var rotation = await sessions.RotateAsync(command.RefreshToken.Trim(), policy, cancellationToken, async (stored, ct) =>
        {
            grant = await grantStore.FindBySessionIdAsync(stored.SessionId, ct);
            if (grant is null)
            {
                return OAuthErrors.InvalidGrant("The refresh token is invalid.");
            }

            if (
                !string.IsNullOrWhiteSpace(command.ClientId)
                && !string.Equals(grant.ClientId, command.ClientId.Trim(), StringComparison.Ordinal)
            )
            {
                return OAuthErrors.InvalidGrant("The refresh token does not belong to this client.");
            }

            if (!string.Equals(normalizedResource, grant.Resource, StringComparison.OrdinalIgnoreCase))
            {
                return OAuthErrors.InvalidGrant("The requested resource does not match the authorized resource.");
            }

            return Result.Success();
        });

        if (rotation.Status == SessionRotationStatus.ReusedRevoked)
        {
            await transaction.CommitAsync(cancellationToken);
            return OAuthErrors.InvalidGrant("The refresh token has been revoked.");
        }

        if (rotation.Status == SessionRotationStatus.ValidationFailed)
        {
            return rotation.ValidationError!;
        }

        if (
            rotation.Status != SessionRotationStatus.Rotated
            || rotation.UserId is not { } userId
            || rotation.RefreshToken is null
            || grant is null
        )
        {
            return OAuthErrors.InvalidGrant("The refresh token is invalid.");
        }

        var (accessToken, expiresIn) = tokenGenerator.GenerateAccessToken(
            userId,
            grant.ClientId,
            grant.Scope,
            grant.Resource,
            timeProvider.GetUtcNow()
        );

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new OAuthTokenResponse(accessToken, "Bearer", expiresIn, rotation.RefreshToken.Value, grant.Scope));
    }
}
