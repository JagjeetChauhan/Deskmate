# DeskMate architecture and request flow

This guide describes the architecture in the current codebase. It distinguishes implemented behavior from features that the UI sketches but does not yet implement.

## 1. What DeskMate is

DeskMate is a Windows desktop chat client with two .NET applications:

| Part | Technology | Responsibility |
| --- | --- | --- |
| Desktop client | WPF, .NET Framework 4.6.2 | Draws the chat window, accepts a prompt, displays messages, and calls the local service. |
| Local service | ASP.NET Core minimal API, .NET 10 | Receives the prompt, configures and calls the Copilot SDK, and returns Gemini's reply. |
| Agent runtime | Microsoft Copilot SDK 2.0.6, spawned over stdio | Hosts the SDK runtime and carries session requests and events. |
| Model provider | Google Gemini BYOK | Generates the response using the user's Google AI Studio API key. |

The two application projects share the solution, but they target different frameworks. The older WPF framework does not reference the modern service or Copilot SDK directly. They communicate over HTTP on the same computer.

## 2. High-level component diagram

```mermaid
flowchart LR
    U[User]
    subgraph PC[Windows laptop]
        WPF[DeskMate.Desktop\nWPF / .NET Framework 4.6.2]
        API[DeskMate.Service\nASP.NET Core / .NET 10]
        SDK[Microsoft Copilot SDK\nMode: Empty]
        RT[Copilot runtime\nspawned stdio process]
        SECRET[.NET User Secrets\nGemini API key]
        STATE[Local AppData\nSDK runtime state]
    end
    GOOGLE[Google Gemini API\nInteractions endpoint]

    U --> WPF
    WPF -->|POST /chat\nJSON: message| API
    API --> SECRET
    API --> SDK
    SDK --> RT
    RT -->|Gemini request with key| GOOGLE
    GOOGLE -->|model response| RT
    RT --> SDK
    SDK --> API
    API -->|JSON: reply| WPF
    SDK --> STATE
```

The API binds to `127.0.0.1:5280`, which is the IPv4 loopback interface. It is intended for the desktop client on this computer, not as a public web service.

## 3. Why there are two applications

The WPF application targets .NET Framework 4.6.2 to meet the desktop target. The Copilot SDK is hosted by the separate .NET 10 service, where its supported SDK, runtime, provider configuration, and secret access are available. This boundary also keeps the Gemini key in the service process instead of sending it to the WPF UI.

```mermaid
flowchart TD
    WPF[Legacy-compatible WPF app\n.NET Framework 4.6.2]
    HTTP[Local HTTP boundary\n127.0.0.1:5280]
    SVC[Modern service\n.NET 10]
    COPILOT[Copilot SDK and native runtime]
    MODEL[Gemini BYOK]

    WPF -->|Plain JSON request and response| HTTP
    HTTP --> SVC
    SVC --> COPILOT
    COPILOT --> MODEL
    MODEL --> COPILOT
    COPILOT --> SVC
    SVC --> HTTP
    HTTP --> WPF
```

## 4. Startup flow

Visual Studio starts the service and WPF client as separate projects. The service must be running before the desktop client sends a chat request.

```mermaid
flowchart TD
    A[Start DeskMate.Service]
    B[Build ASP.NET Core host]
    C[Bind to 127.0.0.1:5280]
    D[Create SDK state directory in Local AppData]
    E[Map GET /health and POST /chat]
    F[Service ready]
    G[Start DeskMate.Desktop]
    H[Create WPF MainWindow]
    I[User can enter a prompt]

    A --> B --> C --> D --> E --> F
    G --> H --> I
    F -. service needs to be ready .-> I
```

The log message saying that no MVC action descriptors were found is informational in this app: `/health` and `/chat` are minimal API endpoints, not MVC controller actions.

## 5. One chat request, end to end

The WPF client serializes one prompt as JSON, posts it to `/chat`, and waits for a JSON response. The service loads the Gemini key from configuration, starts an SDK client, creates a session, and waits for the model reply.

```mermaid
sequenceDiagram
    actor User
    participant UI as WPF MainWindow
    participant API as DeskMate.Service
    participant Config as .NET User Secrets
    participant SDK as Copilot SDK
    participant Runtime as Copilot runtime
    participant Gemini as Google Gemini API

    User->>UI: Type prompt and press Enter / Send
    UI->>UI: Add user bubble and "Thinking…" bubble
    UI->>API: POST /chat { "message": "…" }
    API->>API: Reject empty message
    API->>Config: Read Gemini:ApiKey and optional Gemini:Model
    Config-->>API: API key / model setting
    API->>SDK: Create client in Empty mode
    SDK->>Runtime: Start spawned stdio runtime
    API->>SDK: Create session with Gemini provider and empty tool allowlist
    API->>SDK: SendAndWaitAsync(prompt)
    SDK->>Runtime: Route prompt to the configured model
    Runtime->>Gemini: Interactions API request with x-goog-api-key
    Gemini-->>Runtime: Generated response
    Runtime-->>SDK: Assistant message / completion
    SDK-->>API: Completed response
    API-->>UI: HTTP 200 { "reply": "…" }
    UI->>UI: Replace "Thinking…" with assistant reply
```

The service currently creates and disposes a client and session inside each `POST /chat` request. This keeps the first implementation simple, but it means each submitted prompt is sent as a separate model session.

