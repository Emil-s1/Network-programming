using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;

var port = 5000;
var maxRequests = 10;
var period = TimeSpan.FromHours(1);

Console.Write("Порт сервера [5000]: ");
if (int.TryParse(Console.ReadLine(), out var inputPort) && inputPort is > 0 and <= 65535)
    port = inputPort;

Console.Write("Максимум запросов от клиента за час [10]: ");
if (int.TryParse(Console.ReadLine(), out var inputLimit) && inputLimit > 0)
    maxRequests = inputLimit;

var limiter = new RequestLimiter(maxRequests, period);
var listener = new TcpListener(IPAddress.Any, port);
listener.Start();

Console.WriteLine($"Сервер рецептов запущен. Порт: {port}");
Console.WriteLine($"Лимит: {maxRequests} запросов за {period.TotalMinutes:0} минут на IP-адрес.");
Console.WriteLine("Для остановки нажмите Ctrl+C.");

while (true)
{
    var client = await listener.AcceptTcpClientAsync();
    _ = Task.Run(() => HandleClientAsync(client, limiter));
}

static async Task HandleClientAsync(TcpClient client, RequestLimiter limiter)
{
    using (client)
    using (var stream = client.GetStream())
    using (var reader = new StreamReader(stream, Encoding.UTF8))
    using (var writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true })
    {
        var address = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "unknown";
        Console.WriteLine($"Подключение: {address} [{DateTime.Now:yyyy-MM-dd HH:mm:ss}]");

        try
        {
            await writer.WriteLineAsync("OK Подключение установлено. Отправляйте продукты через запятую. Для выхода введите exit.");

            while (true)
            {
                var request = await reader.ReadLineAsync();
                if (request is null || request.Equals("exit", StringComparison.OrdinalIgnoreCase))
                    break;

                var check = limiter.TryRegister(address, out var remaining, out var retryAfter);
                if (!check)
                {
                    await writer.WriteLineAsync($"LIMIT Превышен лимит запросов. Повторите через {Math.Ceiling(retryAfter.TotalMinutes):0} мин.");
                    break;
                }

                var products = request.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (products.Length == 0)
                {
                    await writer.WriteLineAsync("ERROR Укажите хотя бы один продукт.");
                    continue;
                }

                var matches = RecipeBook.Find(products);
                var response = RecipeBook.Format(matches, remaining);
                await writer.WriteLineAsync(response);

                Console.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {address}: {request.Replace('|', '/')}");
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
            Console.WriteLine($"Отключение: {address} [{DateTime.Now:yyyy-MM-dd HH:mm:ss}]");
        }
    }
}

sealed class RequestLimiter
{
    private readonly int _limit;
    private readonly TimeSpan _period;
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _requests = new();

    public RequestLimiter(int limit, TimeSpan period)
    {
        _limit = limit;
        _period = period;
    }

    public bool TryRegister(string clientId, out int remaining, out TimeSpan retryAfter)
    {
        var queue = _requests.GetOrAdd(clientId, _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            var now = DateTimeOffset.UtcNow;
            while (queue.Count > 0 && now - queue.Peek() >= _period)
                queue.Dequeue();

            if (queue.Count >= _limit)
            {
                remaining = 0;
                retryAfter = _period - (now - queue.Peek());
                return false;
            }

            queue.Enqueue(now);
            remaining = _limit - queue.Count;
            retryAfter = TimeSpan.Zero;
            return true;
        }
    }
}

static class RecipeBook
{
    private sealed record Recipe(string Name, string Ingredients, string Instructions, string[] Products);

    private static readonly Recipe[] Recipes =
    [
        new("Омлет", "яйца, молоко, соль, масло", "Взбейте яйца с молоком и солью. Обжарьте на сковороде с маслом.", ["яйца", "молоко", "соль", "масло"]),
        new("Блины", "молоко, яйца, мука, сахар", "Смешайте ингредиенты до однородного теста. Выпекайте тонкие блины на сковороде.", ["молоко", "яйца", "мука", "сахар"]),
        new("Овощной салат", "помидоры, огурцы, лук, соль", "Нарежьте овощи, смешайте и добавьте соль по вкусу.", ["помидоры", "огурцы", "лук", "соль"]),
        new("Паста с сыром", "макароны, сыр, масло, соль", "Отварите макароны. Добавьте масло и натёртый сыр.", ["макароны", "сыр", "масло", "соль"]),
        new("Картофельное пюре", "картофель, молоко, масло, соль", "Отварите картофель, разомните и добавьте подогретое молоко, масло и соль.", ["картофель", "молоко", "масло", "соль"]),
        new("Сырники", "творог, яйцо, мука, сахар", "Смешайте творог с яйцом, мукой и сахаром. Сформируйте сырники и обжарьте.", ["творог", "яйцо", "мука", "сахар"]),
        new("Куриный суп", "курица, картофель, морковь, лук, соль", "Сварите курицу, добавьте нарезанные овощи и варите до готовности.", ["курица", "картофель", "морковь", "лук", "соль"]),
        new("Гренки", "хлеб, яйцо, молоко, масло", "Обмакните хлеб в смесь яйца и молока. Обжарьте с двух сторон.", ["хлеб", "яйцо", "молоко", "масло"])
    ];

    public static List<Recipe> Find(string[] requested)
    {
        return Recipes
            .Where(recipe => requested.All(product => recipe.Products.Contains(product, StringComparer.OrdinalIgnoreCase)))
            .ToList();
    }

    public static string Format(List<Recipe> recipes, int remaining)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"RESULT Осталось запросов в текущем часовом окне: {remaining}");

        if (recipes.Count == 0)
        {
            builder.Append("Рецепты с указанным набором продуктов не найдены.");
            return builder.ToString().TrimEnd();
        }

        foreach (var recipe in recipes)
        {
            builder.AppendLine($"Название: {recipe.Name}");
            builder.AppendLine($"Продукты: {recipe.Ingredients}");
            builder.AppendLine($"Приготовление: {recipe.Instructions}");
            builder.AppendLine("---");
        }

        return builder.ToString().TrimEnd();
    }
}
