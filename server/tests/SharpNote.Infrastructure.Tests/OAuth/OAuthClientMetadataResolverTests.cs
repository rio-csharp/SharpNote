using System.Net;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Infrastructure.OAuth;

namespace SharpNote.Infrastructure.Tests.OAuth;

public sealed class OAuthClientMetadataResolverTests
{
    [Fact]
    public void IsCimdUrl_AcceptsHttpsWithNonRootPathAndRejectsInsecureOrRootUrls()
    {
        Assert.True(OAuthClientMetadataResolver.IsCimdUrl("https://clients.example.com/gemini/client.json", out _));
        Assert.False(OAuthClientMetadataResolver.IsCimdUrl("http://clients.example.com/client.json", out _));
        Assert.False(OAuthClientMetadataResolver.IsCimdUrl("https://clients.example.com/", out _));
        Assert.False(OAuthClientMetadataResolver.IsCimdUrl("https://clients.example.com/client.json#frag", out _));
        Assert.False(OAuthClientMetadataResolver.IsCimdUrl("sn_client_abc123", out _));
    }

    [Fact]
    public void IsPublicIp_RejectsLoopbackPrivateAndLinkLocalAddresses()
    {
        Assert.False(OAuthClientMetadataResolver.IsPublicIp(IPAddress.Loopback));
        Assert.False(OAuthClientMetadataResolver.IsPublicIp(IPAddress.IPv6Loopback));
        Assert.False(OAuthClientMetadataResolver.IsPublicIp(IPAddress.Parse("10.0.0.1")));
        Assert.False(OAuthClientMetadataResolver.IsPublicIp(IPAddress.Parse("172.16.0.1")));
        Assert.False(OAuthClientMetadataResolver.IsPublicIp(IPAddress.Parse("192.168.1.1")));
        Assert.False(OAuthClientMetadataResolver.IsPublicIp(IPAddress.Parse("169.254.169.254")));
        Assert.True(OAuthClientMetadataResolver.IsPublicIp(IPAddress.Parse("8.8.8.8")));
    }

    [Fact]
    public async Task ResolveAsync_RejectsLocalhostCimdUrlBeforeFetching()
    {
        var fetcher = new CountingFetcher();
        var resolver = new OAuthClientMetadataResolver(new EmptyClientStore(), fetcher);

        var result = await resolver.ResolveAsync("https://localhost/client.json", CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(0, fetcher.Calls);
    }

    private sealed class CountingFetcher : ICimdDocumentFetcher
    {
        public int Calls { get; private set; }

        public Task<string?> FetchJsonAsync(Uri uri, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<string?>(null);
        }
    }

    private sealed class EmptyClientStore : IOAuthClientStore
    {
        public void Add(OAuthClient client) { }

        public Task<OAuthClient?> FindByClientIdAsync(string clientId, CancellationToken cancellationToken) =>
            Task.FromResult<OAuthClient?>(null);
    }
}
