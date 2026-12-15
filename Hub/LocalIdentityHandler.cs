// Discovery and browser redirects use the loopback issuer. Only server requests use Compose DNS.
sealed class LocalIdentityHandler(Uri issuer, Uri internalHost) : DelegatingHandler(new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseProxy = false
})
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var url = request.RequestUri!;
        if (url.GetLeftPart(UriPartial.Authority) != issuer.GetLeftPart(UriPartial.Authority))
            throw new InvalidOperationException("Unexpected identity provider origin.");
        request.RequestUri = new UriBuilder(url) { Host = internalHost.Host, Port = internalHost.Port }.Uri;
        return base.SendAsync(request, ct);
    }
}
