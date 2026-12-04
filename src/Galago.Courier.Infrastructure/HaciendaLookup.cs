using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Galago.Courier.Application;
using Galago.Courier.Contracts;
using Microsoft.Extensions.Caching.Memory;

namespace Galago.Courier.Infrastructure;
public sealed class HaciendaLookup(HttpClient client, IMemoryCache cache) : IHaciendaLookup
{
    private static readonly SemaphoreSlim Gate = new(1,1);
    public async Task<HaciendaTaxpayer?> Lookup(string identification, CancellationToken ct)
    {
        var id = LockerRules.NormalizeIdentification(identification);
        var key = "courier:hacienda:" + id;
        if (cache.TryGetValue(key, out HaciendaTaxpayer? hit)) return hit;
        await Gate.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(key, out hit)) return hit;
            using var response = await client.GetAsync("https://api.hacienda.go.cr/fe/ae?identificacion=" + Uri.EscapeDataString(id), ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                cache.Set<HaciendaTaxpayer?>(key,null,TimeSpan.FromHours(1));
                return null;
            }
            response.EnsureSuccessStatusCode();
            using var doc = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: ct) ?? throw new JsonException();
            var root = doc.RootElement;
            var name = root.TryGetProperty("nombre", out var value) ? value.GetString() : null;
            if (string.IsNullOrWhiteSpace(name)) throw new JsonException("Hacienda did not return a name.");
            var type = root.TryGetProperty("tipoIdentificacion", out var t) ? t.GetString() : null;
            var result = new HaciendaTaxpayer(id, name.Trim().ToUpperInvariant(), type);
            cache.Set(key, result, TimeSpan.FromHours(12));
            return result;
        }
        finally { Gate.Release(); }
    }
}
