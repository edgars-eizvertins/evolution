using System.Net.WebSockets;
using System.Text.Json;
using Evolution.Web;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<PlanetHost>();
builder.Services.AddHostedService(s => s.GetRequiredService<PlanetHost>());
var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache" });
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });

app.Map("/live", async (HttpContext http, PlanetHost host, IHostApplicationLifetime life) =>
{
    // Only this app's own page may control the planet, not any other site open in the browser.
    bool ownPage = Uri.TryCreate(http.Request.Headers.Origin, UriKind.Absolute, out var origin) && origin.Authority == http.Request.Host.Value;
    if (!http.WebSockets.IsWebSocketRequest || !ownPage) { http.Response.StatusCode = 400; return; }

    using var socket = await http.WebSockets.AcceptWebSocketAsync();
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted, life.ApplicationStopping);
    var viewer = new Viewer();
    host.Join(viewer);
    try
    {
        var sending = viewer.SendLoop(socket, stop.Token);
        await Task.WhenAny(sending, Receive(socket, viewer, host, stop.Token));
    }
    finally
    {
        host.Leave(viewer);
        stop.Cancel();
    }
});
app.Run();

static async Task Receive(WebSocket socket, Viewer viewer, PlanetHost host, CancellationToken stop)
{
    var buffer = new byte[1024];
    try
    {
        while (true)
        {
            var got = await socket.ReceiveAsync(buffer, stop);
            if (got.MessageType == WebSocketMessageType.Close || !got.EndOfMessage) return;
            var command = JsonSerializer.Deserialize<Command>(buffer.AsSpan(0, got.Count), JsonSerializerOptions.Web);
            switch (command?.Type)
            {
                case "speed": host.SetSpeed((int)command.Value); break;
                case "pause": host.SetPaused(command.Value != 0); break;
                case "watch": host.Watch(viewer, (int)command.Value); break;
                case "planet" when command.Value is >= 1 and <= 999_999: host.StartPlanet((ulong)command.Value); break;
            }
        }
    }
    catch (Exception e) when (e is WebSocketException or OperationCanceledException or JsonException) { }
}

sealed record Command(string Type, long Value);
