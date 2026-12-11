using System.Text.Json;
using System.Text.Json.Serialization;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.OAuth.RegisterClient;

public sealed record RegisterOAuthClientRequest(
    [property: JsonPropertyName("client_name")] string? ClientName,
    [property: JsonPropertyName("redirect_uris")] IReadOnlyList<string>? RedirectUris,
    [property: JsonPropertyName("grant_types")] IReadOnlyList<string>? GrantTypes = null,
    [property: JsonPropertyName("response_types")] IReadOnlyList<string>? ResponseTypes = null,
    [property: JsonPropertyName("token_endpoint_auth_method")] string? TokenEndpointAuthMethod = null
);

public sealed record RegisterOAuthClientResponse(
    [property: JsonPropertyName("client_id")] string ClientId,
    [property: JsonPropertyName("client_name")] string ClientName,
    [property: JsonPropertyName("redirect_uris")] IReadOnlyList<string> RedirectUris,
    [property: JsonPropertyName("grant_types")] IReadOnlyList<string> GrantTypes,
    [property: JsonPropertyName("response_types")] IReadOnlyList<string> ResponseTypes,
    [property: JsonPropertyName("token_endpoint_auth_method")] string TokenEndpointAuthMethod,
    [property: JsonPropertyName("client_id_issued_at")] long ClientIdIssuedAt
);

public sealed record RegisterOAuthClientCommand(RegisterOAuthClientRequest Request) : ICommand<Result<RegisterOAuthClientResponse>>;

public sealed class RegisterOAuthClientCommandHandler(
    IOAuthClientStore clients,
    IOAuthTokenGenerator tokenGenerator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<RegisterOAuthClientCommand, Result<RegisterOAuthClientResponse>>
{
    private static readonly string[] DefaultGrantTypes = ["authorization_code", "refresh_token"];
    private static readonly string[] DefaultResponseTypes = ["code"];

    public async Task<Result<RegisterOAuthClientResponse>> Handle(RegisterOAuthClientCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;

        if (request.RedirectUris is null || request.RedirectUris.Count == 0 || request.RedirectUris.Count > OAuthClient.MaxRedirectUris)
        {
            return OAuthErrors.InvalidRequest($"Between 1 and {OAuthClient.MaxRedirectUris} redirect URIs are required.");
        }

        var normalizedUris = new List<string>(request.RedirectUris.Count);
        foreach (var rawUri in request.RedirectUris)
        {
            if (!OAuthRedirectUriValidator.IsValid(rawUri))
            {
                return OAuthErrors.InvalidRequest("All redirect URIs must be valid HTTPS or loopback HTTP URIs without fragments.");
            }

            var trimmed = rawUri.Trim();
            if (!normalizedUris.Contains(trimmed, StringComparer.Ordinal))
            {
                normalizedUris.Add(trimmed);
            }
        }

        if (
            !string.IsNullOrWhiteSpace(request.TokenEndpointAuthMethod)
            && !string.Equals(request.TokenEndpointAuthMethod, "none", StringComparison.Ordinal)
        )
        {
            return OAuthErrors.InvalidRequest("Only public PKCE clients ('token_endpoint_auth_method': 'none') are supported.");
        }

        var clientName = string.IsNullOrWhiteSpace(request.ClientName) ? "MCP Client" : request.ClientName.Trim();
        if (clientName.Contains('\0') || clientName.Length > OAuthClient.MaxClientNameLength)
        {
            return OAuthErrors.InvalidRequest($"Client name must be at most {OAuthClient.MaxClientNameLength} characters.");
        }

        var nowUtc = timeProvider.GetUtcNow();
        var clientId = tokenGenerator.GenerateClientId();
        var entity = OAuthClient.Create(clientId, clientName, JsonSerializer.Serialize(normalizedUris), nowUtc);

        clients.Add(entity);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Success(
            new RegisterOAuthClientResponse(
                clientId,
                clientName,
                normalizedUris,
                DefaultGrantTypes,
                DefaultResponseTypes,
                "none",
                nowUtc.ToUnixTimeSeconds()
            )
        );
    }
}