## 6. Gemini provider setup

The provider configuration is created by the service for each request:

1. `Gemini:ApiKey` is read from ASP.NET Core configuration. During local development it is supplied through .NET User Secrets, outside the repository.
2. `Gemini:Model` can override the default model. The current default is `gemini-3.5-flash-lite`.
3. The provider type is `google`, with base URL `https://generativelanguage.googleapis.com/v1beta`.
4. The Copilot SDK's Google provider uses Google's Gemini Interactions API. This provider is marked experimental by the SDK.
5. GitHub Copilot inference is disabled for the session, and the SDK tool allowlist is explicitly empty.

```mermaid
flowchart LR
    A[ASP.NET configuration]
    B{Gemini:ApiKey present?}
    C[Return 503\nconfiguration error]
    D[Read Gemini:Model]
    E{Model override exists?}
    F[Use override]
    G[Use gemini-3.5-flash-lite]
    H[Configure Google BYOK provider]
    I[Disable Copilot inference]
    J[Set AvailableTools to empty]
    K[Create session and send prompt]

    A --> B
    B -- No --> C
    B -- Yes --> D --> E
    E -- Yes --> F --> H
    E -- No --> G --> H
    H --> I --> J --> K
```

## 7. Secret and local data flow

The Gemini API key belongs to the service, not the desktop app. The request from WPF contains only the message text. The service does not put the API key in the HTTP response or source code.

```mermaid
flowchart TD
    KEY[Gemini API key]
    USERSECRET[.NET User Secrets\nlocal development configuration]
    SERVICE[DeskMate.Service process]
    SESSION[Copilot SDK session provider config]
    GEMINI[Gemini API request]
    DESKTOP[WPF client]
    REQUEST[JSON containing only message]

    KEY --> USERSECRET --> SERVICE --> SESSION --> GEMINI
    DESKTOP --> REQUEST --> SERVICE
    REQUEST -. does not contain the API key .-> SESSION
```

User Secrets keeps the development secret outside the repository. It is a local-development configuration mechanism, not a complete production secret-management system. Do not paste the key into chat, source files, screenshots, or a committed settings file.

The Copilot SDK runtime's local state directory is `%LOCALAPPDATA%\DeskMate\Copilot`. It is separate from the Gemini API key and from the WPF message display.

## 8. Request validation and error paths

```mermaid
flowchart TD
    A[POST /chat]
    B{Message blank?}
    C[400 Bad Request]
    D{Gemini key configured?}
    E[503 Service Unavailable\nsetup message]
    F[Create SDK client and session]
    G[Send prompt and wait up to SDK timeout]
    H{Assistant reply received?}
    I[200 OK with reply JSON]
    J[502 Problem Details\nlog exception]
    K[WPF displays error in assistant bubble]

    A --> B
    B -- Yes --> C --> K
    B -- No --> D
    D -- No --> E --> K
    D -- Yes --> F --> G --> H
    H -- Yes --> I
    H -- No / exception / timeout --> J --> K
```

Current service errors use HTTP `ProblemDetails` with status 502 for SDK/model errors. The desktop client shows the returned error text inside the reply bubble. The service also logs SDK session errors and request exceptions. A request can time out even if the key is present, for example if the runtime, provider, or network does not return a completed response in time.

## 9. What is implemented and what is still a sketch

The UI visually includes a recent-conversation list and a New Chat button, but those elements are not backed by conversation storage yet.

```mermaid
flowchart LR
    A[Prompt visible in WPF message panel]
    B[Only current prompt sent to service]
    C[New SDK client and new session]
    D[One response returned]
    E[Prompt and response remain in window memory]
    F[Close app]
    G[Message panel is lost]

    A --> B --> C --> D --> E --> F --> G
```

Current behavior and boundaries:

- **Implemented:** a WPF chat window, prompt entry, user and assistant bubbles, local HTTP request, Gemini BYOK provider, model setting, local SDK runtime state, and basic error display.
- **Not implemented yet:** database or file-backed conversation history, conversation IDs, restoring chats on launch, and sending earlier turns as context to Gemini.
- **Not implemented yet:** streaming tokens, stop and retry controls, persistent conversation list behavior, and provider selection in the UI.
- **Tool access:** `AvailableTools` is explicitly empty, so this version is plain text chat without agent tools.
- **Per-message sessions:** each HTTP request creates a fresh SDK session. Messages already shown in the WPF window are not sent as context on the next request. Therefore, the model does not currently remember earlier turns in that window.
- **New Chat:** clears the message panel; it does not create or save a conversation record.

These are useful next steps if the goal is a full multi-turn chat application: add a conversation ID to the HTTP contract, keep or resume an SDK session for that ID, persist the conversation index and display history, then implement streaming and cancellation deliberately.

## 10. Presentation-ready explanation

> “DeskMate is a Windows WPF application targeting .NET Framework 4.6.2. Because the Copilot SDK needs a modern .NET environment, I run it in a separate .NET 10 ASP.NET Core service. The WPF app sends prompts to that service over loopback HTTP. The service configures the Copilot SDK in safe Empty mode with no tools enabled, then routes inference to Gemini using my own API key from local .NET User Secrets. The response returns to the WPF chat window. This split preserves the legacy desktop target while isolating the SDK and model key in the modern service.”

