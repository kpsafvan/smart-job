# Smart Recrutee

A single-`.exe`, local-first Windows application for job seekers to track **LinkedIn** and **Email** outreach, manage a daily **To-Do checklist** with automatic **3-day follow-up pop-up notifications**, and generate **200-character LinkedIn referral messages** and **outreach emails** with an AI assistant.

## Download & Run (Windows)
1. Download `SmartRecrutee-win-x64.zip` from the [Releases](https://github.com/kpsafvan/smart-job/releases) page and extract `SmartRecrutee.exe`.
2. Double-click `SmartRecrutee.exe` — it launches in your browser and stays in the Windows System Tray for 3-day follow-up pop-up notifications.
   - *First launch note:* Because the binary is currently unsigned, Windows SmartScreen may show **"Windows protected your PC"** — click **More info** → **Run anyway**.

## Features
- **To-Do Checklist (Home):** Surfaces LinkedIn & Email follow-ups automatically once their 3-day reminder is due, alongside manual tasks, snooze controls (`+1d` / `+3d`), and inline original message previews.
- **LinkedIn & Email Trackers:** Sorted and grouped by **Company** and **Person**, with quick status updates (*Followed Up*, *Replied*, *Referred*), `mailto:` launch, and CSV export.
- **AI Message Writer:**
  - **LinkedIn Referral (<= 200 chars):** Pre-configured prompt with live character counter and auto-shorten safeguard.
  - **Email Outreach:** Pre-configured Subject + Body prompt, editable right from the UI.
  - **Easy AI Setup:** Works with API keys from **OpenAI (ChatGPT)**, **Google Gemini**, or **Anthropic Claude** (plus Groq / local Ollama), or zero-key **"Copy Prompt for ChatGPT Web"**.
- **System Tray + Local SQLite:** Keeps running quietly in the Windows System Tray so 3-day pop-up notifications fire even when your browser tab is closed. Data lives safely in `%LOCALAPPDATA%\SmartRecrutee\smartrecrutee.db`.

## Build Single `.exe`

```powershell
dotnet publish SmartRecrutee.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist
```

The standalone executable will be generated at `dist\SmartRecrutee.exe`.

## Run Tests

```powershell
dotnet run --project SmartRecrutee.Tests\SmartRecrutee.Tests.csproj
```
