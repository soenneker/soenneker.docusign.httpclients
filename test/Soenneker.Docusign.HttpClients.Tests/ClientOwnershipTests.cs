using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Soenneker.Utils.HttpClientCache;

namespace Soenneker.Docusign.HttpClients.Tests;

public sealed class ClientOwnershipTests
{
    [Test]
    public async Task ConcurrentFirstCallsShareOneClient(CancellationToken cancellationToken)
    {
        using var cache = new HttpClientCache();
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        await using var provider = new DocusignOpenApiHttpClient(cache, config);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<System.Net.Http.HttpClient> GetClient()
        {
            await start.Task;
            return await provider.Get(cancellationToken);
        }

        var calls = new Task<System.Net.Http.HttpClient>[16];
        for (int i = 0; i < calls.Length; i++)
            calls[i] = GetClient();

        start.SetResult();
        var clients = await Task.WhenAll(calls);
        foreach (var client in clients)
        {
            if (!ReferenceEquals(clients[0], client))
                throw new InvalidOperationException("Concurrent callers received different clients.");
        }
    }

    [Test]
    [Arguments("https://demo.docusign.net/restapi")]
    [Arguments("https://demo.docusign.net/restapi/")]
    [Arguments("https://demo.docusign.net/restapi///")]
    public async Task NormalizesTrailingSlashes(string baseUrl, CancellationToken cancellationToken)
    {
        using var cache = new HttpClientCache();
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Docusign:ClientBaseUrl"] = baseUrl;
        await using var provider = new DocusignOpenApiHttpClient(cache, config);
        var client = await provider.Get(cancellationToken);

        if (client.BaseAddress?.AbsoluteUri != "https://demo.docusign.net/restapi/")
            throw new InvalidOperationException("Expected a single trailing slash.");
    }

    [Test]
    public async Task DisposingOneProviderPreservesAnotherProvidersClient(CancellationToken cancellationToken)
    {
        using var cache = new HttpClientCache();
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        await using var surviving = new DocusignOpenApiHttpClient(cache, config);
        var client = await surviving.Get(cancellationToken);
        using (var other = new DocusignOpenApiHttpClient(cache, config))
            _ = await other.Get(cancellationToken);

        if (!ReferenceEquals(client, await surviving.Get(cancellationToken)))
            throw new InvalidOperationException("Disposing another provider evicted this client's cache entry.");
        client.CancelPendingRequests();
    }
}
