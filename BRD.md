# Business Requirements Document (BRD): Smart Recrutee — Standalone Job Application & Outreach Tracker

**Document Version:** 1.0  
**Date:** December 16, 2026  
**Target Platform:** Windows (Single Portable `.exe` with Local Browser UI)  

---

## 1. Executive Summary & Vision

**Smart Recrutee** is a lightweight, zero-setup desktop utility designed for job seekers to manage cold outreach, referral requests, and follow-ups across **LinkedIn** and **Email**, paired with an integrated **AI Message Generator** and a **To-Do Checklist** that automatically surfaces follow-ups.

The guiding principle is **maximum simplicity for both the end user and the developer**:
- **For the user:** Download a single `.exe`, double-click to launch, and start tracking immediately—no installers, no accounts, no cloud subscriptions, and no technical setup.
- **For the builder:** Use the simplest, fastest-to-ship stack—a single bundled executable serving a local web UI in the user's browser backed by a local **SQLite** database file.

---

## 2. Target User & Pain Points

### Primary Persona
An active job applicant sending dozens of LinkedIn connection notes, referral requests, and cold emails across multiple companies.

### Core Problems Solved
1. **Lost Follow-ups:** Applicants forget who they messaged at which company and miss the critical 3-day follow-up window.
2. **Duplicate / Awkward Outreach:** Without company-level grouping, applicants forget who they already contacted at a company.
3. **Scattered Action Items:** Follow-ups live across spreadsheets, LinkedIn DMs, and email threads instead of one daily checklist.
4. **Repetitive Writing:** Crafting 200-character LinkedIn referral notes and outreach emails from scratch wastes time.

---

## 3. Product Goals & Design Principles

| Principle | Requirement |
| :--- | :--- |
| **Single-File Distribution** | Delivered as one `.exe` file. Double-clicking launches the app with zero external dependencies. |
| **Local-First Memory** | All data (outreach logs, to-dos, prompts, settings) persists in a single local SQLite `.db` file. |
| **Browser-Based UI** | Runs a local web server (`127.0.0.1:<port>`) and automatically opens the user's default browser. |
| **Proactive Reminders** | Background notification check triggers Windows desktop pop-up notifications after 3 days (configurable) and creates checklist items. |
| **User-First Simplicity** | Clean, clutter-free UI with minimal clicks from AI generation → copy/send → logged with a 3-day reminder. |

---

## 4. Scope & Functional Requirements

### 4.1 Navigation Structure
The web interface should feature 5 clean sections:
1. **To-Do (Default Home Page)**
2. **LinkedIn Outreach**
3. **Email Outreach**
4. **AI Writer**
5. **Settings & Profile**

---

### 4.2 Module 1: To-Do & Checklist Page (Core Requirement)

The To-Do page is the daily command center. It combines **auto-generated follow-up reminders** (from LinkedIn and Email) with **manual tasks**.

#### Functional Requirements
- **FR-1.1 Unified Checklist:** Display tasks with a checkbox, title, category badge (`LinkedIn`, `Email`, `Manual`), company name, person name, and due date.
- **FR-1.2 Grouping / Sections:**
  - **Overdue** (highlighted clearly)
  - **Due Today**
  - **Upcoming** (for future-dated manual tasks)
  - **Completed** (collapsible history)
- **FR-1.3 Auto-Generated Follow-Up Tasks:** Outreach follow-ups from LinkedIn and Email appear on the To-Do checklist **only once their 3-day reminder becomes due (or overdue)** and status is still `Sent` or `Followed Up` (not `Replied`, `Referred`, or `Closed`), keeping the daily checklist focused on today's actions (e.g., *"Follow up with Priya Sharma at Stripe (LinkedIn)"*).
- **FR-1.4 Quick Actions on Each Item:**
  - **Complete / Check Off:** Marks task done; optionally updates linked outreach status (e.g., "Followed Up" or "Replied").
  - **Snooze:** Push reminder forward by `+1 day`, `+3 days`, or custom date.
  - **Open Context:** Jump to or expand the original message sent to that person so the user knows what they wrote last time.
