using Microsoft.Copilot;
using System.IO;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:5280");
var copilotDataDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "DeskMate",
    "Copilot");
Directory.CreateDirectory(copilotDataDirectory);

var app = builder.Build();
app.MapGet("/health", () => Results.Ok(new { status = "ready" }));
app.MapPost("/chat", async Task<IResult> (ChatRequest request, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(request.Message))
        return Results.BadRequest(new { error = "Message is required." });

    var geminiApiKey = app.Configuration["Gemini:ApiKey"];
    if (string.IsNullOrWhiteSpace(geminiApiKey))
        return Results.Problem("Gemini API key is not configured. Add Gemini:ApiKey to DeskMate.Service user secrets.", statusCode: 503);

    try
    {
        var runtime = RuntimeConnection.ForSpawnedStdio();
        runtime.BaseDirectory = copilotDataDirectory;
        await using var client = new CopilotClient(new CopilotClientOptions
        {
            Mode = CopilotClientMode.Empty,
            Runtime = runtime
        });
        await client.StartAsync();
        #pragma warning disable MCPSDK001 // Named BYOK providers are experimental in the Copilot SDK.
        await using var session = await client.CreateSessionAsync(new CreateSessionOptions
        {
            Model = app.Configuration["Gemini:Model"] ?? "gemini-3.5-flash-lite",
            Tools = new SessionToolOptions
            {
                AvailableTools = new ToolSet()
            },
            GitHub = new SessionGitHubOptions
            {
                Capi = new CapiSessionOptions { Enabled = false }
            },
            Inference = new SessionInferenceOptions
            {
                DefaultProvider = "gemini",
                Providers =
                [
                    new NamedProviderConfig
                    {
                        Name = "gemini",
                        Type = "google",
                        BaseUrl = "https://generativelanguage.googleapis.com/v1beta",
                        ApiKey = geminiApiKey
                    }
                ]
            }
        });
        #pragma warning restore MCPSDK001
        using var sessionErrorLog = session.On<SessionErrorEvent>(evt =>
            app.Logger.LogError("Copilot session error: {Error}", evt.Data?.Message ?? "Unknown session error"));
        var responseTask = session.SendAndWaitAsync(new MessageOptions { Prompt = request.Message });
        var response = await responseTask.WaitAsync(TimeSpan.FromSeconds(90), cancellationToken);
        return Results.Ok(new { reply = response?.Data.Content ?? string.Empty });
    }
    catch (Exception exception)
    {
        app.Logger.LogError(exception, "Copilot request failed");
        return Results.Problem("The Copilot request failed. Check service logs and SDK sign-in.", statusCode: 502);
    }
});

app.Run();

internal sealed record ChatRequest(string Message);
