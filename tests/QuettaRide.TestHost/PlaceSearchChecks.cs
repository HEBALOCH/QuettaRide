using System.Text.Json.Nodes;
using QuettaRide.Mobile;

namespace QuettaRide.Tests;

internal static class PlaceSearchChecks
{
    public static async Task Verify()
    {
        var requests = new List<string>();
        var shown = new List<string>();
        var slow = new TaskCompletionSource<JsonNode>(TaskCreationOptions.RunContinuationsAsynchronously);
        var errors = 0;
        Task<JsonNode> Fetch(string query, CancellationToken token)
        {
            requests.Add(query);
            if (query == "slow") return slow.Task; // Even a provider ignoring cancellation must be safe.
            if (query == "retry" && !requests.Take(requests.Count - 1).Contains(query))
                throw new HttpRequestException();
            return Task.FromResult<JsonNode>(new JsonArray(JsonValue.Create(query)));
        }
        var search = new PlaceSearch(Fetch, () => {}, items => shown.Add(items.FirstOrDefault()?.ToString() ?? ""), () => errors++);
        var typed = search.Update("q", false, false);
        var pending = search.Update("quet", false, false);
        await search.Update("quet", true, false);
        await Task.WhenAll(typed, pending);
        if (!requests.SequenceEqual(["quet"])) throw new Exception("Typing and submit duplicated requests.");
        var older = search.Update("slow", true, false);
        await search.Update("bazaar", true, false);
        slow.SetResult(new JsonArray("old"));
        await older;
        await search.Update(" bazaar ", true, false);
        if (!shown.SequenceEqual(["quet","bazaar"])) throw new Exception("Superseded or duplicate result rendered.");
        await search.Update("", true, false);
        if (requests.Contains("") || shown.Last() != "") throw new Exception("Clearing search queried the provider.");
        await search.Update("retry", true, false);
        await search.Update("retry", true, false);
        if (errors != 1 || shown.Last() != "retry") throw new Exception("Retry failed.");
        var closing = search.Update("leaving", false, false);
        search.Close();
        await closing;
        if (requests.Contains("leaving")) throw new Exception("Closed picker still issued a request.");
        var local = new LocalMaps();
        if ((await local.Search(" Station  QUETTA ")).Single().Name != "Quetta Railway Station" ||
            (await local.Search("لیاقت")).Single().Name != "Liaquat Bazaar")
            throw new Exception("Local landmark matching failed.");
        if ((await local.Search("Liaqat-Bazar")).Single() != LocalMaps.Landmarks[1] ||
            (await local.Search("لِياقت بازار")).Single() != LocalMaps.Landmarks[1] ||
            (await local.Search("UOB")).Single() != LocalMaps.Landmarks[2] ||
            (await local.Search("   ")).Count != LocalMaps.Landmarks.Length ||
            (await local.Search("---")).Count != 0)
            throw new Exception("Landmark aliases, keyboard variants or empty suggestions failed.");
        // A successful exact-coordinate search must also work with no Google key or network.
        var google = new GoogleMaps(null!,new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        foreach (IAddresses provider in new IAddresses[]{local,google})
        foreach (var query in new[]{"30.1943, 67.0000","۳۰٫۱۹۴۳، ۶۷٫۰۰۰۰","٣٠٫١٩٤٣، ٦٧٫٠٠٠٠"})
        {
            var pin = (await provider.Search(query)).Single();
            if (pin.Lat!=30.1943 || pin.Lng!=67) throw new Exception("Coordinate search moved the pin.");
        }
        foreach (var query in new[]{"91, 67","30, 181","30, 67, 5","NaN, 67"})
            if ((await local.Search(query)).Count!=0) throw new Exception("Invalid coordinates produced a pin.");
        Console.WriteLine("PASS place search debounce, stale responses, clearing, retry, keyboard variants, landmark aliases and exact coordinate pins on both providers.");
    }
}