- **FR-1.5 Manual To-Dos:** Users can quickly add custom job-search tasks (e.g., *"Tailor resume for Datadog Backend role"*), with optional company tag and due date.
- **FR-1.6 Filters & Search:** Filter by `All | LinkedIn | Email | Manual` and search by company or contact name.

---

### 4.3 Module 2: LinkedIn Outreach Tracker

Tracks LinkedIn DMs and connection/referral notes, organized by **Company** and **Person**.

#### Functional Requirements
- **FR-2.1 Log Entry Fields:**
  - **Company Name** *(required)*
  - **Person Name** *(required)*
  - **Person Role / Title** *(optional, e.g., Senior SWE)*
  - **LinkedIn Profile URL** *(optional, clickable link)*
  - **Target Role / Job Link** *(optional)*
  - **Message Sent** *(text)*
  - **Date Sent** *(defaults to current timestamp)*
  - **Status:** `Sent` (default), `Follow-Up Needed`, `Followed Up`, `Replied`, `Referred`, `Closed`
  - **Reminder Delay:** Default **3 days** (editable per entry if needed)
- **FR-2.2 Company-Sorted View (Default):**
  - Entries grouped and sorted alphabetically by **Company Name** (or by most recent activity within companies), listing each person messaged under that company.
  - Shows a count badge per company (e.g., `Google (3 contacts)`) so the user immediately sees everyone contacted at that company.
  - Toggle option for a flat sortable table (sort by Company, Person, Date Sent, Due Date, Status).
- **FR-2.3 3-Day Auto-Reminder & Pop-Up Notification:**
  - On save with status `Sent`, `reminder_at` is set to `sent_at + 3 days`.
  - After 3 days, if status is still `Sent` (not `Replied`, `Referred`, or `Closed`):
    1. A **Windows desktop pop-up notification** fires.
    2. Status automatically flags as `Follow-Up Needed` and appears on the **To-Do page**.
- **FR-2.4 Quick Status Updates:** One-click buttons for **"Mark Replied"**, **"Mark Referred"**, **"Log Follow-Up (+3 days)"**, and **"Close"**.

---

### 4.4 Module 3: Email Outreach Tracker

Provides full feature parity with the LinkedIn tracker, tailored for cold emails and referral emails.

#### Functional Requirements
- **FR-3.1 Log Entry Fields:**
  - **Company Name** *(required)*
  - **Recipient Name** *(required)*
  - **Recipient Email** *(required/optional)*
  - **Target Role / Job ID** *(optional)*
  - **Email Subject**
  - **Email Body / Summary**
  - **Date Sent** *(defaults to current timestamp)*
  - **Status:** `Sent`, `Follow-Up Needed`, `Followed Up`, `Replied`, `Referred`, `Interview`, `Closed`
  - **Reminder Delay:** Default **3 days** (editable)
- **FR-3.2 Company & Person Grouping:** Identical company-grouped view and searchable list as LinkedIn.
- **FR-3.3 3-Day Reminder & Notification:** Identical background reminder engine—pops up a Windows desktop notification after 3 days (or configured delay) and adds the follow-up to the **To-Do checklist**.
- **FR-3.4 `mailto:` Quick Launch (Bonus Convenience):** A button to open the drafted subject and body directly in the user's default email client (`mailto:recipient@company.com?subject=...&body=...`).

---

### 4.5 Module 4: AI Assistant / Message Generator (ChatGPT Wrapper)

A lightweight, purpose-built AI workspace for generating referral requests and outreach emails using configurable prompts.

#### Functional Requirements
- **FR-4.1 Two Core Modes (Tabs):**
  1. **LinkedIn Referral Request (≤ 200 Characters)**
  2. **Email Outreach Generator (Subject + Body)**
- **FR-4.2 Input Fields (Context Form):**
  - Target Company
  - Recipient Name & Role (e.g., *Alex Chen, Staff Engineer*)
  - Target Job Title / Job ID
  - Extra Context / Common Ground *(optional, e.g., "Same university", "Saw your post on X")*
  - User's Saved Mini-Bio / Background *(pulled automatically from Settings so the user doesn't re-type their resume summary every time)*
