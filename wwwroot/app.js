const state = {
  activeTab: "todos",
  todoFilter: "all",
  todoSearch: "",
  outreachView: { linkedin: "grouped", email: "grouped" },
  outreachSearch: { linkedin: "", email: "" },
  aiMode: "linkedin_referral",
  prompts: {},
  settings: null,
  todos: [],
  outreach: { linkedin: [], email: [] }
};

const PROVIDER_PRESETS = {
  openai: { url: "https://api.openai.com/v1", model: "gpt-4o-mini", keyHint: "sk-..." },
  gemini: { url: "https://generativelanguage.googleapis.com/v1beta/openai", model: "gemini-2.5-flash", keyHint: "AIza..." },
  claude: { url: "https://api.anthropic.com/v1", model: "claude-sonnet-5-5", keyHint: "sk-ant-..." },
  groq: { url: "https://api.groq.com/openai/v1", model: "llama-3.3-70b-versatile", keyHint: "gsk_..." },
  ollama: { url: "http://localhost:11434/v1", model: "llama3.2", keyHint: "(optional for local Ollama)" },
  custom: { url: "", model: "", keyHint: "API key..." }
};

async function api(url, opts = {}) {
  const res = await fetch(url, {
    headers: { "Content-Type": "application/json", ...(opts.headers || {}) },
    ...opts
  });
  const text = await res.text();
  const data = text ? JSON.parse(text) : null;
  if (!res.ok) {
    throw new Error(data?.error || data?.message || `Request failed (${res.status})`);
  }
  return data;
}

function showToast(msg) {
  const el = document.getElementById("toast");
  el.textContent = msg;
  el.classList.remove("hidden");
  clearTimeout(showToast._t);
  showToast._t = setTimeout(() => el.classList.add("hidden"), 3200);
}

function esc(str) {
  return String(str ?? "")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;");
}

function fmtDate(iso) {
  if (!iso) return "-";
  const d = new Date(iso);
  return isNaN(d) ? iso : d.toLocaleDateString(undefined, { month: "short", day: "numeric", year: "numeric" });
}

function fmtRelativeDue(iso, status) {
  if (["replied", "referred", "interview", "closed"].includes(status)) return statusLabel(status);
  const due = new Date(iso);
  const now = new Date();
  const diffDays = Math.ceil((due - now) / (1000 * 60 * 60 * 24));
  if (due <= now) return "Follow-up due now";
  return `Reminder in ${diffDays}d (${fmtDate(iso)})`;
}

function statusLabel(s) {
  return (s || "sent").replace(/_/g, " ");
}

