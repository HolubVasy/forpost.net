namespace ForPost.HealthAgent;

/// <summary>Where a finished report goes.</summary>
public interface IReportSink
{
    Task SendAsync(string text, CancellationToken cancellationToken);
}

/// <summary>
/// Dry run: the report is printed, nothing leaves the machine.
/// </summary>
public sealed class ConsoleSink : IReportSink
{
    public Task SendAsync(string text, CancellationToken cancellationToken)
    {
        Console.WriteLine(text);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Sends the report to one Telegram chat through the Bot API.
/// </summary>
public sealed class TelegramSink(
    HttpClient http,
    string botToken,
    string chatId
) : IReportSink
{
    public async Task SendAsync(
        string text,
        CancellationToken cancellationToken
    )
    {
        var form = new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["chat_id"] = chatId,
                ["text"] = text,
                ["disable_web_page_preview"] = "true",
            }
        );
        using var response = await http.PostAsync(
            $"https://api.telegram.org/bot{botToken}/sendMessage",
            form,
            cancellationToken
        );
        response.EnsureSuccessStatusCode();
    }
}
