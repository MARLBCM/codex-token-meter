# Codex Token Meter

[简体中文](README.md) · **English**

See how many tokens your current Codex chat has used, how fast the model is generating output, and what that usage would cost at OpenAI API prices. This unofficial Windows utility places a small readout next to **Full access** or **完全访问**. Hover for a detailed breakdown without taking focus from the composer.

**[Download for Windows x64](https://github.com/MARLBCM/codex-token-meter/releases/latest/download/CodexTokenMeter.exe)** · [Releases and checksums](https://github.com/MARLBCM/codex-token-meter/releases/latest) · [Report a problem](https://github.com/MARLBCM/codex-token-meter/issues) · [MITNC-1.0 license](LICENSE)

![English overlay showing session tokens, output rates and estimated API costs](docs/preview.en.png)

*The preview uses synthetic data. [View the Chinese interface](docs/preview.png).*

## Quick start

You need Windows x64 with .NET Framework 4.8, the built-in Windows SQLite library, and the Codex desktop app with local chats.

1. Download `CodexTokenMeter.exe` from [Releases](https://github.com/MARLBCM/codex-token-meter/releases) or build it from source. Keep the file in a stable location.
2. Open a local Codex chat and run the executable. The overlay appears when the permission label is visible and has enough space to its right. Keep your existing permissions. You can use the tray icon if your label is unsupported.
3. Hover over the numbers for about 150 ms or click the green waveform icon in the notification area. The card shows token counts, cache hits, reasoning output, the effective context limit, and estimated costs for the chat, current turn and last call.
4. Right-click that icon to switch languages, choose a currency, use compact view, show only the current turn, pause the overlay or exit. Minimizing Codex keeps the meter alive. Closing its last main window closes the meter after about two seconds.

The executable is unsigned. To check the download, run `Get-FileHash .\CodexTokenMeter.exe -Algorithm SHA256` in the download folder and compare the result with `SHA256SUMS.txt` from the same release.

To upgrade, exit the meter from the tray, replace the executable and reopen it. Shortcuts using the same path keep working.

## Language, currency and pricing

Right-click the tray icon to change these preferences. The meter remembers them across restarts.

| Menu | What it does |
| --- | --- |
| Language / 语言 | Choose Follow Codex, English or 简体中文. Automatic mode starts with the Windows display language and switches when the meter recognizes a supported permission label. |
| Currency | Use the interface language and Windows region, or pick a currency. US English defaults to USD, UK English to GBP and mainland Chinese to CNY. A manual selection stays in place when you change languages. |
| API costs and rates → Cost breakdown | See uncached input, cache reads, cache writes, output and how many calls could be priced. |
| API costs and rates → Unreported tier | Use the current Codex configuration or choose Standard, Fast or Ultrafast for records with no tier. An explicit tier in a record always takes precedence. |
| API costs and rates → Refresh prices and FX now | Fetch new public rates. Separate options control automatic updates and cost visibility. |

The 21 supported currencies are USD, CNY, EUR, GBP, HKD, TWD, JPY, SGD, CAD, AUD, KRW, INR, CHF, NZD, BRL, MXN, THB, MYR, PHP, IDR and MOP.

### How the estimate works

**≈ marks an estimate at public API token prices.** For actual charges or subscription usage, check your provider's billing records. The estimate excludes tool fees, taxes, regional surcharges and negotiated discounts.

- Each request uses its own model and service tier. The meter subtracts cache reads and writes from total input, prices each category separately and adds the output cost. Reasoning is already included in output. Only the final display is rounded. [OpenAI API pricing](https://developers.openai.com/api/docs/pricing/)
- Where long-context pricing applies, the request's input count includes cached tokens. Above the current threshold of 272,000 input tokens, the long rate applies to the entire call. The size of your model's context window and cumulative chat usage do not determine that rate.
- Cache writes use the recorded 30-minute or 12-hour lifetime. If only the write count is available, the estimate assumes 30 minutes. [Prompt caching](https://developers.openai.com/api/docs/guides/prompt-caching)
- When a record omits the tier, the meter reads the top-level `service_tier` in `config.toml`. It treats `priority` as Fast and defaults to Standard. The card flags assumed tiers. Updating prices or changing the fallback tier recalculates historical estimates. [Fast mode](https://developers.openai.com/api/docs/guides/fast-mode)
- The meter sums USD amounts first and converts the result with a dated [Frankfurter](https://frankfurter.dev/) reference rate. Changing currency leaves the USD total intact. A dash means a price is unavailable. An asterisk marks a partial estimate.

## Launch with Codex

Create a Windows shortcut to the executable and append a space and `--launch-codex` to the target. Replace the path below with your actual location.

```text
"C:\Apps\CodexTokenMeter\CodexTokenMeter.exe" --launch-codex
```

Use this shortcut to launch the desktop app and attach the meter when the main window opens. It uses the registered Windows app ID. Only one instance runs, and the shortcut adds no Windows sign-in startup entry.

To keep your existing launcher, you can alternatively use a [Codex SessionStart hook](https://learn.chatgpt.com/docs/hooks). Merge the following entry into your existing `hooks.json`, retain any other hooks, and change the path to match your installation.

```json
{
  "hooks": {
    "SessionStart": [
      {
        "matcher": "^(startup|resume|fork|clear)$",
        "hooks": [
          {
            "type": "command",
            "command": "\"C:\\Apps\\CodexTokenMeter\\CodexTokenMeter.exe\" --codex-session",
            "async": true,
            "timeout": 5
          }
        ]
      }
    ]
  }
}
```

Review the command and trust it in Codex before use. This entry starts the meter when you start, resume, fork or clear a local chat. Opening only the home screen does not trigger a session hook. To uninstall, remove the hook and shortcuts you added, exit the meter and delete the executable.

## Reading the numbers

| Field | Meaning |
| --- | --- |
| Session tokens | The cumulative total reported for the active chat, with the local index as a fallback. Cached input is part of input. Reasoning is part of output. Repeated context can make the total exceed the context window. |
| This turn Δ | Only the current turn's usage and cost. The average still covers the entire chat. |
| Output rate | Recent output tokens divided by their generation time, using up to four samples in a 20-second window. The unit is tokens per second (t/s). Idle shows 0. A dash indicates insufficient data. |
| Session average | Total timed output divided by total measured generation time. It excludes gaps between turns and identifiable waits for tools. Network and initial response latency may still be included. |
| Last call / context limit | The last request's token total and the effective window reported by Codex. The limit can change before the next usage report arrives. |

Codex reports usage in batches. Numbers can pause during long responses until a new usage record arrives.

## Privacy and connectivity

- The meter opens local Codex data read-only under `CODEX_HOME` or the user's `.codex` directory. It reads the active chat from `.codex-global-state.sqlite`, indexes and turn status from `state_*.sqlite` and `thread_history_*.sqlite`, and token, model, tier and timing fields from local chat logs.
- On a chat switch, the meter shows the indexed total first and fills in details in the background. It keeps reading positions for the six most recent chats in memory.
- While Codex is in front, the meter matches the orange label and plus sign in a narrow strip at the bottom of the window. Its independent overlay lets mouse clicks pass through. If the row gets too narrow, fields shorten or move to the details view.
- No API key is required. The meter never uploads chats, model identifiers, settings or usage. It does not save captures, record keystrokes or read your clipboard. The optional `--diagnostics` switch exposes temporary local status data, including a short chat ID prefix, through a memory map. It is off by default.
- By default, the meter fetches the [OpenAI price table](https://developers.openai.com/api/docs/pricing.md) and [Frankfurter exchange rates](https://frankfurter.dev/) on first use and every 24 hours while running. Every installation makes the same two HTTPS requests. Failed updates retain the latest validated data or the bundled snapshot and retry after an hour. No update service remains after exit.
- Preferences and rates live in `%LOCALAPPDATA%\CodexTokenMeter`. To start offline from the very first launch, add a line containing `sync=off` to `billing.txt` in that directory before starting the meter. Manual refresh remains available.

Local data access was verified with OpenAI.Codex 26.1218.6710.0 in Simplified Chinese. English label tests cover multiple fonts, themes and scaling factors using synthetic samples. Cloud chats, remote tasks, other languages and different permission labels may lack a usable overlay. Client updates may change the local format or layout.

## Build and test

Run the following in PowerShell at the root of the extracted source on x64 Windows. The build uses the system .NET Framework compiler and requires no NuGet restore.

```powershell
.\build.ps1 -Test
```

The output is `bin\CodexTokenMeter.exe`. Tests also generate `bin\HoverExample.en.png` and `bin\HoverExample.png`. Omit `-Test` to build only the program.

The test suite uses synthetic chats, isolated databases, local test windows and the dated rate snapshots in `data`. It runs offline. The optional `-ImeFixture` parameter accepts a local test image for input method candidate overlap checks. Keep personal screenshots, logs and configuration files out of the repository.

## Command-line options

| Option | Behavior |
| --- | --- |
| No arguments | Attach to an open Codex window or show details if the meter is already running. |
| `--launch-codex` | Activate the desktop app and wait for its main window. |
| `--follow-codex` | Wait up to 45 seconds for the host without launching it. |
| `--codex-session` | Start from a SessionStart hook when a desktop host is available. |
| `--exit` | Close the meter in the current Windows session and leave Codex running. |

## License

Copyright (c) 2026 MARLBCM

This project uses the source-available [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE), identified by `LicenseRef-MITNC-1.0`. Section 2 excludes Anthropic, PBC, its affiliates and the other parties defined there. It also addresses independent third parties using their own tools.

Retain the copyright, permission notice and exclusions when redistributing this work. The complete license is embedded in the program and available under **View license** in the tray menu. See the [license text](LICENSE) for full terms and the [upstream template](https://github.com/the-shop/mitnc) for background.
