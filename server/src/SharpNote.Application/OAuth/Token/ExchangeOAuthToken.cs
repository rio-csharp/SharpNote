using System.Text.Json.Serialization;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth.Abstractions;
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
    IOAuthRefreshTokenStore refreshTokenStore,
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

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        var consumed = await codeStore.TryConsumeAsync(authCode.Id, nowUtc, cancellationToken);
        if (!consumed)
        {
            return OAuthErrors.InvalidGrant("The authorization code is invalid or has already been used.");
        }

        var (refreshPlaintext, refreshHash) = tokenGenerator.GenerateOpaqueToken();
        var refreshToken = OAuthRefreshToken.Create(
            authCode.ClientId,
            authCode.ClientName,
            authCode.UserId,
            refreshHash,
            authCode.Scope,
            authCode.Resource,
            nowUtc,
            nowUtc + settings.RefreshTokenLifetime
        );
        refreshTokenStore.Add(refreshToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var (accessToken, expiresIn) = tokenGenerator.GenerateAccessToken(
            authCode.UserId,
            authCode.ClientId,
            authCode.Scope,
            authCode.Resource,
            nowUtc
        );

        return Result.Success(new OAuthTokenResponse(accessToken, "Bearer", expiresIn, refreshPlaintext, authCode.Scope));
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

        var tokenHash = tokenGenerator.TryComputeOpaqueTokenHash(command.RefreshToken.Trim());
        if (tokenHash is null)
        {
            return OAuthErrors.InvalidGrant("The refresh token is invalid.");
        }

        var existing = await refreshTokenStore.FindByHashAsync(tokenHash, cancellationToken);
        if (existing is null)
        {
            return OAuthErrors.InvalidGrant("The refresh token is invalid.");
        }

        if (
            !string.IsNullOrWhiteSpace(command.ClientId)
            && !string.Equals(existing.ClientId, command.ClientId.Trim(), StringComparison.Ordinal)
        )
        {
            return OAuthErrors.InvalidGrant("The refresh token does not belong to this client.");
        }

        if (!string.Equals(normalizedResource, existing.Resource, StringComparison.OrdinalIgnoreCase))
        {
            return OAuthErrors.InvalidGrant("The requested resource does not match the authorized resource.");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await refreshTokenStore.AcquireFamilyLockAsync(existing.FamilyId, cancellationToken);

        var nowUtc = timeProvider.GetUtcNow();
        var revoked = await refreshTokenStore.TryRevokeActiveAsync(existing.Id, nowUtc, cancellationToken);
        if (!revoked)
        {
            var latest = await refreshTokenStore.FindByHashAsync(tokenHash, cancellationToken);
            if (latest?.RevokedAtUtc is not null)
            {
                await refreshTokenStore.RevokeFamilyAsync(existing.FamilyId, nowUtc, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return OAuthErrors.InvalidGrant("The refresh token has been revoked.");
            }

            return OAuthErrors.InvalidGrant("The refresh token has expired.");
        }

        var (nextPlaintext, nextHash) = tokenGenerator.GenerateOpaqueToken();
        var nextToken = OAuthRefreshToken.CreateInFamily(
            existing.FamilyId,
            existing.ClientId,
            existing.ClientName,
            existing.UserId,
            nextHash,
            existing.Scope,
            existing.Resource,
            nowUtc,
            nowUtc + settings.RefreshTokenLifetime
        );
        refreshTokenStore.Add(nextToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var (accessToken, expiresIn) = tokenGenerator.GenerateAccessToken(
            existing.UserId,
            existing.ClientId,
            existing.Scope,
            existing.Resource,
            nowUtc
        );

        return Result.Success(new OAuthTokenResponse(accessToken, "Bearer", expiresIn, nextPlaintext, existing.Scope));
    }
}
