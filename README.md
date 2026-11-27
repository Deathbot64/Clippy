# Clippy (Ollama fork)

A fork of [Clippy by FireCube](https://github.com/FireCubeStudios/Clippy) (not by Microsoft) that brings Clippit back to your Windows desktop, powered by **your own self-hosted [Ollama](https://ollama.com) server** instead of OpenAI. No API key, no cloud account: chats go straight from this app to the Ollama address you configure.

Clippy can be pinned to the screen for quick access to chat or just be left for nostalgia.

## What's different from upstream

- `OllamaChatService` implements `IChatService` using Ollama's native `/api/chat` endpoint with token streaming.
- **Settings → Ollama Server**: server address, model name, optional bearer token (for an authenticating reverse proxy), and a *Test connection* button that lists the models installed on the server.
- Errors (server down, model not installed, bad token) are shown in Clippy's speech bubble instead of a blank message.
- Finished replies are now stored in the chat history, so the model can see its own earlier answers in a multi-turn conversation.
- Removed references to code missing from the upstream repo (`ChatService`, `Clippy.Tray.TrayFlyoutWindow`) so the solution is self-contained.
- **Multi-monitor:** Clippy can live on any monitor. Right-click Clippy → **Move to next monitor**, or pick one in **Settings → Display**. The choice is remembered, and positioning/DPI are computed per monitor.
- **Drag Clippy anywhere:** press and drag Clippy to move him (and the chat) to any spot on any monitor. The spot is remembered; right-click → **Reset position** puts him back in the default corner.
- **Optional web search** through your own SearXNG instance (Settings → Web search, or right-click Clippy → Web search).
- Package identity changed to `Clippy.OllamaFork` so it doesn't clash with the Store build of the original app.

## Setup

### 1. Ollama server

```sh
ollama pull llama3.2        # or any chat model you prefer
```

By default Ollama only listens on `127.0.0.1`. To reach it from another PC, set `OLLAMA_HOST=0.0.0.0` on the server (and allow port `11434` through its firewall), then restart Ollama. Ollama has **no built-in authentication**: only expose it on a trusted network or behind a reverse proxy/VPN.

### 2. Build the app

Requirements: Windows 10 (1903+) / 11, .NET 9 SDK, and Visual Studio 2022 or newer with these installed via the **Visual Studio Installer → Modify**:

- Workload **.NET desktop development**
- Workload **Windows application development** (named **Universal Windows Platform development** in VS 2022), or at least these individual components: **MSIX Packaging Tools**, **Windows App SDK C# Templates**, and a **Windows 11 SDK (10.0.22621 or newer)**

If the build fails with *"The Microsoft.Build.Packaging.Pri.Tasks.ExpandPriContent task could not be loaded"*, those packaging components are missing.

1. Open `Clippy.sln`.
2. Pick a platform (x64 / ARM64 / x86) and run (F5).
3. Open **Settings** (from Clippy's menu), expand **Ollama connection**, enter your server address (e.g. `http://192.168.1.50:11434`) and model name, and press **Test connection**.

### Notes

- The first reply after the model has been idle can be slow while Ollama loads it into memory.
- Reasoning models (e.g. `qwen3`, `deepseek-r1`) think before answering; Clippy ignores the thinking output, so the bubble stays empty until the answer starts.
- Only send a bearer token over `https://`.

## Web search (optional, SearXNG)

With web search on, each message is searched on your own [SearXNG](https://docs.searxng.org) instance. The top 5 results are appended to *that request only* (they are not saved in the chat history) and the model is asked to use them and cite URLs. It works with any Ollama model. If the search fails, Clippy still answers and tells you live results were unavailable.

SearXNG only serves JSON when you enable it, otherwise it answers HTTP 403. In its `settings.yml`:

```yaml
search:
  formats:
    - html
    - json
```

Restart SearXNG, enter its address under **Settings → SearXNG server** and press **Test search**. If you still get 403/429, SearXNG's limiter / bot protection may be blocking requests: disable it for your LAN (`server.limiter: false`) or allow-list this PC.

Messages shorter than 3 or longer than 400 characters are not searched (chit-chat and pasted text).

## Architecture

- `CubeKit.UI` - GlowUI controls and helpers
- `Clippy.Core` - chat logic and view models: `IChatService`, `OllamaChatService`, settings/key interfaces
- `Clippy` - the WinUI 3 app: windows, message UI, settings

## Credits & license

Original app © FireCubeStudios 2023, released under the MIT license (see `LICENSE.txt`). This fork keeps that license; the MIT copyright notice must stay with any copy of the code.
