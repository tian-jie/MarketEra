using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using MarketEra.Economy.Trading;

namespace MarketEra.Api.Services;

public static class TradingStream
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task HandleAsync(HttpContext context, TradingHost host, IHostApplicationLifetime lifetime)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        using var ended = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
        var cancellation = ended.Token;
        var buffer = new byte[4096];
        var updates = Channel.CreateBounded<TradingMarket>(new BoundedChannelOptions(1)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.DropOldest,
        });
        void Publish(TradingMarket market) => updates.Writer.TryWrite(market);

        try
        {
            using var handshake = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            handshake.CancelAfter(TimeSpan.FromSeconds(10));
            var token = await ReadTokenAsync(socket, buffer, handshake.Token);
            await host.GetUsernameAsync(token);
            host.MarketChanged += Publish;

            var initial = await host.GetMarketAsync();
            await SendAsync(socket, initial, cancellation);

            var receive = WaitForCloseAsync(socket, buffer, cancellation);
            var send = SendUpdatesAsync();
            try
            {
                await await Task.WhenAny(receive, send);
            }
            finally
            {
                ended.Cancel();
                try { await Task.WhenAll(receive, send); }
                catch (Exception error) when (IsDisconnect(error) || error is TradingException) { }
            }
            if (socket.State == WebSocketState.CloseReceived)
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, context.RequestAborted);

            async Task SendUpdatesAsync()
            {
                var revision = initial.Revision;
                await foreach (var market in updates.Reader.ReadAllAsync(cancellation))
                {
                    if (market.Revision <= revision) continue;
                    await host.GetUsernameAsync(token);
                    await SendAsync(socket, market, cancellation);
                    revision = market.Revision;
                }
            }
        }
        catch (TradingException)
        {
            if (socket.State == WebSocketState.Open)
            {
                try { await socket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, "unauthorized", context.RequestAborted); }
                catch (Exception error) when (IsDisconnect(error)) { }
            }
        }
        catch (Exception error) when (IsDisconnect(error)) { }
        finally { host.MarketChanged -= Publish; }
    }

    private static bool IsDisconnect(Exception error) =>
        error is OperationCanceledException or WebSocketException or IOException;

    private static async Task<string> ReadTokenAsync(WebSocket socket, byte[] buffer, CancellationToken cancellation)
    {
        var length = 0;
        while (length < buffer.Length)
        {
            var part = await socket.ReceiveAsync(buffer.AsMemory(length), cancellation);
            if (part.MessageType != WebSocketMessageType.Text) break;
            length += part.Count;
            if (!part.EndOfMessage) continue;
            try { return JsonSerializer.Deserialize<StreamAuth>(buffer.AsSpan(0, length), Json)?.Token ?? ""; }
            catch (JsonException) { break; }
        }
        return "";
    }

    private static async Task WaitForCloseAsync(WebSocket socket, byte[] buffer, CancellationToken cancellation)
    {
        while ((await socket.ReceiveAsync(buffer.AsMemory(), cancellation)).MessageType != WebSocketMessageType.Close) { }
    }

    private static ValueTask SendAsync(WebSocket socket, TradingMarket market, CancellationToken cancellation) =>
        socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(market, Json).AsMemory(), WebSocketMessageType.Text, true, cancellation);

    private sealed record StreamAuth(string? Token);
}
