using System.Text.Json.Nodes;

namespace QuettaRide.Mobile;

internal sealed class TripMapFeed(string tripId)
{
    public string TripId => tripId;
    JsonNode? fix;
    long revision;
    event Action? Changed;

    public void Update(JsonNode? next)
    {
        if (next!=null && fix!=null && DateTimeOffset.TryParse(next.Str("observed"),out var incoming) &&
            DateTimeOffset.TryParse(fix.Str("observed"),out var current) && incoming<current) return;
        if (JsonNode.DeepEquals(next,fix)) return;
        fix=next?.DeepClone();
        revision++;
        Changed?.Invoke();
    }

    public void Attach(WebView web)
    {
        async void Render()
        {
            if(web.Handler==null)return;
            var payload=FormattableString.Invariant($"[{revision},{fix?.ToJsonString()??"null"}]");
            try { await web.EvaluateJavaScriptAsync($"window.quettaPending={payload};window.quettaTrack?.(...window.quettaPending);void(0)"); }
            catch (Exception e) when(e is InvalidOperationException or ObjectDisposedException or Java.Lang.IllegalStateException) { }
        }
        web.Loaded+=(_,_)=>{Changed-=Render;Changed+=Render;Render();};
        web.Unloaded+=(_,_)=>Changed-=Render;
        web.Navigated+=(_,e)=>{if(e.Result==WebNavigationResult.Success)Render();};
    }

    public async Task WatchExpanded(CancellationToken stop)
    {
        while(!stop.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(8000,stop);
                if(Platform.CurrentActivity?.HasWindowFocus!=true)continue;
                var trip=(await RideClient.Shared.Call("active",cancellationToken:stop))["trip"];
                stop.ThrowIfCancellationRequested();
                if(trip.Str("id")!=TripId){Update(null);return;}
                Update(trip?["position"]);
            }
            catch(OperationCanceledException) when(stop.IsCancellationRequested){return;}
            catch(Exception){ /* The map marks the last observation stale while reconnecting. */ }
        }
    }
}
