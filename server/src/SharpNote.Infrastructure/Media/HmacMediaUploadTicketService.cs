using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SharpNote.Application.Media;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Domain.Media;

namespace SharpNote.Infrastructure.Media;

internal sealed class HmacMediaUploadTicketService : IMediaUploadTicketService
{
    private const string TicketVersion = "v1";

    private readonly byte[] _key;
    private readonly TimeProvider _timeProvider;

    public HmacMediaUploadTicketService(IOptions<MediaUploadTicketOptions> options, TimeProvider timeProvider)
    {
        if (!MediaUploadTicketOptions.TryReadKey(options.Value.Key, out _key))
        {
            throw new InvalidOperationException(
                $"'{MediaUploadTicketOptions.SectionName}:Key' must be a base64-encoded {MediaUploadTicketOptions.KeyLength}-byte key."
            );
        }

        _timeProvider = timeProvider;
    }

    public IssuedMediaUploadTicket CreateTicket(Guid userId, MediaKind? kind, Guid notebookId, TimeSpan lifetime)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(userId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(notebookId, Guid.Empty);

        var ticketId = Guid.CreateVersion7();
        var expiresAtUtc = _timeProvider.GetUtcNow().Add(lifetime);
        var expUnix = expiresAtUtc.ToUnixTimeSeconds();
        var kindText = kind is { } k ? MediaFileRules.FormatKind(k) : string.Empty;

        var rawPayload =
            $"{TicketVersion}|{ticketId:N}|{userId:N}|{kindText}|{notebookId:N}|{expUnix.ToString(CultureInfo.InvariantCulture)}";
        var encodedPayload = Base64Url.EncodeToString(Encoding.UTF8.GetBytes(rawPayload));
        var signature = ComputeSignature(encodedPayload);
        return new IssuedMediaUploadTicket($"{encodedPayload}.{signature}", DateTimeOffset.FromUnixTimeSeconds(expUnix));
    }

    public bool TryValidate(string? ticket, out MediaUploadTicketPayload? payload)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(ticket))
        {
            return false;
        }

        var trimmed = ticket.Trim();
        var dotIndex = trimmed.IndexOf('.');
        if (dotIndex <= 0 || dotIndex != trimmed.LastIndexOf('.') || dotIndex == trimmed.Length - 1)
        {
            return false;
        }

        var encodedPayload = trimmed[..dotIndex];
        var providedSignature = trimmed[(dotIndex + 1)..];
        var expectedSignature = ComputeSignature(encodedPayload);

        if (
            !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expectedSignature), Encoding.ASCII.GetBytes(providedSignature))
        )
        {
            return false;
        }

        byte[] decodedBytes;
        try
        {
            decodedBytes = Base64Url.DecodeFromChars(encodedPayload);
        }
        catch (FormatException)
        {
            return false;
        }

        var parts = Encoding.UTF8.GetString(decodedBytes).Split('|');
        if (parts.Length != 6 || !string.Equals(parts[0], TicketVersion, StringComparison.Ordinal))
        {
            return false;
        }

        if (!Guid.TryParseExact(parts[1], "N", out var ticketId) || !Guid.TryParseExact(parts[2], "N", out var userId))
        {
            return false;
        }

        if (!MediaFileRules.TryParseKind(parts[3], out var kind))
        {
            return false;
        }

        if (!Guid.TryParseExact(parts[4], "N", out var notebookId) || notebookId == Guid.Empty)
        {
            return false;
        }

        if (!long.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out var expUnix))
        {
            return false;
        }

        var now = _timeProvider.GetUtcNow();
        if (now.ToUnixTimeSeconds() > expUnix)
        {
            return false;
        }

        payload = new MediaUploadTicketPayload(ticketId, userId, kind, notebookId, DateTimeOffset.FromUnixTimeSeconds(expUnix));
        return true;
    }

    private string ComputeSignature(string encodedPayload)
    {
        var payloadBytes = Encoding.ASCII.GetBytes($"media-upload:{encodedPayload}");
        using var hmac = new HMACSHA256(_key);
        return Convert.ToHexStringLower(hmac.ComputeHash(payloadBytes));
    }
}
