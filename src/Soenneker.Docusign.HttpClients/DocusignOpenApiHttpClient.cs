using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Soenneker.Dtos.HttpClientOptions;
using Soenneker.Docusign.HttpClients.Abstract;
using Soenneker.Utils.HttpClientCache.Abstract;

namespace Soenneker.Docusign.HttpClients;

public sealed class DocusignOpenApiHttpClient : IDocusignOpenApiHttpClient
{
    private string? _httpClientCacheKey;

    private readonly IHttpClientCache _httpClientCache;
    private readonly IConfiguration _config;

    private static readonly Uri _defaultBaseUrl = new("https://demo.docusign.net/restapi/");

    public DocusignOpenApiHttpClient(IHttpClientCache httpClientCache, IConfiguration config)
    {
        _httpClientCache = httpClientCache;
        _config = config;
    }

    public ValueTask<HttpClient> Get(CancellationToken cancellationToken = default)
    {
        return _httpClientCache.Get(Volatile.Read(ref _httpClientCacheKey) ?? InitializeCacheKey(), _config, static config =>
        {
            return new HttpClientOptions
            {
                BaseAddress = config["Docusign:ClientBaseUrl"] is { } url ? NormalizeAddress(url) : _defaultBaseUrl,
                DefaultRequestHeaders = new Dictionary<string, string> { ["Accept"] = "application/json" }
            };
        }, cancellationToken);
    }

    private static Uri NormalizeAddress(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri? baseAddress) ||
            baseAddress.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(baseAddress.UserInfo) ||
            !string.IsNullOrEmpty(baseAddress.Query) || !string.IsNullOrEmpty(baseAddress.Fragment) ||
            !baseAddress.AbsolutePath.AsSpan().TrimEnd('/').Equals("/restapi", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Docusign:ClientBaseUrl must be an HTTPS account base URI ending in /restapi.");

        return baseAddress.AbsoluteUri.EndsWith('/') && !baseAddress.AbsoluteUri.EndsWith("//", StringComparison.Ordinal)
                ? baseAddress
                : new Uri(string.Concat(baseAddress.AbsoluteUri.AsSpan().TrimEnd('/'), "/"));
    }

    private string InitializeCacheKey()
    {
        Span<byte> bytes = stackalloc byte[16];
        Guid.NewGuid().TryWriteBytes(bytes);
        string key = System.Buffers.Text.Base64Url.EncodeToString(bytes);
        return Interlocked.CompareExchange(ref _httpClientCacheKey, key, null) ?? key;
    }

    public void Dispose()
    {
        if (Volatile.Read(ref _httpClientCacheKey) is { } key)
            _httpClientCache.RemoveSync(key);
    }

    public ValueTask DisposeAsync()
    {
        return Volatile.Read(ref _httpClientCacheKey) is { } key ? _httpClientCache.Remove(key) : default;
    }
}

