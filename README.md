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

## Future development: agents and tools

Agents and tools are **not enabled in the current app**. The service runs Copilot SDK `Empty` mode and gives each session an empty `AvailableTools` allowlist. Keep that default until a specific capability has been designed and reviewed.

### Adding a named assistant

The Copilot SDK supports custom agent definitions with a name, description, instructions, and a tool list. Define these in the service when creating a session using `SessionAgentOptions.Definitions` and `CustomAgentConfig`. The SDK treats custom agents as specialized sub-agents that the parent agent can delegate to. If the UI should let the user choose “Email Assistant” or “Code Helper” directly, add an agent ID to the WPF request and have the service validate it against a fixed list of supported agent configurations. A client-provided string should never become an arbitrary prompt or tool policy.

```mermaid
flowchart LR
    User[User selects an assistant]
    UI[WPF sends message and agent ID]
    Service[Service checks ID against allowlist]
    Config[Service selects instructions and tools]
    Session[Copilot SDK creates session]
    Model[Gemini responds or delegates]
    UIReply[WPF displays result]

    User --> UI --> Service --> Config --> Session --> Model --> UIReply
```

### Adding a tool

A tool is a narrowly scoped function implemented by DeskMate, such as summarizing text already supplied in the prompt or looking up a document from an approved folder. Define the tool handler in the .NET service, give it a clear input schema and validate its arguments, then register it in `SessionToolOptions.Definitions`. Add only that tool to `Tools.AvailableTools`, for example with `new ToolSet().AddCustom("summarize_text")`. Add its name to an agent's `Tools` list only if that agent needs it. Avoid wildcard allowlists such as `custom:*` until there is a reviewed reason to expose every custom tool.

```mermaid
flowchart TD
    Prompt[User prompt]
    Agent[Agent decides whether a tool is needed]
    Filter{Tool is in session allowlist?}
    Deny[Tool is unavailable]
    Permission{Does the action need user approval?}
    Ask[Show approval request in WPF]
    Reject[Return a safe rejection]
    Handler[Service validates arguments and runs handler]
    Result[Tool result returned to agent]
    Reply[Agent writes final response]

    Prompt --> Agent --> Filter
    Filter -- No --> Deny --> Reply
    Filter -- Yes --> Permission
    Permission -- Yes --> Ask
    Ask -- Denied --> Reject --> Reply
    Ask -- Approved --> Handler
    Permission -- No, read-only and low risk --> Handler
    Handler --> Result --> Agent --> Reply
```

Before enabling tools that read files, write files, run commands, or access the network, add an explicit permission flow and limit the tool to the smallest necessary scope. Do not use automatic approval for destructive or broad host actions. Keep credentials in service-side secret storage; do not pass the Gemini key to a tool or include it in model-visible text.

### Suggested implementation order

1. Add a fixed agent catalog in the service, initially with a text-only `email-assistant`.
2. Send an optional agent ID from WPF and reject unknown IDs in the service.
3. Add one low-risk custom tool only when a real use case needs it; otherwise let the agent work with the user's prompt alone.
4. Add approval UI and permission handling before introducing file, shell, or network tools.
5. Add conversation IDs and session persistence so an agent can use prior turns; the current service creates a new session for every message.

The SDK references for future implementation are [custom agents and sub-agent orchestration](https://github.com/microsoft/copilot-sdk/blob/main/docs/features/custom-agents.md) and the [.NET SDK tools guide](https://github.com/microsoft/copilot-sdk/blob/main/dotnet/README.md#tools).
