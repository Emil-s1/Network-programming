using System.Net;
using System.Net.Sockets;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;
var port = 5000;

Console.Write("Порт сервера [5000]: ");
if (int.TryParse(Console.ReadLine(), out var selectedPort) && selectedPort is > 0 and <= 65535)
    port = selectedPort;

var listener = new TcpListener(IPAddress.Any, port);
listener.Start();

Console.WriteLine($"Сервер запущен. Порт: {port}");
Console.WriteLine("Для остановки нажмите Ctrl+C.");

while (true)
{
    var tcpClient = await listener.AcceptTcpClientAsync();
    _ = Task.Run(() => ProcessClientAsync(tcpClient));
}

static async Task ProcessClientAsync(TcpClient client)
{
    using (client)
    using (var stream = client.GetStream())
    using (var reader = new StreamReader(stream, Encoding.UTF8))
    using (var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true })
    {
        var remote = client.Client.RemoteEndPoint?.ToString() ?? "unknown";

        try
        {
            while (true)
            {
                var shiftLine = await reader.ReadLineAsync();
                if (shiftLine is null)
                    break;

                if (!int.TryParse(shiftLine, out var shift))
                {
                    await writer.WriteLineAsync("ERROR Некорректный сдвиг.");
                    continue;
                }

                var originalText = await reader.ReadLineAsync();
                if (originalText is null)
                    break;

                var encryptedText = CaesarCipher.Encrypt(originalText, shift);
                await writer.WriteLineAsync(encryptedText);
                await WriteLogAsync(remote, shift, originalText, encryptedText);
            }
        }
        catch (IOException)
        {
        }
        catch (SocketException)
        {
        }
    }
}

static async Task WriteLogAsync(string remote, int shift, string original, string encrypted)
{
    var safeOriginal = original.Replace("\r", "\\r").Replace("\n", "\\n");
    var safeEncrypted = encrypted.Replace("\r", "\\r").Replace("\n", "\\n");
    var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Клиент: {remote} | Сдвиг: {shift} | Получено: {safeOriginal} | Зашифровано: {safeEncrypted}{Environment.NewLine}";

    await using var fileLock = new FileStream("server.log", FileMode.Append, FileAccess.Write, FileShare.Read);
    var bytes = Encoding.UTF8.GetBytes(line);
    await fileLock.WriteAsync(bytes);
}

static class CaesarCipher
{
    private const string RussianLower = "абвгдеёжзийклмнопрстуфхцчшщъыьэюя";
    private const string RussianUpper = "АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯ";
    private const string EnglishLower = "abcdefghijklmnopqrstuvwxyz";
    private const string EnglishUpper = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    public static string Encrypt(string text, int shift)
    {
        var result = new StringBuilder(text.Length);

        foreach (var character in text)
        {
            if (TryShift(character, RussianLower, shift, out var shifted) ||
                TryShift(character, RussianUpper, shift, out shifted) ||
                TryShift(character, EnglishLower, shift, out shifted) ||
                TryShift(character, EnglishUpper, shift, out shifted))
            {
                result.Append(shifted);
            }
            else
            {
                result.Append(character);
            }
        }

        return result.ToString();
    }

    private static bool TryShift(char character, string alphabet, int shift, out char shifted)
    {
        var index = alphabet.IndexOf(character);
        if (index < 0)
        {
            shifted = character;
            return false;
        }

        var normalizedShift = ((shift % alphabet.Length) + alphabet.Length) % alphabet.Length;
        shifted = alphabet[(index + normalizedShift) % alphabet.Length];
        return true;
    }
}
