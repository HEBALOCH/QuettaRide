using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace QuettaRide.Mobile;

// The hub only sends invalidations. The REST endpoints always supply the authorized state.
internal sealed class LiveUpdates
{
    private readonly Action<string,string,string> refresh;
    private CancellationTokenSource? lifetime;
    public LiveUpdates(Action<string,string,string> refresh) => this.refresh = refresh;

    public void Start()
    {
        if (lifetime != null) return;
        lifetime = new();
        _ = Listen(lifetime.Token);
    }

    public void Stop()
    {
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = null;
    }

    private async Task Listen(CancellationToken stop)
    {
        int delay = 1;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var api = RideClient.Shared;
                string? token = await SecureStorage.GetAsync(RideClient.AccessKey);
                if (string.IsNullOrEmpty(token)) return;
                var endpoint = new UriBuilder(api.Address.TrimEnd('/') + "/live");
                endpoint.Scheme = endpoint.Scheme == "https" ? "wss" : "ws";
                using var socket = new ClientWebSocket();
                socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
                await socket.ConnectAsync(endpoint.Uri, stop);
                await Send(socket, "{\"protocol\":\"json\",\"version\":1}", stop);
                using var connected = CancellationTokenSource.CreateLinkedTokenSource(stop);
                var heartbeat = Heartbeat(socket, connected.Token);
                try
                {
                    var buffer = new byte[4096];
                    using var frame = new MemoryStream();
                    while (socket.State == WebSocketState.Open)
                    {
                        var part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), stop);
                        if (part.MessageType == WebSocketMessageType.Close) break;
                        frame.Write(buffer, 0, part.Count);
                        if (frame.Length > 65536) throw new InvalidDataException("Unexpected hub payload.");
                        if (!part.EndOfMessage) continue;
                        var records = Encoding.UTF8.GetString(frame.ToArray()).Split('\u001e', StringSplitOptions.RemoveEmptyEntries);
                        frame.SetLength(0);
                        foreach (string record in records)
                        {
                            using var message = JsonDocument.Parse(record);
                            var root = message.RootElement;
                            if (root.TryGetProperty("error", out _)) throw new IOException("Hub disconnected.");
                            if (!root.TryGetProperty("type", out _) ||
                                (root.TryGetProperty("target", out var target) && target.GetString() == "refresh"))
                            {
                                delay = 1;
                                string id="",kind="",trip="";
                                if(root.TryGetProperty("arguments",out var args) && args.GetArrayLength()>0){
                                    var n=args[0];
                                    if(n.TryGetProperty("eventId",out var e))id=e.GetString()??"";
                                    if(n.TryGetProperty("kind",out var k))kind=k.GetString()??"";
                                    if(n.TryGetProperty("tripId",out var t))trip=t.GetString()??"";
                                }
                                MainThread.BeginInvokeOnMainThread(()=>refresh(id,kind,trip));
                            }
                        }
                    }
                }
                finally { connected.Cancel(); await heartbeat; }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception) { /* The dashboard continues to poll while the link recovers. */ }
            try { await Task.Delay(TimeSpan.FromSeconds(delay), stop); }
            catch (OperationCanceledException) { return; }
            delay = Math.Min(delay * 2, 30);
        }
    }

    private static Task Send(ClientWebSocket socket, string record, CancellationToken token) =>
        socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(record + "\u001e")), WebSocketMessageType.Text, true, token);

    private static async Task Heartbeat(ClientWebSocket socket, CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(12), stop);
                await Send(socket, "{\"type\":6}", stop);
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { socket.Abort(); }
    }
}
