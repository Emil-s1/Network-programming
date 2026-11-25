using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

var settings = new ServerSettings();
var users = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
users["student"] = "12345";
var blockedUntil = new ConcurrentDictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
var requestCounts = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
var logLock = new object();
var activeClients = new SemaphoreSlim(settings.MaxClients, settings.MaxClients);

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("СЕРВЕР «КУРС ВАЛЮТ»");
Console.WriteLine("Начальный пользователь: student / 12345");

Console.Write("Порт сервера [5000]: ");
if (int.TryParse(Console.ReadLine(), out var port) && port is > 0 and <= 65535) settings.Port = port;

Console.Write("Максимум запросов за сессию [5]: ");
if (int.TryParse(Console.ReadLine(), out var maxRequests) && maxRequests > 0) settings.MaxRequests = maxRequests;

Console.Write("Максимум одновременных клиентов [3]: ");
if (int.TryParse(Console.ReadLine(), out var maxClients) && maxClients > 0) settings.MaxClients = maxClients;

activeClients = new SemaphoreSlim(settings.MaxClients, settings.MaxClients);

var listener = new TcpListener(IPAddress.Any, settings.Port);
listener.Start();
Console.WriteLine($"Сервер запущен. Порт: {settings.Port}");
Console.WriteLine("Команды: add — добавить пользователя, users — список пользователей, exit — остановить сервер.");

var adminTask = Task.Run(async () =>
{
    while (true)
    {
        var command = await Console.In.ReadLineAsync();
        if (command is null) continue;
        var parts = command.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) continue;

        if (parts[0].Equals("add", StringComparison.OrdinalIgnoreCase) && parts.Length == 3)
        {
            users[parts[1]] = parts[2];
            Console.WriteLine($"Добавлен пользователь: {parts[1]}");
        }
        else if (parts[0].Equals("users", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine(string.Join(", ", users.Keys));
        }
        else if (parts[0].Equals("exit", StringComparison.OrdinalIgnoreCase))
        {
            listener.Stop();
            break;
        }
        else
        {
            Console.WriteLine("Формат: add логин пароль | users | exit");
        }
    }
});

try
{
    while (true)
    {
        TcpClient tcpClient;
        try
        {
            tcpClient = await listener.AcceptTcpClientAsync();
        }
        catch (SocketException)
        {
            break;
        }
        catch (ObjectDisposedException)
        {
            break;
        }

        if (!activeClients.Wait(0))
        {
            _ = RejectBusyAsync(tcpClient);
            continue;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await HandleClientAsync(tcpClient);
            }
            finally
            {
                activeClients.Release();
            }
        });
    }
}
finally
{
    listener.Stop();
    Console.WriteLine("Сервер остановлен.");
}

async Task RejectBusyAsync(TcpClient client)
{
    using (client)
    using (var writer = new StreamWriter(client.GetStream()) { AutoFlush = true })
    {
        try { await writer.WriteLineAsync("BUSY Сервер находится под максимальной нагрузкой. Попробуйте позже."); }
        catch { }
    }
}

async Task HandleClientAsync(TcpClient client)
{
    using (client)
    using var stream = client.GetStream();
    using var reader = new StreamReader(stream);
    using var writer = new StreamWriter(stream) { AutoFlush = true };

    var remote = client.Client.RemoteEndPoint?.ToString() ?? "неизвестно";
    string? username = null;

    try
    {
        username = await reader.ReadLineAsync();
        if (username is null) return;
        var auth = username.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (auth.Length != 3 || auth[0] != "AUTH" || !users.TryGetValue(auth[1], out var password) || password != auth[2])
        {
            await writer.WriteLineAsync("AUTH_FAIL Неверный логин или пароль.");
            Log($"Ошибка авторизации: {remote}");
            return;
        }

        username = auth[1];
        if (blockedUntil.TryGetValue(username, out var until) && until > DateTimeOffset.UtcNow)
        {
            var seconds = Math.Ceiling((until - DateTimeOffset.UtcNow).TotalSeconds);
            await writer.WriteLineAsync($"BLOCKED Повторное подключение возможно через {seconds:0} сек.");
            return;
        }

        requestCounts[username] = 0;
        Log($"Подключился: {username}, адрес: {remote}, время: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        await writer.WriteLineAsync("OK Авторизация успешна.");

        while (true)
        {
            var line = await reader.ReadLineAsync();
            if (line is null) break;
            if (line.Equals("QUIT", StringComparison.OrdinalIgnoreCase))
            {
                await writer.WriteLineAsync("BYE До свидания.");
                break;
            }

            var count = requestCounts.AddOrUpdate(username, 1, (_, old) => old + 1);
            if (count > settings.MaxRequests)
            {
                blockedUntil[username] = DateTimeOffset.UtcNow.AddMinutes(1);
                await writer.WriteLineAsync("LIMIT Лимит запросов исчерпан. Подключение закрыто. Повторная сессия возможна через 1 минуту.");
                break;
            }

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3 || parts[0] != "RATE")
            {
                await writer.WriteLineAsync("ERROR Формат запроса: RATE USD EUR");
                continue;
            }

            var result = CurrencyRates.GetRate(parts[1], parts[2]);
            if (result is null)
            {
                await writer.WriteLineAsync("ERROR Неизвестная валюта. Доступны USD, EUR, RUB, GBP, CNY.");
                continue;
            }

            var response = $"RATE {parts[1].ToUpperInvariant()} {parts[2].ToUpperInvariant()} {result.Value.ToString("0.######", CultureInfo.InvariantCulture)}";
            await writer.WriteLineAsync(response);
            Log($"Курс: пользователь {username}, {response}, время: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        }
    }
    catch (IOException)
    {
    }
    catch (SocketException)
    {
    }
    finally
    {
        if (username is not null)
            Log($"Отключился: {username}, время: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    }
}

void Log(string message)
{
    lock (logLock)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";
        Console.WriteLine(line);
        File.AppendAllText("server.log", line + Environment.NewLine);
    }
}

sealed class ServerSettings
{
    public int Port { get; set; } = 5000;
    public int MaxRequests { get; set; } = 5;
    public int MaxClients { get; set; } = 3;
}

static class CurrencyRates
{
    private static readonly Dictionary<string, decimal> PerUsd = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USD"] = 1m,
        ["EUR"] = 0.92m,
        ["RUB"] = 90m,
        ["GBP"] = 0.79m,
        ["CNY"] = 7.2m
    };

    public static decimal? GetRate(string from, string to)
    {
        if (!PerUsd.TryGetValue(from, out var fromRate) || !PerUsd.TryGetValue(to, out var toRate))
            return null;
        return toRate / fromRate;
    }
}
