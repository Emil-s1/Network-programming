using System.Globalization;
using System.Net.Sockets;

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("КЛИЕНТ «КУРС ВАЛЮТ»");

Console.Write("IP сервера [127.0.0.1]: ");
var host = Console.ReadLine();
if (string.IsNullOrWhiteSpace(host)) host = "127.0.0.1";

Console.Write("Порт [5000]: ");
var portText = Console.ReadLine();
var port = int.TryParse(portText, out var parsedPort) ? parsedPort : 5000;

Console.Write("Логин: ");
var username = Console.ReadLine() ?? "";
Console.Write("Пароль: ");
var password = ReadPassword();

try
{
    using var client = new TcpClient();
    await client.ConnectAsync(host, port);
    using var stream = client.GetStream();
    using var reader = new StreamReader(stream);
    using var writer = new StreamWriter(stream) { AutoFlush = true };

    await writer.WriteLineAsync($"AUTH {username} {password}");
    var authResponse = await reader.ReadLineAsync();
    Console.WriteLine(authResponse);

    if (authResponse is null || !authResponse.StartsWith("OK", StringComparison.Ordinal))
        return;

    Console.WriteLine("Введите две валюты через пробел, например USD EUR.");
    Console.WriteLine("Доступны: USD, EUR, RUB, GBP, CNY. Для выхода введите exit.");

    while (true)
    {
        Console.Write("> ");
        var input = Console.ReadLine();
        if (input is null || input.Equals("exit", StringComparison.OrdinalIgnoreCase))
        {
            await writer.WriteLineAsync("QUIT");
            Console.WriteLine(await reader.ReadLineAsync());
            break;
        }

        var currencies = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (currencies.Length != 2)
        {
            Console.WriteLine("Введите ровно две валюты, например USD EUR.");
            continue;
        }

        await writer.WriteLineAsync($"RATE {currencies[0].ToUpperInvariant()} {currencies[1].ToUpperInvariant()}");
        var response = await reader.ReadLineAsync();
        if (response is null)
        {
            Console.WriteLine("Соединение с сервером закрыто.");
            break;
        }

        var parts = response.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 4 && parts[0] == "RATE" &&
            decimal.TryParse(parts[3], NumberStyles.Number, CultureInfo.InvariantCulture, out var rate))
        {
            Console.WriteLine($"1 {parts[1]} = {rate:0.######} {parts[2]}");
        }
        else
        {
            Console.WriteLine(response);
            if (parts.Length > 0 && parts[0] is "LIMIT" or "BUSY" or "BLOCKED" or "AUTH_FAIL")
                break;
        }
    }
}
catch (SocketException)
{
    Console.WriteLine("Не удалось подключиться к серверу. Проверьте IP-адрес, порт и состояние сервера.");
}
catch (IOException)
{
    Console.WriteLine("Соединение было прервано.");
}

static string ReadPassword()
{
    var password = new System.Text.StringBuilder();
    while (true)
    {
        var key = Console.ReadKey(true);
        if (key.Key == ConsoleKey.Enter)
        {
            Console.WriteLine();
            break;
        }
        if (key.Key == ConsoleKey.Backspace)
        {
            if (password.Length > 0) password.Length--;
        }
        else if (!char.IsControl(key.KeyChar))
        {
            password.Append(key.KeyChar);
        }
    }
    return password.ToString();
}
