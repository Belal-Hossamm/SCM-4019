using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text.Json;
using Equipment;

public class Subscriptions(Credits.CreditsClient client)
{
    readonly ConcurrentDictionary<WebSocket,string> listeners = new();
    readonly SemaphoreSlim writes = new(1);

    static async Task Send(WebSocket socket, object data)
    {
        using var timeout = new CancellationTokenSource(2000);
        try
        {
            await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(data, JsonSerializerOptions.Web),
                WebSocketMessageType.Text, true, timeout.Token);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or InvalidOperationException)
        { socket.Abort(); }
    }

    public async Task Publish(Rental rental, string eventType, int remainingCapacity)
    {
        await writes.WaitAsync();
        try
        {
            var message = new { rental.TransactionId, rental.ResourceId, eventType, remainingCapacity };
            await Task.WhenAll(listeners.Where(x => x.Value == rental.ResourceId).Select(x => Send(x.Key, message)));
        }
        finally { writes.Release(); }
    }

    public async Task Listen(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var buffer = new byte[4096];
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                int length = 0;
                WebSocketReceiveResult part;
                do
                {
                    part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, length, buffer.Length-length), context.RequestAborted);
                    if (part.MessageType == WebSocketMessageType.Close)
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", default);
                        return;
                    }
                    length += part.Count;
                    if (!part.EndOfMessage && length == buffer.Length)
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.MessageTooBig, "4096 bytes", default);
                        return;
                    }
                } while (!part.EndOfMessage);
                string? id = null;
                try
                {
                    var msg = JsonSerializer.Deserialize<Dictionary<string,string>>(buffer.AsSpan(0,length));
                    if (part.MessageType == WebSocketMessageType.Text && msg?.GetValueOrDefault("action") == "subscribe"
                        && msg.TryGetValue("resourceId", out var resource) && resource != null)
                    {
                        await client.GetAvailabilityAsync(new Resource { ResourceId = resource }, deadline:DateTime.UtcNow.AddSeconds(2));
                        id = resource;
                    }
                }
                catch (JsonException) { }
                catch (Grpc.Core.RpcException) { }
                await writes.WaitAsync();
                try
                {
                    if (id == null) await Send(socket, new { error = "Invalid subscription or unavailable resource" });
                    else
                    {
                        listeners[socket] = id;
                        await Send(socket, new { action = "subscribed", resourceId = id });
                    }
                }
                finally { writes.Release(); }
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException) { }
        finally { listeners.TryRemove(socket, out _); }
    }
}
