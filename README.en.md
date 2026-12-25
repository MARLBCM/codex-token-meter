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

For the first install, run `Get-FileHash .\CodexTokenMeter.exe -Algorithm SHA256` in the download folder and compare the result with `SHA256SUMS.txt` from the same release. The update manifest carries a separate publisher signature. The EXE and optional pairing helper do not have Windows Authenticode signatures.

## Automatic updates

**Enabled by default starting with v1.4.0.** Older installations need one manual upgrade. Exit the old meter from the tray, replace `CodexTokenMeter.exe` in place and reopen it. Existing shortcuts, preferences and private sync pairings remain in place.

- While the meter runs, it checks the [latest stable release](https://github.com/MARLBCM/codex-token-meter/releases/latest) for a signed [update.json](https://github.com/MARLBCM/codex-token-meter/releases/latest/download/update.json) at startup when due and approximately once an hour thereafter. No GitHub login is needed. Drafts, pre-releases, same-version builds and downgrades are skipped.
- The public key is built into the meter. It verifies an RSA-PSS / SHA-256 signature, downloads the EXE from the matching release tag, and checks its size, SHA-256, product name and version. It never executes downloaded scripts. Missing or invalid signatures leave the installed version in place.
- Only the meter restarts. It saves a backup and attempts to restore the previous version if the new one cannot start. No Windows sign-in item or permanent update service is added.
- Right-click the tray icon and open **Updates** to check the current version, run a manual check and install, or turn automatic updates off. The meter retries network failures after about 15 minutes. A rollback delays automatic retries for 24 hours. Manual checks remain available.
- Keep the original filename in a writable folder on a local fixed drive. Run as a regular Windows user. Renamed, elevated or read-only installations require a manual update.

<a id="recall"></a>

## Optional private sync

**Chat and usage sync is off by default.** The standalone EXE works without pairing. This release includes no personal destination, credentials, chats or hosted backend. Sync requires a compatible owner-private Recall site. Authorize each Windows PC separately.

1. Open **Device sync** on your private site and copy its setup instructions into a local Codex chat on the new PC. Use the same account that owns the site.
2. Obtain [the executable](https://github.com/MARLBCM/codex-token-meter/releases/latest/download/CodexTokenMeter.exe), [Connect-Recall.ps1](https://github.com/MARLBCM/codex-token-meter/releases/latest/download/Connect-Recall.ps1) and [SHA256SUMS.txt](https://github.com/MARLBCM/codex-token-meter/releases/latest/download/SHA256SUMS.txt) from the same release. Verify both hashes before running the helper. You only need it for pairing.
3. Compare the 10-character device code under **Private sync** in the tray with the code shown on the site. Approve only the device you recognize. Never paste access tokens into chat.
4. Open Codex using the `--launch-codex` shortcut or a trusted SessionStart hook. The running meter checks for changes about every 15 seconds, retries after connection failures and catches up at next launch.

**Private sync** in the tray lets you sync now, pause, switch to usage only or disconnect the PC. Pausing the overlay does not pause synchronization. Revoke a device on the site to reject future writes. Disconnecting locally removes the dedicated credentials from Windows Credential Manager. Existing site copies remain until you remove them.

### What gets synced

- Only approved top-level local desktop chats, including archived chats, are eligible. The account and workspace scope limits new chats. Older unscoped records must be on the approved list. Newly unscoped records require a fresh list or manual import.
- With Q&A enabled, the meter sends visible questions, final answers and timestamps. It omits tool results, attachments, hidden instructions, reasoning traces and progress messages. Common secret patterns are masked. The filter cannot detect all sensitive information. Pause or switch to usage only before handling confidential chats.
- Usage is grouped by UTC+8 calendar day, model and service tier. It includes token counts, request counts, measured generation time, USD estimates and a CNY reference rate. Unpriced usage is counted and marked separately. These figures are independent of profile analytics and subscription charges.
- A stable conversation fingerprint prevents counting a copied thread twice. The site rejects duplicate, older or conflicting text updates. Removing a site copy blocks automatic recreation until you manually import it again. The 1.4 MB limit applies to extracted Q&A per chat. Larger chats can still report usage.
- This is one-way archival and reporting. The meter does not modify another PC's Codex database or resume running tasks.

### Pairing integration

Proceed only with explicit user authorization. Use Sites `get_site` to verify the exact production origin, sole owner and owner-only access. Page through `list_threads` in `history` mode for both regular and archived local Codex chats. Exclude remote hosts and child tasks. Start `Connect-Recall.ps1 -MeterPath <absolute EXE path>` in a terminal that supports hidden input. Wait for its ready prompt, then write a single UTF-8 JSON line over hidden standard input.

The fields are `url` (verified HTTPS origin), `authorization` (that site's private service credential), `name` (device name), `mode` (`visible-and-usage` or `usage-only`), `anchor` (current local thread ID) and `threadIds` (approved ID array). Keep this JSON and all credentials out of arguments, environment variables, logs, source, the clipboard, files and chat. Stop pairing if secure input or private service access is unavailable. Do not read Codex sign-in files.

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

Session and turn totals on the overlay use `K`, `M` or `B` for thousands, millions or billions, with at most one decimal place. Narrow layouts may round further. For example, a label of `1.3M tokens` expands to an exact count of `1,284,600` on hover or in the tray details. Cost estimates and sync use the original counts.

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
- Unpaired installations do not upload chats or usage. Paired installations send authorized data only to the chosen private site. Windows Credential Manager stores the connection for the current user on this machine. The local approval list contains fingerprints of authorized legacy chats. The meter does not store captures or raw chat copies, record keystrokes or read your clipboard. Optional `--diagnostics` is off by default and exposes temporary local status data through a memory map.
- By default, the meter fetches the [OpenAI price table](https://developers.openai.com/api/docs/pricing.md) and [Frankfurter exchange rates](https://frankfurter.dev/) on first use and every 24 hours while running. Every installation makes the same two HTTPS requests. Failed updates retain the latest validated data or the bundled snapshot and retry after an hour. No update service remains after exit.
- Preferences and rates live in `%LOCALAPPDATA%\CodexTokenMeter`. Software updates, price updates and private sync have separate controls. For offline operation, keep private sync unpaired or paused, set `sync=off` in `billing.txt` and set `auto=off` in `updates.txt`. Software updates contact GitHub and its release asset hosts without chat content, pairing credentials or usage data.

Local data access was verified with OpenAI.Codex 26.1218.6710.0 in Simplified Chinese. English label tests cover multiple fonts, themes and scaling factors using synthetic samples. Cloud chats, remote tasks, other languages and different permission labels may lack a usable overlay. Client updates may change the local format or layout.

## Build and test

Run the following in PowerShell at the root of the extracted source on x64 Windows. The build uses the system .NET Framework compiler and requires no NuGet restore.

```powershell
.\build.ps1 -Test
```

The output is `bin\CodexTokenMeter.exe`. Tests also generate `bin\HoverExample.en.png` and `bin\HoverExample.png`. Omit `-Test` to build only the program.

The test suite uses synthetic chats, isolated databases, local test windows and the dated rate snapshots in `data`. It runs offline. The optional `-ImeFixture` parameter accepts a local test image for input method candidate overlap checks. Keep personal screenshots, logs and configuration files out of the repository.

### Publisher workflow

Only the publisher needs the signing key. On the original signing PC and Windows account, update the release constant in `src/Program.cs` and the version in `src/app.manifest`. Use the actual release version in the second command.

```powershell
.\build.ps1 -Test
.\Sign-Release.ps1 -Version 1.4.0
```

Upload all five files in `bin\release` together as a stable release with a matching tag such as `v1.4.0` and mark it as Latest. Do not rebuild the executable after signing. The signed `update.json` is required for automatic installation.

The client pins the public key in `data/update-key.txt`. The private signing key stays in the publisher's Windows CNG user key store, with export disabled. The script refuses to replace an existing public key automatically. Losing the key requires a trusted manual update to a build containing a new public key. Offline tests use ephemeral keys and do not require the private key.

## Command-line options

| Option | Behavior |
| --- | --- |
| No arguments | Attach to an open Codex window or show details if the meter is already running. |
| `--launch-codex` | Activate the desktop app and wait for its main window. |
| `--follow-codex` | Wait up to 45 seconds for the host without launching it. |
| `--codex-session` | Start from a SessionStart hook when a desktop host is available. |
| `--exit` | Close the meter in the current Windows session and leave Codex running. |
| `--no-updates` | Disable software updates for this run without changing price or sync preferences. |

## License

Copyright (c) 2026 MARLBCM

This project uses the source-available [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE), identified by `LicenseRef-MITNC-1.0`. Section 2 excludes Anthropic, PBC, its affiliates and the other parties defined there. It also addresses independent third parties using their own tools.

Retain the copyright, permission notice and exclusions when redistributing this work. The complete license is embedded in the program and available under **View license** in the tray menu. See the [license text](LICENSE) for full terms and the [upstream template](https://github.com/the-shop/mitnc) for background.
