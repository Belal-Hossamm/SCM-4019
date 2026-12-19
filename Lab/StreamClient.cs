using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;

class StreamClient : IDisposable
{
    readonly ClientWebSocket socket = new();
    readonly Channel<string> events = Channel.CreateUnbounded<string>();
    public int Status => (int)socket.HttpStatusCode;

    public static async Task<StreamClient> Connect(string jwt, bool reject = false)
    {
        var stream = new StreamClient();
        stream.socket.Options.CollectHttpResponseDetails = true;
        if (jwt != "") stream.socket.Options.SetRequestHeader("Authorization", "Bearer " + jwt);
        using var timeout = new CancellationTokenSource(5000);
        try { await stream.socket.ConnectAsync(new Uri("ws://127.0.0.1:5019/ws"), timeout.Token); }
        catch (WebSocketException) when (reject && stream.Status == 401) { return stream; }
        if (reject) throw new Exception("Unexpected upgrade");
        _ = stream.Receive();
        return stream;
    }

    async Task Receive()
    {
        var bytes = new byte[4096];
        try
        {
            while (true)
            {
                var result = await socket.ReceiveAsync(bytes.AsMemory(), default);
                if (result.MessageType == WebSocketMessageType.Close) return;
                if (!result.EndOfMessage) throw new Exception("Unexpected fragmented event");
                await events.Writer.WriteAsync(System.Text.Encoding.UTF8.GetString(bytes,0,result.Count));
            }
        }
        catch (WebSocketException) { }
        finally { events.Writer.TryComplete(); }
    }

    public Task Subscribe(string resourceId) => socket.SendAsync(
        new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(new { action="subscribe", resourceId })),
        WebSocketMessageType.Text,true,default);

    public async Task<string?> Next(int ms = 3000)
    {
        using var timeout = new CancellationTokenSource(ms);
        try { return await events.Reader.ReadAsync(timeout.Token); }
        catch (OperationCanceledException) { return null; }
    }
    public void Dispose() => socket.Dispose();
}
