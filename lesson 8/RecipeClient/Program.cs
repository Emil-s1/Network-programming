using System.Net.Sockets;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;
Console.WriteLine("КЛИЕНТ ПОИСКА РЕЦЕПТОВ");

Console.Write("IP сервера [127.0.0.1]: ");
var host = Console.ReadLine();
if (string.IsNullOrWhiteSpace(host))
    host = "127.0.0.1";

Console.Write("Порт [5000]: ");
var portText = Console.ReadLine();
var port = int.TryParse(portText, out var selectedPort) ? selectedPort : 5000;

try
{
    using var client = new TcpClient();
    await client.ConnectAsync(host, port);

    using var stream = client.GetStream();
    using var reader = new StreamReader(stream, Encoding.UTF8);
    using var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };

    Console.WriteLine(await reader.ReadLineAsync());
    Console.WriteLine("Введите продукты через запятую: яйца, молоко");
    Console.WriteLine("Для завершения введите exit.");

    while (true)
    {
        Console.Write("Продукты: ");
        var request = Console.ReadLine();

        if (request is null || request.Equals("exit", StringComparison.OrdinalIgnoreCase))
        {
            await writer.WriteLineAsync("exit");
            break;
        }

        await writer.WriteLineAsync(request);

        string? line;
        var firstLine = true;
        while ((line = await reader.ReadLineAsync()) is not null)
        {
            if (firstLine && (line.StartsWith("LIMIT ", StringComparison.Ordinal) ||
                              line.StartsWith("ERROR ", StringComparison.Ordinal)))
            {
                Console.WriteLine(line);
                break;
            }

            if (firstLine && line.StartsWith("RESULT ", StringComparison.Ordinal))
            {
                Console.WriteLine(line[7..]);
                firstLine = false;
                continue;
            }

            if (line == "---")
            {
                Console.WriteLine();
                break;
            }

            Console.WriteLine(line);
            if (firstLine)
                firstLine = false;
        }

        if (line is null)
        {
            Console.WriteLine("Соединение с сервером закрыто.");
            break;
        }

        if (line.StartsWith("LIMIT ", StringComparison.Ordinal))
            break;
    }
}
catch (SocketException)
{
    Console.WriteLine("Не удалось подключиться к серверу. Проверьте IP-адрес, порт и состояние сервера.");
}
catch (IOException)
{
    Console.WriteLine("Соединение с сервером прервано.");
}
