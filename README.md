# Clinica Dental Sonrisa - Telegram Bot

A .NET 10 console service that operates a Telegram bot for a dental clinic. It receives text messages from patients, generates a grounded natural-language answer with a Gemini-backed AI agent, synthesizes that answer into speech with Azure Cognitive Services, and replies with a Telegram voice note instead of plain text.

The project is intentionally small (three source files) so that the architecture and its trade-offs can be read end to end in a few minutes. This document explains not only what the code does, but why it is structured the way it is, so the reasoning can be reused or challenged in a code review.

## Table of contents

- [Overview](#overview)
- [Request flow](#request-flow)
- [Design decisions](#design-decisions)
- [Technology stack](#technology-stack)
- [Project structure](#project-structure)
- [Prerequisites](#prerequisites)
- [Configuration](#configuration)
- [Running locally](#running-locally)
- [Customizing the clinic's knowledge base](#customizing-the-clinics-knowledge-base)
- [Known limitations](#known-limitations)
- [Suggested next steps](#suggested-next-steps)
- [License](#license)

## Overview

The bot answers patient questions in Spanish about a single dental clinic (services, prices, schedule, location, staff, payment methods) using only the information provided in [`business-info.md`](business-info.md). It does not call any external clinic database or booking system; the entire knowledge base is a Markdown file loaded once at startup and injected into the AI agent's system prompt.

Every reply is delivered as a synthesized voice message, regardless of whether the incoming message was text or voice. This is a deliberate product choice (a more "human" and accessible channel for a clinic's patients), and it shapes several of the architectural decisions below.

## Request flow

```
Telegram user
    |  text message
    v
TelegramBotClient (long polling)
    |
    v
BotHandler.HandleUpdateAsync
    |  1. sends "recording voice" chat action
    |  2. agent.RunAsync(userText)
    v
AIAgent (Microsoft.Agents.AI, backed by Gemini via Microsoft.Extensions.AI)
    |  system prompt = fixed instructions + full contents of business-info.md
    v
responseText
    |
    v
VoiceService.GenerateAudioAsync (Azure Cognitive Services Speech, Ogg/Opus 48kHz mono)
    |
    v
BotHandler sends the resulting audio back as a Telegram voice note
```

Errors raised anywhere in that pipeline are caught in `BotHandler.HandleUpdateAsync` and turned into a generic Spanish-language apology sent as a text message, so a failure in the AI call or the speech synthesis never leaves the user without a response.

## Design decisions

The following choices are not obvious from the code alone and are worth understanding before extending the project.

**Context stuffing instead of retrieval-augmented generation (RAG).**
`business-info.md` is read once at startup and concatenated in full into the agent's system prompt (see `Program.cs`). There is no vector store, embedding step, or chunking. This is appropriate while the knowledge base is a single page of clinic information that fits comfortably inside the model's context window; it becomes the wrong approach once the knowledge base grows to multiple documents or needs per-request filtering (for example, per-branch pricing). At that point, replacing the direct file read with a retrieval step is the natural evolution and would not require changing the `AIAgent` abstraction.

**`Microsoft.Agents.AI` as the agent abstraction over `Microsoft.Extensions.AI`.**
The Gemini client (`Google.GenAI`) is adapted to `IChatClient` via `AsIChatClient(...)`, then wrapped in a `ChatClientAgent`. This keeps the rest of the codebase (`BotHandler`) decoupled from the specific model provider: swapping Gemini for another `IChatClient` implementation (OpenAI, Azure OpenAI, a local model) only touches the few lines in `Program.cs` that construct the client.

**Voice-only responses.**
`VoiceService` always synthesizes Ogg/Opus audio at 48kHz because that is the format Telegram expects for native voice notes (`SendVoice`). The chat action `RecordVoice` is sent before the AI call so the user sees a "recording audio" indicator in Telegram while the agent is thinking, which is a UX substitute for a typing indicator when every reply is audio.

**Long polling, not webhooks.**
`botClient.StartReceiving(...)` uses polling. This avoids requiring a public HTTPS endpoint, TLS certificate, and reverse proxy, which is the right trade-off for a single-instance console service. It does not scale horizontally (only one process can hold the polling connection) and is worth revisiting with a webhook-based ASP.NET Core host if the bot needs to run behind a load balancer or scale beyond one instance.

**Secrets are never stored in the repository.**
All credentials (Telegram bot token, Gemini API key, Azure Speech key) are resolved through .NET user-secrets (`UserSecretsId` in the `.csproj`) rather than `appsettings.json`. This is appropriate for local development; a production deployment should replace this configuration source with environment variables, Azure Key Vault, or an equivalent secrets manager, since user-secrets are stored unencrypted on the local machine and are not meant to ship with the application.

## Technology stack

| Concern | Package | Version |
|---|---|---|
| Runtime | .NET | 10.0 |
| Telegram integration | `Telegram.Bot` | 22.10.0.1 |
| LLM client (Gemini) | `Google.GenAI` | 1.6.2 |
| Chat abstraction | `Microsoft.Extensions.AI` / `Microsoft.Extensions.AI.Abstractions` | 10.5.0 |
| Agent abstraction | `Microsoft.Agents.AI` | 1.3.0 |
| Text-to-speech | `Microsoft.CognitiveServices.Speech` | 1.50.0 |
| Secrets (local dev) | `Microsoft.Extensions.Configuration.UserSecrets` | 10.0.8 |

## Project structure

```
ClinicaDentalSonrisa.TelegramBot/
|-- Program.cs                          Composition root: config, agent, bot startup
|-- Telegram/
|   `-- BotHandler.cs                   Telegram update handling and error handling
|-- Voice/
|   `-- VoiceService.cs                 Azure Speech text-to-speech synthesis
|-- business-info.md                    Clinic knowledge base injected into the system prompt
|-- docs/
|   `-- architecture.drawio             Architecture diagram (open with draw.io)
|-- ClinicaDentalSonrisa.TelegramBot.csproj
`-- ClinicaDentalSonrisa.TelegramBot.slnx
```

There is no dependency-injection container, options pattern, or logging framework in place; configuration is read directly from `IConfiguration` in `Program.cs` and passed through constructors. This is consistent with the project's current size and should be revisited (see [Suggested next steps](#suggested-next-steps)) before the codebase grows past a handful of classes.

## Prerequisites

- .NET SDK 10.0 or later
- A Telegram bot token, created via [@BotFather](https://t.me/BotFather)
- A Google AI Studio (Gemini) API key
- An Azure Cognitive Services Speech resource (key and region)

## Configuration

Secrets are supplied through .NET user-secrets, scoped to the `UserSecretsId` declared in `ClinicaDentalSonrisa.TelegramBot.csproj`. From the project directory, set each value with `dotnet user-secrets set`:

```bash
dotnet user-secrets set "Telegram:BotToken" "<telegram-bot-token>"
dotnet user-secrets set "Google:ApiKey" "<gemini-api-key>"
dotnet user-secrets set "Google:LanguageModel" "gemini-2.0-flash"
dotnet user-secrets set "Azure:SpeechKey" "<azure-speech-key>"
dotnet user-secrets set "Azure:SpeechRegion" "<azure-speech-region>"
dotnet user-secrets set "Azure:VoiceName" "es-EC-AndreaNeural"
```

| Key | Purpose |
|---|---|
| `Telegram:BotToken` | Authenticates the `TelegramBotClient` against the Telegram Bot API. |
| `Google:ApiKey` | Authenticates requests to the Gemini API through `Google.GenAI`. |
| `Google:LanguageModel` | Gemini model identifier passed to `AsIChatClient(...)`. |
| `Azure:SpeechKey` | Subscription key for the Azure Cognitive Services Speech resource. |
| `Azure:SpeechRegion` | Azure region of the Speech resource (for example, `eastus`). |
| `Azure:VoiceName` | Neural voice used for synthesis (for example, `es-EC-AndreaNeural`). |

All six values are read with the null-forgiving operator (`config["..."]!`) in `Program.cs`, so a missing key fails fast with a `NullReferenceException` at startup rather than a silent misconfiguration later.

## Running locally

```bash
dotnet restore
dotnet run
```

On successful startup the process prints the bot's username and blocks on `Console.ReadLine()`. Press Enter to cancel the polling loop and stop the process gracefully.

## Customizing the clinic's knowledge base

All business content answered by the bot lives in [`business-info.md`](business-info.md): services and prices, staff and schedules, location, payment methods, and contact details, plus a `Configuracion` section controlling currency and country, and an `Extras` section carrying free-form behavioral instructions for the agent (for example, suppressing repeated mentions of the clinic's name).

To adapt this bot to a different clinic or business, edit that file only; no code changes are required. The file is copied to the output directory on build (`CopyToOutputDirectory = Always` in the `.csproj`) and read fresh from disk on every process startup, so changes take effect on the next run.

## Known limitations

These are current, deliberate simplifications rather than defects, listed so they are not mistaken for oversights during review:

- Only `Message` updates with a non-null `Text` are handled; voice messages, images, documents, and edited messages are silently ignored (`BotHandler.HandleUpdateAsync`).
- There is no persistent conversation history: each `agent.RunAsync(userText)` call is stateless across turns, so the agent cannot refer back to earlier messages in the same chat.
- There is no logging framework; diagnostics go to `Console.WriteLine`, and a `TODO` in `BotHandler.HandleErrorAsync` marks the intended follow-up.
- There is no automated test project.
- Long polling limits the service to a single running instance.

## Suggested next steps

For a team taking this project past a proof of concept, the highest-leverage changes are, roughly in order:

1. Introduce a proper logging abstraction (`Microsoft.Extensions.Logging`) in place of `Console.WriteLine`, addressing the existing `TODO`.
2. Move configuration to the options pattern (`IOptions<T>`) and a host builder (`Microsoft.Extensions.Hosting`), which also unlocks dependency injection and a `BackgroundService` for the polling loop.
3. Add per-chat conversation state if multi-turn context becomes a product requirement.
4. Replace the plain-text credential lookups with validated startup configuration (fail with a clear message naming the missing key, instead of a `NullReferenceException`).
5. Add unit tests around `BotHandler` by extracting the Telegram and AI dependencies behind interfaces.
6. Revisit long polling versus webhooks if the service needs to scale horizontally or run in a container orchestrator with multiple replicas.

## License

Distributed under the MIT License. See [`LICENSE`](LICENSE) for the full text.
