using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;

namespace LiveCaptionsTranslator.apis
{
    /// <summary>
    /// Connects to servers on this PC without a delay.
    /// `localhost` means ::1 first and then 127.0.0.1, but Ollama and LM Studio only listen on the latter, and Windows
    /// tries ::1 for two seconds before it gives up. That happened with every new connection, so with every sentence
    /// whose preview was cancelled.
    /// </summary>
    public static class LocalConnection
    {
        // Enough for a server that listens on ::1, so that it still comes first.
        private const int HEAD_START_MS = 20;

        public static SocketsHttpHandler CreateHandler() => new() { ConnectCallback = ConnectAsync };

        private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken token)
        {
            var server = context.DnsEndPoint;
            if (!string.Equals(server.Host, "localhost", StringComparison.OrdinalIgnoreCase))
                return await ConnectAsync(new Socket(SocketType.Stream, ProtocolType.Tcp), server, token);

            using var source = CancellationTokenSource.CreateLinkedTokenSource(token);
            var first = ConnectAsync(IPAddress.IPv6Loopback, server.Port, source.Token);
            await Task.WhenAny(first, Task.Delay(HEAD_START_MS, token));
            if (first.IsCompletedSuccessfully)
                return await first;

            var second = ConnectAsync(IPAddress.Loopback, server.Port, source.Token);
            var winner = await Task.WhenAny(first, second);
            var loser = winner == first ? second : first;
            if (!winner.IsCompletedSuccessfully)
                return await loser;

            source.Cancel();
            _ = loser.ContinueWith(task =>
            {
                if (task.IsCompletedSuccessfully)
                    task.Result.Dispose();
                else
                    _ = task.Exception;
            }, TaskScheduler.Default);
            return await winner;
        }

        private static async Task<Stream> ConnectAsync(IPAddress address, int port, CancellationToken token) =>
            await ConnectAsync(new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp),
                new IPEndPoint(address, port), token);

        private static async Task<Stream> ConnectAsync(Socket socket, EndPoint server, CancellationToken token)
        {
            try
            {
                socket.NoDelay = true;
                await socket.ConnectAsync(server, token);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    }
}
