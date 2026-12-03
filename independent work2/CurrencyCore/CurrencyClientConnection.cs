using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace CurrencyCore
{
    // Клиентский транспорт также не зависит от Windows Forms.
    public sealed class CurrencyClientConnection : IDisposable
    {
        private readonly TcpClient client;
        private readonly StreamReader reader;
        private readonly StreamWriter writer;
        public CurrencyClientConnection(TcpClient tcp)
        {
            client = tcp;
            reader = new StreamReader(tcp.GetStream(), new UTF8Encoding(false));
            writer = new StreamWriter(tcp.GetStream(), new UTF8Encoding(false)) { AutoFlush = true };
        }
        public static async Task<CurrencyClientConnection> ConnectAsync(string host, int port)
        {
            var tcp = new TcpClient();
            await tcp.ConnectAsync(host, port);
            return new CurrencyClientConnection(tcp);
        }
        public Task SendAsync(string line) { return writer.WriteLineAsync(line); }
        public Task<string> ReceiveAsync() { return reader.ReadLineAsync(); }
        public void Dispose() { try { client.Close(); } catch { } reader.Dispose(); writer.Dispose(); }
    }
}
