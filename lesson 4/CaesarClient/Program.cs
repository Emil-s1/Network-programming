using System.Net.Sockets;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;
Console.WriteLine("КЛИЕНТ ШИФРА ЦЕЗАРЯ");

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

    Console.WriteLine("Соединение с сервером установлено.");
    Console.WriteLine("Введите exit для завершения.");

    while (true)
    {
        Console.Write("Текст: ");
        var text = Console.ReadLine();

        if (text is null || text.Equals("exit", StringComparison.OrdinalIgnoreCase))
            break;

        Console.Write("Сдвиг: ");
        var shiftText = Console.ReadLine();

        if (!int.TryParse(shiftText, out var shift))
        {
            Console.WriteLine("Сдвиг должен быть целым числом.");
            continue;
        }

        await writer.WriteLineAsync(shift.ToString());
        await writer.WriteLineAsync(text);

        var response = await reader.ReadLineAsync();
        if (response is null)
        {
            Console.WriteLine("Сервер закрыл соединение.");
            break;
        }

        if (response.StartsWith("ERROR ", StringComparison.Ordinal))
            Console.WriteLine(response);
        else
            Console.WriteLine($"Зашифрованный текст: {response}");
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
