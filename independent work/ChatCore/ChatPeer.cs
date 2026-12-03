using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ChatCore
{
    // Сетевой класс не зависит от Windows Forms или другого пользовательского интерфейса.
    public sealed class ChatPeer : IDisposable
    {
        private readonly TcpClient client;
        private readonly StreamReader reader;
        private readonly StreamWriter writer;
        private readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
        private bool closed;

        public event Action<string> MessageReceived;
        public event Action Disconnected;

        public ChatPeer(TcpClient tcpClient)
        {
            client = tcpClient;
            var stream = client.GetStream();
            reader = new StreamReader(stream, new UTF8Encoding(false));
            writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        }

        public async Task SendAsync(string message)
        {
            if (closed) return;
            await sendLock.WaitAsync();
            try
            {
                await writer.WriteLineAsync(message ?? "");
            }
            finally { sendLock.Release(); }
        }

        public async Task ReadLoopAsync()
        {
            try
            {
                while (!closed)
                {
                    string line = await reader.ReadLineAsync();
                    if (line == null) break;
                    var handler = MessageReceived;
                    if (handler != null) handler(line);
                    if (string.Equals(line.Trim(), "Bye", StringComparison.OrdinalIgnoreCase)) break;
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            finally
            {
                CloseInternal();
                var handler = Disconnected;
                if (handler != null) handler();
            }
        }

        private void CloseInternal()
        {
            if (closed) return;
            closed = true;
            try { client.Close(); } catch { }
        }

        public void Dispose()
        {
            CloseInternal();
            reader.Dispose();
            writer.Dispose();
            sendLock.Dispose();
        }
    }
}