- **FR-4.3 UI-Configurable Prompts:**
  - Every mode exposes an expandable **"Edit Prompt Template"** panel right in the UI.
  - Supports template variables: `{{company}}`, `{{person_name}}`, `{{person_role}}`, `{{job_title}}`, `{{extra_context}}`, `{{my_bio}}`, `{{char_limit}}`.
  - Users can **Save Prompt** (persisted in SQLite) or **Reset to Default**.
- **FR-4.4 LinkedIn 200-Character Enforcement:**
  - **Default Initial Prompt (LinkedIn):** Pre-configured out of the box to write a polite, concise LinkedIn message asking for a referral for `{{job_title}}` at `{{company}}`, incorporating `{{my_bio}}`, **strictly limited to 200 characters maximum** (ideal for LinkedIn connection request notes).
  - **Live Character Counter:** Output box displays `XXX / 200 chars` in green (`≤ 200`) or red (`> 200`).
  - **Guardrail:** If the AI response exceeds 200 characters, the app automatically performs one short "condense to under 200 characters" pass (or highlights and offers a one-click **"Shorten to ≤200"** button).
- **FR-4.5 Email Generation Default Prompt:**
  - **Default Initial Prompt (Email):** Pre-configured to generate a crisp, high-response referral/cold outreach email with a clear **Subject Line** and **Body** (100–150 words), referencing the role, why the candidate fits (`{{my_bio}}`), and a polite call to action.
- **FR-4.6 Output Actions (Seamless Workflow):**
  - **Editable Output:** User can tweak the generated text directly.
  - **Copy to Clipboard:** One-click copy.
  - **Save & Track (+3-Day Reminder):** One-click **"Save to LinkedIn Tracker"** or **"Save to Email Tracker"** button. Saves the Company, Person, and generated Message directly into the tracker and starts the 3-day follow-up timer automatically.
  - **Regenerate:** Quick retry with optional tone tweak (*Concise*, *Warm*, *Direct*).

---

### 4.6 AI Token & Easy Setup Options (Addressing Token Strategy)

To keep setup as easy and reliable as possible for non-technical users, the BRD defines a **tiered, OpenAI-compatible approach**:

| Option | Setup Effort | Reliability | Recommendation |
| :--- | :--- | :--- | :--- |
| **1. OpenAI (`sk-...`), Google Gemini (`AIza...`), or Anthropic Claude (`sk-ant-...`) API Key** *(Primary)* | Paste API key once in Settings | Very High (Official APIs) | **Recommended primary path.** Supports OpenAI & Gemini via `POST /v1/chat/completions` and Anthropic Claude natively via `POST /v1/messages`. |
| **2. Additional OpenAI-Compatible Presets** *(Built-in Support)* | Paste key for **Groq**, **Custom**, or point to local **Ollama** | Very High | **Include a Provider Preset dropdown** in Settings (`OpenAI`, `Google Gemini`, `Anthropic Claude`, `Groq`, `Local Ollama`, `Custom URL`). |
| **3. Zero-Token "Copy Prompt" Fallback** *(No API Key Needed)* | Zero setup | 100% | Always show a **"Copy Full Prompt for ChatGPT Web"** button if no API key is configured—the user can paste it into free `chatgpt.com` and paste the output back to save/track. |

> **Why NOT ChatGPT Web Session Cookie/Token Scraping?**  
> Reusing a logged-in `chatgpt.com` browser session token breaks frequently due to Cloudflare/bot checks and token expiration, and risks account flags. Supporting **OpenAI API Key + Free OpenAI-compatible presets (Gemini/Groq) + Copy-Prompt fallback** gives users both official reliability and zero-cost alternatives.

---

### 4.7 Module 5: Settings & User Profile

- **User Mini-Bio:** Name, current role/years of experience, top 3 skills, resume/portfolio link (used to auto-fill `{{my_bio}}` in AI prompts).
- **AI Configuration:** Provider preset dropdown, API Base URL, Model name (e.g., `gpt-4o-mini`), API Key (masked input, stored locally), and **"Test Connection"** button.
- **Reminder Preferences:**
  - Default follow-up delay in days (default: `3`).
  - Notification check interval (e.g., every 15 minutes).
  - Toggle: Launch on Windows startup *(optional convenience)*.
  - **"Check Reminders Now"** manual trigger button.
