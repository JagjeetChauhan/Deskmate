# DeskMate

DeskMate is a Windows WPF chat client backed by a local service that hosts the Microsoft Copilot SDK.

See [ARCHITECTURE.md](ARCHITECTURE.md) for the component diagrams, request flows, secret handling, current limitations, and a presentation-ready explanation.

## Projects

- `src/DeskMate.Desktop` — WPF client targeting .NET Framework 4.6.2.
- `src/DeskMate.Service` — local ASP.NET Core service targeting .NET 10 and referencing `Microsoft.Copilot.SDK`.

The desktop client calls the service at `http://127.0.0.1:5280`. The service exposes `GET /health` and `POST /chat`.

## Build prerequisites

- Visual Studio 2026 with the .NET desktop development workload and .NET Framework 4.6.2 targeting pack.
- .NET 10 SDK for the service (the Copilot SDK repository currently requires SDK 10+ for development).

## Gemini BYOK (local development)

The service uses the Copilot SDK's experimental Google provider with Gemini's Interactions API. No GitHub Copilot subscription or GitHub sign-in is needed for Gemini BYOK. The default model is `gemini-3.5-flash-lite`. Create an API key in [Google AI Studio](https://aistudio.google.com/app/apikey), then set it as a .NET user secret from the repository folder:

```powershell
dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY" --project .\src\DeskMate.Service\DeskMate.Service.csproj
```

User Secrets keeps the key outside the repository, but it is intended for local development rather than production secret management. Override the model with the `Gemini:Model` user secret if needed, and restart the service after changing secrets. To use the default model explicitly, run `dotnet user-secrets set "Gemini:Model" "gemini-3.5-flash-lite" --project .\src\DeskMate.Service\DeskMate.Service.csproj`.

Open `DeskMate.sln` in Visual Studio. Build the service and desktop projects separately or build the solution. Start `DeskMate.Service` before sending messages from the WPF client. The service starts the SDK in its empty mode so no agent tools are enabled by default.