function toLocalDateTimeInput(iso) {
  const d = iso ? new Date(iso) : new Date();
  const pad = n => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

function todayDateInput() {
  const d = new Date();
  const pad = n => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

// --- Navigation ---

function switchTab(tab) {
  state.activeTab = tab;
  document.querySelectorAll(".nav-tab").forEach(btn => {
    btn.classList.toggle("active", btn.dataset.tab === tab);
  });
  document.querySelectorAll(".tab-panel").forEach(panel => {
    panel.classList.toggle("active", panel.id === `tab-${tab}`);
  });
  if (tab === "todos") loadTodos();
  if (tab === "linkedin") loadOutreach("linkedin");
  if (tab === "email") loadOutreach("email");
  if (tab === "ai") loadPrompts();
  if (tab === "settings") loadSettings();
}

// --- To-Do Page ---

async function loadTodos() {
  const params = new URLSearchParams({
    category: state.todoFilter,
    search: state.todoSearch
  });
  state.todos = await api(`/api/todos?${params}`);
  renderTodos();
}

function renderTodos() {
  const container = document.getElementById("todos-container");
  const openCount = state.todos.filter(t => !t.isCompleted).length;
  document.getElementById("todo-badge").textContent = openCount;

  if (state.todos.length === 0) {
    container.innerHTML = `<div class="empty-state">No tasks here yet. Due 3-day follow-ups and manual tasks will show up here.</div>`;
    return;
  }

  const now = new Date();
  const endOfToday = new Date(now.getFullYear(), now.getMonth(), now.getDate(), 23, 59, 59, 999);

  const overdue = [];
  const dueToday = [];
  const upcoming = [];
  const completed = [];

  for (const t of state.todos) {
    if (t.isCompleted) {
      completed.push(t);
      continue;
    }
    const due = new Date(t.dueAt);
    if (due < new Date(now.getFullYear(), now.getMonth(), now.getDate())) {
      overdue.push(t);
    } else if (due <= endOfToday) {
      dueToday.push(t);
    } else {
      upcoming.push(t);
    }
  }

  let html = "";
  if (overdue.length) html += renderTodoSection("Overdue", overdue, "overdue");
  if (dueToday.length) html += renderTodoSection("Due Today", dueToday, "due-today");
  if (upcoming.length) html += renderTodoSection("Upcoming", upcoming, "");
  if (completed.length) {
    html += `
      <details class="mt-md">
        <summary class="section-heading" style="cursor:pointer">Completed (${completed.length})</summary>
        <div class="todo-list">${completed.map(renderTodoCard).join("")}</div>
      </details>`;
  }

  container.innerHTML = html || `<div class="empty-state">All caught up!</div>`;
}

function renderTodoSection(label, items, cls) {
  return `
    <div class="section-heading ${cls}">${esc(label)} (${items.length})</div>
    <div class="todo-list">${items.map(t => renderTodoCard(t, cls)).join("")}</div>
  `;
}

function renderTodoCard(t, urgencyCls = "") {
  const catClass = `pill-${t.category}`;
  const isOutreach = Boolean(t.outreachId);
  const completedCls = t.isCompleted ? "completed" : urgencyCls;

  const outreachActions = isOutreach && !t.isCompleted ? `
    <button class="btn btn-primary btn-xs" onclick="completeOutreachTodo(${t.id}, 'followed_up')">Followed Up (+3d)</button>
    <button class="btn btn-success btn-xs" onclick="completeOutreachTodo(${t.id}, 'replied')">Replied</button>
    <button class="btn btn-secondary btn-xs" onclick="completeOutreachTodo(${t.id}, 'referred')">Referred</button>
    <button class="btn btn-secondary btn-xs" onclick="snoozeTodo(${t.id}, 1)">Snooze +1d</button>
    <button class="btn btn-secondary btn-xs" onclick="snoozeTodo(${t.id}, 3)">Snooze +3d</button>
  ` : "";

  const manualSnooze = !isOutreach && !t.isCompleted ? `
    <button class="btn btn-secondary btn-xs" onclick="snoozeTodo(${t.id}, 1)">+1d</button>
    <button class="btn btn-secondary btn-xs" onclick="snoozeTodo(${t.id}, 3)">+3d</button>
  ` : "";

  const msgToggle = t.originalMessage ? `
    <button class="btn btn-ghost btn-xs" onclick="toggleTodoMsg(${t.id})">View Message</button>
  ` : "";

  const contactLink = t.contactInfo
    ? (t.category === "email"
      ? `<a href="mailto:${esc(t.contactInfo)}">${esc(t.contactInfo)}</a>`
      : `<a href="${esc(t.contactInfo)}" target="_blank" rel="noreferrer">Profile &#8599;</a>`)
    : "";

  return `
    <div class="todo-item ${completedCls}">
      <div class="todo-main">
        <div class="todo-left">
          <input type="checkbox" ${t.isCompleted ? "checked" : ""} onchange="toggleTodoCheck(${t.id}, this.checked, ${isOutreach})" />
          <div>
            <div class="todo-title">${esc(t.title)}</div>
            <div class="todo-meta">
              <span class="pill ${catClass}">${esc(t.category)}</span>
              <span>Due: ${fmtDate(t.dueAt)}</span>
              ${t.notes ? `<span>${esc(t.notes)}</span>` : ""}
              ${contactLink}
            </div>
          </div>
        </div>
        <div class="btn-row">
          ${outreachActions}
          ${manualSnooze}
          ${msgToggle}
          <button class="btn btn-danger btn-xs" onclick="deleteTodo(${t.id})">Delete</button>
        </div>
      </div>
      ${t.originalMessage ? `
        <div id="todo-msg-${t.id}" class="original-msg hidden">${t.originalSubject ? `<strong>Subject: ${esc(t.originalSubject)}</strong>\n\n` : ""}${esc(t.originalMessage)}</div>
      ` : ""}
    </div>
  `;
}

window.toggleTodoMsg = id => {
  document.getElementById(`todo-msg-${id}`)?.classList.toggle("hidden");
};

window.toggleTodoCheck = async (id, checked, isOutreach) => {
  if (checked) {
    await api(`/api/todos/${id}/complete`, {
      method: "POST",
      body: JSON.stringify(isOutreach ? { outreachStatus: "closed" } : {})
    });
    showToast("Task completed");
  } else {
    await api(`/api/todos/${id}/reopen`, { method: "POST" });
  }
  await loadTodos();
};

window.completeOutreachTodo = async (id, status) => {
  await api(`/api/todos/${id}/complete`, {
    method: "POST",
    body: JSON.stringify({ outreachStatus: status })
  });
  showToast(status === "followed_up" ? "Marked Followed Up — next reminder set in 3 days" : `Marked as ${statusLabel(status)}`);
  await loadTodos();
};

window.snoozeTodo = async (id, days) => {
  await api(`/api/todos/${id}/snooze`, {
    method: "POST",
    body: JSON.stringify({ days })
  });
  showToast(`Snoozed +${days} day(s)`);
  await loadTodos();
};

window.deleteTodo = async id => {
  await api(`/api/todos/${id}`, { method: "DELETE" });
  await loadTodos();
};

// --- Outreach (LinkedIn & Email) ---

async function loadOutreach(channel) {
  const search = state.outreachSearch[channel] || "";
  const params = new URLSearchParams({ channel, search });
  state.outreach[channel] = await api(`/api/outreach?${params}`);
  renderOutreach(channel);
}

function renderOutreach(channel) {
  const container = document.getElementById(`${channel}-container`);
  const rows = state.outreach[channel] || [];
  if (rows.length === 0) {
    container.innerHTML = `<div class="empty-state">No ${channel === "linkedin" ? "LinkedIn messages" : "emails"} logged yet. Click the button above or generate one in AI Writer.</div>`;
    return;
  }

  if (state.outreachView[channel] === "table") {
    container.innerHTML = `
      <div class="table-wrap">
        <table>
          <thead>
            <tr>
              <th>Company</th>
              <th>Person</th>
              <th>Role / Job</th>
              <th>Sent</th>
              <th>Reminder</th>
              <th>Status</th>
              <th>Actions</th>
            </tr>
          </thead>
          <tbody>
            ${rows.map(r => `
              <tr>
                <td><strong>${esc(r.company)}</strong></td>
                <td>${esc(r.personName)}${r.personRole ? `<div class="muted small">${esc(r.personRole)}</div>` : ""}</td>
                <td>${esc(r.jobTitle || r.subject || "-")}</td>
                <td>${fmtDate(r.sentAt)}</td>
                <td>${esc(fmtRelativeDue(r.reminderAt, r.status))}</td>
                <td><span class="pill pill-${esc(r.status)}">${esc(statusLabel(r.status))}</span></td>
                <td>
                  <div class="btn-row">
                    <button class="btn btn-secondary btn-xs" onclick="editOutreach(${r.id}, '${channel}')">Edit</button>
                    <button class="btn btn-success btn-xs" onclick="setOutreachStatus(${r.id}, '${channel}', 'replied')">Replied</button>
                    <button class="btn btn-danger btn-xs" onclick="deleteOutreach(${r.id}, '${channel}')">Del</button>
                  </div>
                </td>
              </tr>
            `).join("")}
          </tbody>
        </table>
      </div>
    `;
    return;
  }

  // Grouped by Company
  const groups = new Map();
  for (const r of rows) {
    const key = r.company.trim();
    if (!groups.has(key)) groups.set(key, []);
    groups.get(key).push(r);
  }

  container.innerHTML = Array.from(groups.entries()).map(([company, items]) => `
    <div class="company-group">
      <div class="company-header">
        <span>${esc(company)}</span>
        <span class="muted small">${items.length} contact${items.length > 1 ? "s" : ""}</span>
      </div>
      ${items.map(r => {
        const contactHtml = r.contactInfo
          ? (channel === "email"
            ? `<a href="mailto:${esc(r.contactInfo)}?subject=${encodeURIComponent(r.subject || "")}&body=${encodeURIComponent(r.messageBody || "")}">${esc(r.contactInfo)}</a>`
            : `<a href="${esc(r.contactInfo)}" target="_blank" rel="noreferrer">LinkedIn Profile &#8599;</a>`)
          : "";
        return `
          <div class="contact-row">
            <div class="contact-info">
              <div class="contact-name">
                ${esc(r.personName)}
                ${r.personRole ? `<span class="muted small"> &middot; ${esc(r.personRole)}</span>` : ""}
                <span class="pill pill-${esc(r.status)}">${esc(statusLabel(r.status))}</span>
              </div>
              <div class="contact-sub">
                ${r.jobTitle ? `Role: <strong>${esc(r.jobTitle)}</strong> &middot; ` : ""}
                Sent ${fmtDate(r.sentAt)} &middot; ${esc(fmtRelativeDue(r.reminderAt, r.status))}
                ${contactHtml ? ` &middot; ${contactHtml}` : ""}
              </div>
              ${r.subject ? `<div class="small"><strong>Subject:</strong> ${esc(r.subject)}</div>` : ""}
              ${r.messageBody ? `<div class="contact-msg">${esc(r.messageBody)}</div>` : ""}
            </div>
            <div class="btn-row" style="align-items:flex-start">
              <button class="btn btn-secondary btn-xs" onclick="copyOutreachMsg(${r.id}, '${channel}')">Copy</button>
              <button class="btn btn-primary btn-xs" onclick="setOutreachStatus(${r.id}, '${channel}', 'followed_up')">Followed Up (+3d)</button>
              <button class="btn btn-success btn-xs" onclick="setOutreachStatus(${r.id}, '${channel}', 'replied')">Replied</button>
              <button class="btn btn-secondary btn-xs" onclick="setOutreachStatus(${r.id}, '${channel}', 'referred')">Referred</button>
              <button class="btn btn-secondary btn-xs" onclick="editOutreach(${r.id}, '${channel}')">Edit</button>
              <button class="btn btn-danger btn-xs" onclick="deleteOutreach(${r.id}, '${channel}')">Delete</button>
            </div>
          </div>
        `;
      }).join("")}
    </div>
  `).join("");
}

window.copyOutreachMsg = (id, channel) => {
  const row = (state.outreach[channel] || []).find(x => x.id === id);
  if (!row) return;
  const text = row.subject ? `Subject: ${row.subject}\n\n${row.messageBody}` : row.messageBody;
  navigator.clipboard.writeText(text || "");
  showToast("Copied message to clipboard");
};

window.setOutreachStatus = async (id, channel, status) => {
  await api(`/api/outreach/${id}/status`, {
    method: "PATCH",
    body: JSON.stringify({ status })
  });
  showToast(`Updated status to ${statusLabel(status)}`);
  await loadOutreach(channel);
  loadTodos();
};

window.deleteOutreach = async (id, channel) => {
  if (!confirm("Delete this outreach entry?")) return;
  await api(`/api/outreach/${id}`, { method: "DELETE" });
  showToast("Entry deleted");
  await loadOutreach(channel);
  loadTodos();
};

function openOutreachModal(channel, existing = null) {
  document.getElementById("out-id").value = existing ? existing.id : "";
  document.getElementById("out-channel").value = channel;
  document.getElementById("modal-title").textContent = existing
    ? `Edit ${channel === "linkedin" ? "LinkedIn" : "Email"} Entry`
    : `Log ${channel === "linkedin" ? "LinkedIn Message" : "Email"}`;

  const isEmail = channel === "email";
  document.getElementById("out-contact-label").childNodes[0].textContent =
    isEmail ? "Recipient Email\n" : "LinkedIn Profile URL\n";
  document.getElementById("out-contact").placeholder =
    isEmail ? "alex@company.com" : "https://linkedin.com/in/...";
  document.getElementById("out-subject-wrap").classList.toggle("hidden", !isEmail);

  document.getElementById("out-company").value = existing?.company || "";
  document.getElementById("out-person").value = existing?.personName || "";
  document.getElementById("out-role").value = existing?.personRole || "";
  document.getElementById("out-contact").value = existing?.contactInfo || "";
  document.getElementById("out-job").value = existing?.jobTitle || "";
  document.getElementById("out-status").value = existing?.status || "sent";
  document.getElementById("out-sent").value = toLocalDateTimeInput(existing?.sentAt);
  document.getElementById("out-days").value = existing?.reminderDays || state.settings?.defaultReminderDays || 3;
  document.getElementById("out-subject").value = existing?.subject || "";
  document.getElementById("out-body").value = existing?.messageBody || "";

  document.getElementById("outreach-modal").classList.remove("hidden");
}

window.editOutreach = (id, channel) => {
  const row = (state.outreach[channel] || []).find(x => x.id === id);
  if (row) openOutreachModal(channel, row);
};

function closeOutreachModal() {
  document.getElementById("outreach-modal").classList.add("hidden");
}

// --- AI Writer ---

async function loadPrompts() {
  const list = await api("/api/prompts");
  state.prompts = Object.fromEntries(list.map(p => [p.key, p]));
  syncPromptUI();
}

function syncPromptUI() {
  const tpl = state.prompts[state.aiMode];
  if (tpl) {
    document.getElementById("prompt-system").value = tpl.systemPrompt;
    document.getElementById("prompt-user").value = tpl.userPromptTemplate;
  }
  const isEmail = state.aiMode === "email_referral";
  document.getElementById("ai-email-subject-wrap").classList.toggle("hidden", !isEmail);
  document.getElementById("ai-mailto-btn").classList.toggle("hidden", !isEmail);
  document.getElementById("ai-output-label").textContent = isEmail ? "Email Body (editable)" : "LinkedIn Message (editable)";
  updateCharCounter();
}

function updateCharCounter() {
  const counter = document.getElementById("ai-char-counter");
  const isLinkedin = state.aiMode === "linkedin_referral";
  const len = document.getElementById("ai-output-body").value.length;
  counter.classList.remove("ok", "over");
  if (isLinkedin) {
    counter.textContent = `${len} / 200 chars`;
    counter.classList.add(len <= 200 ? "ok" : "over");
  } else {
    counter.textContent = `${len} chars`;
  }
}

function buildClientSideFilledPrompt() {
  const tpl = state.prompts[state.aiMode];
  if (!tpl) return "";
  const bio = state.settings?.myBio || "Not provided";
  const vars = {
    company: document.getElementById("ai-company").value.trim() || "[Company]",
    person_name: document.getElementById("ai-person").value.trim() || "[Person]",
    person_role: document.getElementById("ai-role").value.trim() || "team member",
    job_title: document.getElementById("ai-job").value.trim() || "an open role",
    extra_context: document.getElementById("ai-context").value.trim() || "None",
    my_bio: bio,
    tone: document.getElementById("ai-tone").value,
    char_limit: tpl.maxChars ? String(tpl.maxChars) : ""
  };
  let userText = tpl.userPromptTemplate;
  for (const [k, v] of Object.entries(vars)) {
    userText = userText.replaceAll(`{{${k}}}`, v);
  }
  return `${tpl.systemPrompt}\n\n${userText}`;
}

async function generateAiMessage() {
  const company = document.getElementById("ai-company").value.trim();
  const personName = document.getElementById("ai-person").value.trim();
  if (!company || !personName) {
    showToast("Please enter Company and Person Name first");
    return;
  }

  const btn = document.getElementById("ai-generate-btn");
  const warn = document.getElementById("ai-warning");
  warn.classList.add("hidden");
  btn.disabled = true;
  btn.textContent = "Generating...";

  try {
    const res = await api("/api/ai/generate", {
      method: "POST",
      body: JSON.stringify({
        mode: state.aiMode,
        company,
        personName,
        personRole: document.getElementById("ai-role").value.trim(),
        jobTitle: document.getElementById("ai-job").value.trim(),
        extraContext: document.getElementById("ai-context").value.trim(),
        tone: document.getElementById("ai-tone").value
      })
    });

    if (res.warning) {
      warn.textContent = res.warning;
      warn.classList.remove("hidden");
    }

    if (state.aiMode === "email_referral") {
      document.getElementById("ai-output-subject").value = res.subject || "";
      document.getElementById("ai-output-body").value = res.body || res.output || "";
    } else {
      document.getElementById("ai-output-body").value = res.output || "";
    }
    updateCharCounter();
  } catch (err) {
    warn.textContent = err.message;
    warn.classList.remove("hidden");
  } finally {
    btn.disabled = false;
    btn.textContent = "Generate with AI";
  }
}

// --- Settings ---

async function loadSettings() {
  const [settings, health] = await Promise.all([api("/api/settings"), api("/api/health")]);
  state.settings = settings;
  document.getElementById("set-bio").value = settings.myBio || "";
  document.getElementById("set-days").value = settings.defaultReminderDays || 3;
  document.getElementById("set-provider").value = settings.provider || "openai";
  document.getElementById("set-baseurl").value = settings.apiBaseUrl || "https://api.openai.com/v1";
  document.getElementById("set-model").value = settings.model || "gpt-4o-mini";
  document.getElementById("set-apikey").value = settings.apiKey || "";
  const preset = PROVIDER_PRESETS[settings.provider || "openai"];
  if (preset?.keyHint) document.getElementById("set-apikey").placeholder = preset.keyHint;
  document.getElementById("db-path-text").textContent = health.dbPath;
}

function readSettingsForm() {
  return {
    myBio: document.getElementById("set-bio").value,
    defaultReminderDays: Number(document.getElementById("set-days").value) || 3,
    provider: document.getElementById("set-provider").value,
    apiBaseUrl: document.getElementById("set-baseurl").value.trim(),
    model: document.getElementById("set-model").value.trim(),
    apiKey: document.getElementById("set-apikey").value.trim()
  };
}

// --- Event Wiring ---

document.addEventListener("DOMContentLoaded", async () => {
  document.getElementById("todo-due").value = todayDateInput();

  document.querySelectorAll(".nav-tab").forEach(btn => {
    btn.addEventListener("click", () => switchTab(btn.dataset.tab));
  });

  document.getElementById("check-reminders-btn").addEventListener("click", async () => {
    const res = await api("/api/reminders/check", { method: "POST" });
    showToast(res.count > 0 ? `${res.count} due follow-up(s) added to To-Do` : "No new follow-ups due right now");
    loadTodos();
  });

  document.getElementById("manual-todo-form").addEventListener("submit", async e => {
    e.preventDefault();
    const title = document.getElementById("todo-title").value.trim();
    if (!title) return;
    const dueVal = document.getElementById("todo-due").value;
    await api("/api/todos", {
      method: "POST",
      body: JSON.stringify({
        title,
        notes: document.getElementById("todo-notes").value.trim(),
        dueAt: dueVal ? `${dueVal}T12:00:00Z` : null
      })
    });
    document.getElementById("todo-title").value = "";
    document.getElementById("todo-notes").value = "";
    showToast("Task added");
    await loadTodos();
  });

  document.querySelectorAll("#todo-filters .chip").forEach(btn => {
    btn.addEventListener("click", () => {
      document.querySelectorAll("#todo-filters .chip").forEach(b => b.classList.remove("active"));
      btn.classList.add("active");
      state.todoFilter = btn.dataset.filter;
      loadTodos();
    });
  });

  document.getElementById("todo-search").addEventListener("input", e => {
    state.todoSearch = e.target.value;
    loadTodos();
  });

  // Outreach controls
  document.getElementById("add-linkedin-btn").addEventListener("click", () => openOutreachModal("linkedin"));
  document.getElementById("add-email-btn").addEventListener("click", () => openOutreachModal("email"));

  document.querySelectorAll("[data-view][data-channel]").forEach(btn => {
    btn.addEventListener("click", () => {
      const ch = btn.dataset.channel;
      document.querySelectorAll(`[data-channel="${ch}"]`).forEach(b => b.classList.remove("active"));
      btn.classList.add("active");
      state.outreachView[ch] = btn.dataset.view;
      renderOutreach(ch);
    });
  });

  document.getElementById("linkedin-search").addEventListener("input", e => {
    state.outreachSearch.linkedin = e.target.value;
    loadOutreach("linkedin");
  });

  document.getElementById("email-search").addEventListener("input", e => {
    state.outreachSearch.email = e.target.value;
    loadOutreach("email");
  });

  document.getElementById("modal-close-btn").addEventListener("click", closeOutreachModal);
  document.getElementById("modal-cancel-btn").addEventListener("click", closeOutreachModal);
  document.getElementById("modal-close-bg").addEventListener("click", closeOutreachModal);

  document.getElementById("outreach-form").addEventListener("submit", async e => {
    e.preventDefault();
    const id = document.getElementById("out-id").value;
    const channel = document.getElementById("out-channel").value;
    const sentLocal = document.getElementById("out-sent").value;
    const payload = {
      channel,
      company: document.getElementById("out-company").value.trim(),
      personName: document.getElementById("out-person").value.trim(),
      personRole: document.getElementById("out-role").value.trim(),
      contactInfo: document.getElementById("out-contact").value.trim(),
      jobTitle: document.getElementById("out-job").value.trim(),
      subject: document.getElementById("out-subject").value.trim(),
      messageBody: document.getElementById("out-body").value.trim(),
      status: document.getElementById("out-status").value,
      sentAt: sentLocal ? new Date(sentLocal).toISOString() : null,
      reminderDays: Number(document.getElementById("out-days").value) || 3
    };

    if (id) {
      await api(`/api/outreach/${id}`, { method: "PUT", body: JSON.stringify(payload) });
      showToast("Outreach updated");
    } else {
      await api("/api/outreach", { method: "POST", body: JSON.stringify(payload) });
      showToast(`Saved! Reminder scheduled in ${payload.reminderDays} day(s)`);
    }
    closeOutreachModal();
    await loadOutreach(channel);
    loadTodos();
  });

  // AI Writer controls
  document.querySelectorAll("#ai-mode-tabs .chip").forEach(btn => {
    btn.addEventListener("click", () => {
      document.querySelectorAll("#ai-mode-tabs .chip").forEach(b => b.classList.remove("active"));
      btn.classList.add("active");
      state.aiMode = btn.dataset.mode;
      document.getElementById("ai-warning").classList.add("hidden");
      syncPromptUI();
    });
  });

  document.getElementById("ai-output-body").addEventListener("input", updateCharCounter);
  document.getElementById("ai-generate-btn").addEventListener("click", generateAiMessage);

  document.getElementById("ai-copy-prompt-btn").addEventListener("click", () => {
    const prompt = buildClientSideFilledPrompt();
    navigator.clipboard.writeText(prompt);
    showToast("Filled prompt copied — paste it into ChatGPT Web!");
  });

  document.getElementById("ai-copy-output-btn").addEventListener("click", () => {
    const isEmail = state.aiMode === "email_referral";
    const subject = document.getElementById("ai-output-subject").value.trim();
    const body = document.getElementById("ai-output-body").value;
    const text = isEmail && subject ? `Subject: ${subject}\n\n${body}` : body;
    navigator.clipboard.writeText(text);
    showToast("Copied generated message");
  });

  document.getElementById("ai-mailto-btn").addEventListener("click", () => {
    const subject = encodeURIComponent(document.getElementById("ai-output-subject").value.trim());
    const body = encodeURIComponent(document.getElementById("ai-output-body").value);
    window.location.href = `mailto:?subject=${subject}&body=${body}`;
  });

  document.getElementById("ai-save-tracker-btn").addEventListener("click", async () => {
    const company = document.getElementById("ai-company").value.trim();
    const personName = document.getElementById("ai-person").value.trim();
    if (!company || !personName) {
      showToast("Company and Person Name are required to save");
      return;
    }
    const channel = state.aiMode === "email_referral" ? "email" : "linkedin";
    await api("/api/outreach", {
      method: "POST",
      body: JSON.stringify({
        channel,
        company,
        personName,
        personRole: document.getElementById("ai-role").value.trim(),
        jobTitle: document.getElementById("ai-job").value.trim(),
        subject: channel === "email" ? document.getElementById("ai-output-subject").value.trim() : "",
        messageBody: document.getElementById("ai-output-body").value.trim(),
        status: "sent"
      })
    });
    showToast(`Saved to ${channel === "linkedin" ? "LinkedIn" : "Email"} Tracker with 3-day reminder!`);
    loadOutreach(channel);
  });

  document.getElementById("save-prompt-btn").addEventListener("click", async () => {
    const updated = await api(`/api/prompts/${state.aiMode}`, {
      method: "PUT",
      body: JSON.stringify({
        systemPrompt: document.getElementById("prompt-system").value,
        userPromptTemplate: document.getElementById("prompt-user").value
      })
    });
    state.prompts[state.aiMode] = updated;
    showToast("Prompt template saved");
  });

  document.getElementById("reset-prompt-btn").addEventListener("click", async () => {
    const reset = await api(`/api/prompts/${state.aiMode}/reset`, { method: "POST" });
    state.prompts[state.aiMode] = reset;
    syncPromptUI();
    showToast("Prompt reset to default");
  });

  // Settings controls
  document.getElementById("set-provider").addEventListener("change", e => {
    const preset = PROVIDER_PRESETS[e.target.value];
    if (preset) {
      if (preset.url) document.getElementById("set-baseurl").value = preset.url;
      if (preset.model) document.getElementById("set-model").value = preset.model;
      if (preset.keyHint) document.getElementById("set-apikey").placeholder = preset.keyHint;
    }
  });

  document.getElementById("toggle-key-btn").addEventListener("click", () => {
    const inp = document.getElementById("set-apikey");
    const btn = document.getElementById("toggle-key-btn");
    const hidden = inp.type === "password";
    inp.type = hidden ? "text" : "password";
    btn.textContent = hidden ? "Hide" : "Show";
  });

  document.getElementById("settings-form").addEventListener("submit", async e => {
    e.preventDefault();
    state.settings = await api("/api/settings", {
      method: "PUT",
      body: JSON.stringify(readSettingsForm())
    });
    showToast("Settings saved");
  });

  document.getElementById("test-ai-btn").addEventListener("click", async () => {
    const resEl = document.getElementById("test-ai-result");
    resEl.textContent = "Testing connection...";
    try {
      const res = await api("/api/ai/test", {
        method: "POST",
        body: JSON.stringify(readSettingsForm())
      });
      resEl.textContent = res.message;
    } catch (err) {
      resEl.textContent = `Error: ${err.message}`;
    }
  });

  // Initial load
  await Promise.all([loadTodos(), loadSettings(), loadPrompts()]);
});