- **Data Portability:**
  - **Export to CSV / JSON** (backup all LinkedIn, Email, and To-Do records).
  - Show exact local path to the SQLite `.db` file so users can back it up anytime.

---

## 5. Non-Functional Requirements & Technical Architecture

### 5.1 Chosen Tech Stack (.NET 10 Single-`.exe`)
To satisfy **"simple single `.exe` + local browser UI + SQLite + Windows System Tray pop-up notifications"**:

| Layer | Chosen Technology | Why It Fits Best |
| :--- | :--- | :--- |
| **Language & Server** | **.NET 10 (C# Minimal API / ASP.NET Core)** | Already installed on target dev machine, fast startup, built-in `HttpClient` and JSON serialization. |
| **Database** | **SQLite (`Microsoft.Data.Sqlite`)** | Zero-config single `.db` file stored in `%LOCALAPPDATA%\SmartRecrutee\smartrecrutee.db`. |
| **Frontend UI** | **Embedded HTML + CSS + Vanilla JS** | Zero Node/npm build pipeline; embedded directly inside the `.exe` assembly and served on `127.0.0.1`. |
| **Desktop Notifications & Tray** | **Windows Forms `NotifyIcon` (`System.Windows.Forms`)** | Native Windows System Tray icon, right-click menu (*Open App*, *Check Reminders*, *Exit*), and click-to-open pop-up notifications in the same process. |
| **Single `.exe` Packaging** | **`dotnet publish -r win-x64 -p:PublishSingleFile=true`** | Compiles into one native Windows GUI `.exe` (`WinExe`, no console window). |

### 5.2 Database Location & Upgrade Safety
- Store `smartrecrutee.db` in `%LOCALAPPDATA%\SmartRecrutee\smartrecrutee.db` so replacing or upgrading the `.exe` never touches or risks overwriting user data, and Windows folder permissions never block writes.
- Automatically run schema creation (`CREATE TABLE IF NOT EXISTS ...`) on first launch—zero migration steps needed for the end user.

---

## 6. Proposed SQLite Data Model

### Table 1: `outreach_entries`
Stores both LinkedIn and Email outreach uniformly.
- `id` (INTEGER PRIMARY KEY)
- `channel` (TEXT: `'linkedin'` | `'email'`)
- `company` (TEXT NOT NULL)
- `person_name` (TEXT NOT NULL)
- `person_role` (TEXT)
- `contact_info` (TEXT — LinkedIn URL or Email address)
- `job_title` (TEXT)
- `subject` (TEXT — nullable, used for Email)
- `message_body` (TEXT)
- `status` (TEXT DEFAULT `'sent'`)
- `sent_at` (DATETIME NOT NULL)
- `reminder_at` (DATETIME — default `sent_at + 3 days`)
- `notified_at` (DATETIME — tracks when pop-up was fired to avoid duplicate spam)
- `created_at` / `updated_at` (DATETIME)

### Table 2: `todos`
Stores both auto-generated follow-up items and manual checklist items.
- `id` (INTEGER PRIMARY KEY)
- `outreach_id` (INTEGER NULLABLE, FOREIGN KEY → `outreach_entries.id` ON DELETE CASCADE)
- `title` (TEXT NOT NULL)
- `notes` (TEXT)
- `category` (TEXT: `'linkedin'` | `'email'` | `'manual'`)
- `due_at` (DATETIME NOT NULL)
- `is_completed` (BOOLEAN DEFAULT 0)
- `completed_at` (DATETIME)
- `created_at` (DATETIME)

### Table 3: `prompt_templates`
Stores UI-configurable AI prompts.
- `id` (INTEGER PRIMARY KEY)
- `key` (TEXT UNIQUE — `'linkedin_referral'`, `'email_referral'`)
- `label` (TEXT)
- `system_prompt` (TEXT)
- `user_prompt_template` (TEXT)
- `default_system_prompt` (TEXT)
- `default_user_prompt_template` (TEXT)
- `max_chars` (INTEGER NULLABLE — `200` for LinkedIn)
- `updated_at` (DATETIME)

### Table 4: `settings`
Key-value store for user bio, API provider, API key, model name, and default reminder days (`3`).
- `key` (TEXT PRIMARY KEY)
- `value` (TEXT)

---

## 7. Default AI Prompt Specifications

### 7.1 Default LinkedIn Referral Prompt (`max_chars = 200`)
- **System Prompt:**  
  *"You write ultra-concise, polite, human-sounding LinkedIn referral request messages. You MUST stay strictly under 200 characters total, including spaces. Output only the message text with no quotes or explanations."*
- **User Prompt Template:**  
  *"Write a LinkedIn message to {{person_name}} ({{person_role}}) at {{company}} asking for a referral for the {{job_title}} role. Context: {{extra_context}}. About me: {{my_bio}}. Strict maximum length: 200 characters."*

### 7.2 Default Email Outreach Prompt
- **System Prompt:**  
  *"You write clear, respectful, high-conversion job referral and outreach emails. Keep the body concise (100–150 words). Format your output with 'Subject: ...' on the first line, followed by a blank line and the email body."*
- **User Prompt Template:**  
  *"Write an email to {{person_name}} ({{person_role}}) at {{company}} asking for a referral or brief chat regarding the {{job_title}} position. Extra context: {{extra_context}}. My background: {{my_bio}}."*

---

## 8. Notification & Reminder Behavior

1. **Trigger Check:** Runs on app startup and every 15 minutes in a background thread.
2. **Condition:** Any row in `outreach_entries` where `status IN ('sent', 'followed_up')`, `reminder_at <= NOW()`, and `notified_at IS NULL`.
3. **Actions:**
   - Insert/activate a linked task in `todos` (if one isn't already open for that `outreach_id`).
   - Fire a Windows Toast Notification:  
     - **Title:** `Follow-up Reminder (3 Days)`  
     - **Body:** `Time to follow up with {{person_name}} at {{company}} ({{channel}})`  
     - **Click Action:** Opens `http://127.0.0.1:<port>/todos` in the browser.
   - Set `notified_at = NOW()` so the same alert doesn't repeatedly spam every 15 minutes (snoozing resets `notified_at = NULL` and updates `reminder_at`).

---

## 9. Phased Delivery Plan

### Phase 1 — MVP (Build First)
- SQLite auto-initialization + FastAPI/Flask local server.
- **To-Do Checklist Page** (auto follow-ups + manual tasks + check off + snooze).
- **LinkedIn Tracker** (grouped/sorted by Company & Person + 3-day reminder logic).
- **Email Tracker** (grouped/sorted by Company & Person + 3-day reminder logic + `mailto:` button).
- **AI Writer** (LinkedIn ≤200-char prompt + Email prompt, UI-editable prompts, OpenAI-compatible API token support, Copy-Prompt fallback, one-click "Save to Tracker").
- **Windows Pop-Up Notifications** + System Tray icon + single `.exe` build via PyInstaller.

### Phase 2 — Nice-to-Have Enhancements (Post-MVP)
- Follow-up message templates (AI-generated 3-day follow-up nudge referencing the first message).
- CSV export/import (import existing spreadsheet trackers).
- Basic analytics dashboard (messages sent this week, reply rate by company).
- Optional "Launch at Windows Startup" toggle in Settings.

---

## 10. Risks, Constraints & Mitigations

| Risk / Constraint | Impact | Mitigation |
| :--- | :--- | :--- |
| **Windows SmartScreen / Antivirus false positive on unsigned PyInstaller `.exe`** | User sees "Windows protected your PC" on first run | Document "More info → Run anyway" in a 2-line README; keep dependencies minimal; optionally sign binary later. |
| **Browser closed = no background notifications** | User misses 3-day pop-up if process exits | Run as a lightweight Windows System Tray app (`pystray`) so closing the browser tab keeps the reminder engine alive. |
| **AI exceeds 200-character LinkedIn limit** | User cannot paste into LinkedIn connection note | Enforce live character counter + automatic retry/condense step when `len(output) > 200`. |
| **User doesn't have a paid OpenAI API key** | AI tab feels blocked | Support free OpenAI-compatible keys (Gemini/Groq) in Settings + zero-key "Copy Prompt for ChatGPT Web" button. |
| **Duplicate server instances on double-click** | Port conflict if user clicks `.exe` twice | Bind a fixed/saved port or lockfile; if already running, simply open the existing browser URL and exit the second instance. |
