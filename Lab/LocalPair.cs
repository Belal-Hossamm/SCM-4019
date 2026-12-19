using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

// A TCP relay lets the test break real HTTP/2 connections without restarting either process.
class LocalPair : IDisposable
{
    readonly TcpListener relay = new(IPAddress.Loopback, 5519);
    readonly List<Process> children = new();
    volatile bool offline;
    volatile TcpClient? active;

    public LocalPair()
    {
        relay.Start();
        _ = Relay();
        try { Start("Credits"); Start("Rentals"); }
        catch { Dispose(); throw; }
    }

    void Start(string name)
    {
        var info = new ProcessStartInfo("dotnet", $"{name}/bin/Debug/net10.0/{name}.dll") { UseShellExecute = false };
        info.Environment["CREDITS_URL"] = "http://127.0.0.1:5519";
        info.Environment["BIND"] = name == "Credits" ? "http://127.0.0.1:5419" : "http://127.0.0.1:5019";
        info.Environment["Logging__LogLevel__Default"] = "Warning";
        if (name == "Credits") info.Environment.Remove("JWT_KEY");
        children.Add(Process.Start(info)!);
    }

    public void Disconnect() { offline = true; active?.Dispose(); }
    public void Restore() => offline = false;
    public void Check() { if (children.Any(p => p.HasExited)) throw new Exception("Local process exited"); }

    async Task Relay()
    {
        while (true)
        {
            using var incoming = await relay.AcceptTcpClientAsync();
            active = incoming;
            if (offline) continue;
            using var outgoing = new TcpClient();
            try
            {
                await outgoing.ConnectAsync(IPAddress.Loopback, 5419);
                var a = incoming.GetStream();
                var b = outgoing.GetStream();
                await Task.WhenAny(a.CopyToAsync(b), b.CopyToAsync(a));
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException) { }
        }
    }

    public void Dispose()
    {
        relay.Stop();
        foreach (var child in children)
        {
            if (!child.HasExited) child.Kill();
            child.WaitForExit();
            child.Dispose();
        }
    }
}
