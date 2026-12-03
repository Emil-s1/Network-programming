using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;
using System.Web.Script.Serialization;

namespace CurrencyCore
{
    // Независимая от UI серверная логика: TCP, аутентификация, лимиты, курсы и события логирования.
    public sealed class CurrencyServerEngine : IDisposable
    {
        private readonly ConcurrentDictionary<string, string> users = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, DateTime> cooldowns = new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<TcpClient, byte> clients = new ConcurrentDictionary<TcpClient, byte>();
        private readonly SemaphoreSlim rateGate = new SemaphoreSlim(1, 1);
        private readonly HttpClient http = new HttpClient();
        private TcpListener listener;
        private CancellationTokenSource cts;
        private int maxClients = 10;
        private int maxRequests = 20;
        private int activeCount;

        public event Action<string> Log;
        public bool IsRunning { get; private set; }
        public int ActiveClients { get { return Volatile.Read(ref activeCount); } }

        public void AddOrUpdateUser(string login, string password)
        {
            if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password))
                throw new ArgumentException("Логин и пароль не должны быть пустыми.");
            users[login.Trim()] = password;
        }

        public void Configure(int clientLimit, int requestLimit)
        {
            if (clientLimit < 1 || requestLimit < 1) throw new ArgumentOutOfRangeException();
            maxClients = clientLimit;
            maxRequests = requestLimit;
        }

        public void Start(string ipText, int port)
        {
            if (IsRunning) throw new InvalidOperationException("Сервер уже запущен.");
            IPAddress ip;
            if (!IPAddress.TryParse(ipText, out ip)) throw new ArgumentException("Некорректный IP-адрес.");
            listener = new TcpListener(ip, port);
            listener.Start();
            cts = new CancellationTokenSource();
            IsRunning = true;
            LogLine("Сервер запущен на " + ip + ":" + port);
            _ = AcceptLoop(cts.Token);
        }

        public void Stop()
        {
            if (!IsRunning) return;
            IsRunning = false;
            try { cts.Cancel(); listener.Stop(); } catch { }
            foreach (var c in clients.Keys) try { c.Close(); } catch { }
            LogLine("Сервер остановлен.");
        }

        private async Task AcceptLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient tcp = null;
                try
                {
                    tcp = await listener.AcceptTcpClientAsync();
                    string remote = tcp.Client.RemoteEndPoint == null ? "unknown" : tcp.Client.RemoteEndPoint.ToString();

                    // Атомарно резервируем слот, чтобы не превысить лимит при одновременных подключениях.
                    int count = Interlocked.Increment(ref activeCount);
                    if (count > maxClients)
                    {
                        Interlocked.Decrement(ref activeCount);
                        using (var sw = new StreamWriter(tcp.GetStream(), new UTF8Encoding(false)) { AutoFlush = true })
                            await sw.WriteLineAsync("BUSY|Сервер перегружен. Попробуйте подключиться позже.");
                        tcp.Close();
                        LogLine("Отклонено подключение " + remote + ": достигнут лимит клиентов.");
                        continue;
                    }
                    clients[tcp] = 0;
                    _ = HandleClient(tcp, remote);
                }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { if (!token.IsCancellationRequested) LogLine("Ошибка сокета при ожидании клиента."); }
                catch (Exception ex) { if (!token.IsCancellationRequested) LogLine("Ошибка сервера: " + ex.Message); try { tcp?.Close(); } catch { } }
            }
        }

        private async Task HandleClient(TcpClient tcp, string remote)
        {
            string login = null;
            DateTime connectedAt = DateTime.Now;
            bool authenticated = false;
            try
            {
                using (tcp)
                using (var reader = new StreamReader(tcp.GetStream(), new UTF8Encoding(false)))
                using (var writer = new StreamWriter(tcp.GetStream(), new UTF8Encoding(false)) { AutoFlush = true })
                {
                    await writer.WriteLineAsync("HELLO|Введите AUTH|логин|пароль");
                    string auth = await reader.ReadLineAsync();
                    var a = Split(auth);
                    if (a.Length != 3 || a[0] != "AUTH" || !users.TryGetValue(a[1], out string stored) || stored != a[2])
                    {
                        await writer.WriteLineAsync("ERR|Неверный логин или пароль.");
                        LogLine("Неуспешная авторизация с " + remote);
                        return;
                    }
                    login = a[1];
                    DateTime until;
                    if (cooldowns.TryGetValue(login, out until) && until > DateTime.UtcNow)
                    {
                        await writer.WriteLineAsync("LOCKED|Лимит запросов исчерпан. Повторное подключение возможно после " + until.ToLocalTime().ToString("HH:mm:ss"));
                        LogLine("Отклонена сессия пользователя " + login + ": действует минутная блокировка.");
                        return;
                    }

                    authenticated = true;
                    LogLine("Подключился: " + login + " (" + remote + ") в " + connectedAt.ToString("yyyy-MM-dd HH:mm:ss"));
                    await writer.WriteLineAsync("OK|Добро пожаловать, " + login + ". Доступно запросов: " + maxRequests);

                    int requestCount = 0;
                    string line;
                    while ((line = await reader.ReadLineAsync()) != null)
                    {
                        var parts = Split(line);
                        if (parts.Length > 0 && parts[0] == "QUIT")
                        {
                            await writer.WriteLineAsync("BYE|Соединение закрывается.");
                            break;
                        }
                        if (parts.Length != 3 || parts[0] != "RATE")
                        {
                            await writer.WriteLineAsync("ERR|Формат запроса: RATE|USD|EUR");
                            continue;
                        }
                        if (requestCount >= maxRequests)
                        {
                            DateTime lockUntil = DateTime.UtcNow.AddMinutes(1);
                            cooldowns[login] = lockUntil;
                            await writer.WriteLineAsync("LIMIT|Достигнут лимит запросов. Повторное подключение возможно через минуту.");
                            LogLine("Лимит запросов пользователя " + login + " исчерпан; блокировка до " + lockUntil.ToLocalTime().ToString("HH:mm:ss"));
                            break;
                        }

                        requestCount++;
                        string from = parts[1].Trim().ToUpperInvariant();
                        string to = parts[2].Trim().ToUpperInvariant();
                        try
                        {
                            decimal rate = await GetRate(from, to);
                            string answer = rate.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture);
                            await writer.WriteLineAsync("RATEOK|" + from + "|" + to + "|" + answer + "|" + requestCount + "|" + maxRequests);
                            LogLine("Курс: " + login + " запросил " + from + " -> " + to + "; результат: 1 " + from + " = " + answer + " " + to);
                        }
                        catch (Exception ex)
                        {
                            await writer.WriteLineAsync("ERR|" + Clean(ex.Message));
                            LogLine("Ошибка курса для " + login + ": " + ex.Message);
                        }
                    }
                }
            }
            catch (IOException ex) { LogLine("Сетевая ошибка " + remote + ": " + ex.Message); }
            catch (Exception ex) { LogLine("Ошибка клиента " + remote + ": " + ex.Message); }
            finally
            {
                clients.TryRemove(tcp, out _);
                Interlocked.Decrement(ref activeCount);
                if (authenticated) LogLine("Отключился: " + login + " в " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                else LogLine("Соединение закрыто: " + remote);
            }
        }

        private async Task<decimal> GetRate(string from, string to)
        {
            if (from == to) return 1m;
            if (from.Length != 3 || to.Length != 3) throw new Exception("Используйте трёхбуквенные коды валют, например USD и EUR.");
            await rateGate.WaitAsync();
            try
            {
                string url = "https://api.frankfurter.app/latest?from=" + Uri.EscapeDataString(from) + "&to=" + Uri.EscapeDataString(to);
                string body = await http.GetStringAsync(url);
                var serializer = new JavaScriptSerializer();
                var obj = serializer.Deserialize<Dictionary<string, object>>(body);
                if (!obj.ContainsKey("rates")) throw new Exception("Не удалось получить курс для выбранной валюты.");
                var rates = (Dictionary<string, object>)obj["rates"];
                if (!rates.ContainsKey(to)) throw new Exception("Неизвестный код валюты: " + to);
                return Convert.ToDecimal(rates[to], System.Globalization.CultureInfo.InvariantCulture);
            }
            finally { rateGate.Release(); }
        }

        private static string[] Split(string line) { return (line ?? "").Split('|'); }
        private static string Clean(string s) { return (s ?? "Ошибка").Replace("|", "/").Replace("\r", " ").Replace("\n", " "); }
        private void LogLine(string s) { var h = Log; if (h != null) h(s); }
        public void Dispose() { Stop(); http.Dispose(); rateGate.Dispose(); cts?.Dispose(); }
    }
}
