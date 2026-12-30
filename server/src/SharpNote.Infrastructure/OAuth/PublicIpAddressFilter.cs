using System.Net;
using System.Net.Sockets;

namespace SharpNote.Infrastructure.OAuth;

internal static class PublicIpAddressFilter
{
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return false;
        }

        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => !IsPrivateOrReservedIpv4(address),
            AddressFamily.InterNetworkV6 => !IsPrivateOrReservedIpv6(address),
            _ => false,
        };
    }

    public static async Task<IPAddress[]> ResolveVerifiedPublicAddressesAsync(string host, CancellationToken cancellationToken)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        if (IPAddress.TryParse(host, out var directIp))
        {
            return IsPublic(directIp) ? [directIp] : [];
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
        }
        catch (SocketException)
        {
            return [];
        }

        return addresses.Length > 0 && addresses.All(IsPublic) ? addresses : [];
    }

    private static bool IsPrivateOrReservedIpv4(IPAddress address)
    {
        var octets = address.GetAddressBytes();
        return IsUnspecifiedOrLoopbackIpv4(octets)
            || IsRfc1918PrivateIpv4(octets)
            || IsLinkLocalIpv4(octets)
            || IsCarrierGradeNatIpv4(octets);
    }

    private static bool IsUnspecifiedOrLoopbackIpv4(byte[] octets) => octets[0] is 0 or 127;

    private static bool IsRfc1918PrivateIpv4(byte[] octets) =>
        octets[0] == 10 || (octets[0] == 172 && octets[1] is >= 16 and <= 31) || (octets[0] == 192 && octets[1] == 168);

    private static bool IsLinkLocalIpv4(byte[] octets) => octets[0] == 169 && octets[1] == 254;

    private static bool IsCarrierGradeNatIpv4(byte[] octets) => octets[0] == 100 && octets[1] is >= 64 and <= 127;

    private static bool IsPrivateOrReservedIpv6(IPAddress address) =>
        address.IsIPv6LinkLocal
        || address.IsIPv6SiteLocal
        || address.IsIPv6Multicast
        || address.Equals(IPAddress.IPv6None)
        || IsUniqueLocalIpv6(address);

    private static bool IsUniqueLocalIpv6(IPAddress address) => (address.GetAddressBytes()[0] & 0xFE) == 0xFC;
}
