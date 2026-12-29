<div align="center">

# 🎓 Technion MCP

**Ask Claude about your Technion studies in plain language.**
One read-only MCP server for the Technion sites you use every day: deadlines, assignments, grades, exams, course files and announcements.

![.NET 11](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white)
![C# 15](https://img.shields.io/badge/C%23-15-239120?logo=csharp&logoColor=white)
![MCP](https://img.shields.io/badge/MCP-server-black)
![Read-only](https://img.shields.io/badge/Technion%20sites-read--only-blue)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)

[Supported sites](#-supported-sites) · [Moodle token](#-1-get-your-moodle-token) · [GR++](#-1b-optional-gr) · [Grades](#-1c-optional-technion-grades-site) · [Run locally](#-2-run-it-locally) · [Daily export](#-2b-optional-daily-export-from-your-own-pc) · [Security](#-3-how-the-endpoint-is-protected) · [Deploy](#-4-deploy-to-azure-container-apps) · [Add to Claude](#-5-add-it-to-claude)

</div>

---

## ✨ What it does

A small ASP.NET Core MCP server (C#, .NET 11, official `ModelContextProtocol.AspNetCore` SDK) that lets Claude **read** your own data across Technion websites. It never submits, posts or changes anything. Each site is an independent source with its own tools. Configure at least one; the others stay off.

### 🌐 Supported sites

| Site | What Claude can read | Sign-in | Setup |
|---|---|---|---|
| **Moodle** | Courses, deadlines, assignments, course files, grades, calendar, announcements | Personal web service token (or calendar export URL) | [Step 1](#-1-get-your-moodle-token) |
| **GR++** (CS grades) | Homework, exam dates, grades, course announcements | Technion username and password | [Step 1b](#-1b-optional-gr) |
| **Technion grades** (grades.technion.ac.il) | Final grades per semester, every grade item and exam moed of a course, publication dates | Technion username and password | [Step 1c](#-1c-optional-technion-grades-site) |

More Technion sites can be added as further tool sets next to these.

> 💬 *"What's due this week?"* · *"When is my next exam?"* · *"What are my grades so far in Calculus?"*

```text
 Claude ──HTTPS + access key──▶ Technion MCP ─┬─ token ───────────▶ Moodle
                                              ├─ login (read-only) ─▶ GR++
                                              └─ login (read-only) ─▶ Technion grades
```

### 📚 Moodle tools (9)

| Tool | What it returns | Moodle function |
|---|---|---|
| `moodle_get_profile` | Your name, user id, site and version (connection check) | `core_webservice_get_site_info` |
| `moodle_list_courses` | Current courses (or all with `includePast`) and their ids | `core_enrol_get_users_courses` |
| `moodle_get_upcoming_deadlines` | The Timeline: what's due in the next N days, soonest first | `core_calendar_get_action_events_by_timesort` |
| `moodle_get_calendar_events` | Course, group, site and personal events in a window | `core_calendar_get_calendar_events` |
| `moodle_list_assignments` | Assignments with open, due and cut-off dates and instructions | `mod_assign_get_assignments` |
| `moodle_get_assignment_status` | Submitted or not, grading status, grade and feedback | `mod_assign_get_submission_status` |
| `moodle_get_course_contents` | Sections, activities and file names | `core_course_get_contents` |
| `moodle_get_grades` | Course totals, or every grade item in one course | `gradereport_overview_get_course_grades`, `gradereport_user_get_grade_items` |
| `moodle_get_course_announcements` | Latest posts in a course's Announcements forum | `mod_forum_get_forums_by_courses`, `mod_forum_get_forum_discussions` |

> 🕒 Dates come back in Israel time with an offset (e.g. `2026-12-15T23:59:00+02:00`). Hebrew course names stay readable.

---

## 🔑 1. Get your Moodle token

The server talks to Moodle's web service API with a personal token, the same kind the official Moodle app uses (service `moodle_mobile_app`). Technion Moodle signs you in with your Technion account (SSO), so the username/password route (`login/token.php`) won't work. Try these in order.

> [!NOTE]
> This year's site is `https://moodle26.technion.ac.il` (Moodle תשפ״ז).

### ⚡ Option A: Security keys page (fastest)

1. Sign in to Moodle in your browser.
2. Open `https://moodle26.technion.ac.il/user/managetoken.php` (profile menu > Preferences > Security keys).
3. If there's a row for **Moodle mobile web service**, copy its key. That's your token.

The row often appears only after you've signed in once with the Moodle app on your phone. If the page is empty or missing, use option B.

### 🔗 Option B: The app's SSO sign-in link

This is the exact flow the Moodle app uses, done in a desktop browser.

1. Sign in to Moodle in Chrome or Edge.
2. Open DevTools (F12) on the **Console** tab, keep it open, and in the same tab go to:

   ```
   https://moodle26.technion.ac.il/admin/tool/mobile/launch.php?service=moodle_mobile_app&passport=12345&urlscheme=moodlemobile
   ```

3. Moodle redirects to `moodlemobile://token=...`. The browser can't open that, so the Console shows an error like `Failed to launch 'moodlemobile://token=SGVsbG8...'`. (Or find it on the **Network** tab: the `launch.php` response's `Location` header.)
4. Copy the whole `moodlemobile://token=...` link and decode it:

   ```bash
   dotnet run --project src -- decode-token "moodlemobile://token=PASTE_HERE"
   ```

   It prints the token. (The link is base64 of `signature:::token:::privatetoken`; only the middle part is needed.) A valid token is 32 hex characters. If yours is much longer or starts with `moodlemobile://`, you stored the link instead of the decoded token, and Moodle will answer `invalidtoken`.

If `launch.php` says mobile services aren't enabled, the site doesn't give students tokens. Use option C.

### 📅 Option C: Calendar export only (no token)

Moodle > Calendar > **Export calendar** > choose "All courses" and a time range > **Get calendar URL**. Put that URL in `Moodle__CalendarExportUrl`. With only this set, `moodle_get_upcoming_deadlines` and `moodle_get_calendar_events` work from the feed and the other tools explain that a token is needed. You can also set both: the token is used first.

### 🛡️ Keep the token safe

> [!WARNING]
> The token can do everything the Moodle app can do as you, including submitting work. This server only calls read functions, but treat the token like a password: never commit it.

To revoke it, press **Reset** next to it on the Security keys page. Tokens can also expire (the site decides how long), and then tools answer `invalidtoken`; get a new one the same way.

---

## 📊 1b. Optional: GR++

_Technion CS grades site._

The same server can also read [GR++](https://grades.cs.technion.ac.il/): homework, exam dates, grades and course announcements for your CS courses. GR++ has no API or token, only a username and password form, so the server signs in as you and reads the pages (read-only: it never marks homework done or submits anything).

| Tool | What it returns |
|---|---|
| `grp_list_courses` | CS courses you're registered to in a semester (with 8-digit course numbers) |
| `grp_get_homeworks` | Assignments, soonest due first, with file names and how many classmates marked them done |
| `grp_get_exams` | Exam dates (moed A/B), when grades are due and when they were published |
| `grp_get_grades` | Your published grades per course, next to the course average |
| `grp_get_announcements` | Latest staff announcements of one course |

Set `GradesPlus__Username` and `GradesPlus__Password` (your Technion account; both are secrets, use user-secrets or Container Apps secrets). Semesters are codes: academic start year plus `01` winter, `02` spring, `03` summer (`202601` = winter 2026-27). The default is the current one. After a rejected login the server waits 5 minutes before trying again, so a wrong password can't lock your account.

> [!CAUTION]
> The server holds your Technion password, and GR++ keeps its session in the URL (`?COOKIE=...`). Run it only somewhere you trust, and rotate the password if the config leaks. The parsers read the pages' tables by their Hebrew headings, so a redesign of GR++ may need a parser update.

---

## 🎯 1c. Optional: Technion grades site

_The official student grades portal, [grades.technion.ac.il](https://grades.technion.ac.il/login.aspx)._

Like GR++, it has no API: you sign in with your Technion username and password on a web form, so the server signs in as you and reads the pages. It is read-only. It only opens the course list and course grade pages; it never changes anything.

| Tool | What it returns |
|---|---|
| `grades_list_courses` | Every course with a grades page, newest semester first, with 8-digit course numbers |
| `grades_get_course_grades` | All grade items of one course: final grade, exam moed A/B, homework, with exam dates, publication dates and whether an exam scan exists |
| `grades_get_semester_grades` | The final grade of every course in one semester (default: the newest) |
| `grades_get_histogram` | Class statistics (students, pass/fail, min, max, average, median, std dev, quartiles), your own grade and the histogram chart image of one grade item |

Set `Grades__Username` and `Grades__Password` (secrets: use user-secrets or Container Apps secrets). Semesters use the same codes as GR++: academic start year plus `01` winter, `02` spring, `03` summer (`202503` = summer 2025/26). After a rejected login the server waits 5 minutes before trying again, so a wrong password can't lock your account.

> [!CAUTION]
> The server holds your Technion password. Run it only somewhere you trust, and rotate the password if the config leaks. The parsers read the pages' tables by their Hebrew headings, so a redesign of the site may need a parser update.

---

## 🚀 2. Run it locally

You need the .NET 11 SDK or newer (the project targets `net11.0`).

```bash
cd src
dotnet user-secrets set "Moodle:Token" "YOUR_TOKEN"
dotnet user-secrets set "Mcp:AccessKey" "$(dotnet run -- new-key)"
dotnet run -- --environment Development --urls http://localhost:5000
```

> [!TIP]
> Keep the `--` before `--environment`. Without it, `dotnet run` does not pass the flag to the app, which then starts in Production, skips user secrets and fails with "Set Moodle__Token". Setting `ASPNETCORE_ENVIRONMENT=Development` instead also works.

`Moodle:BaseUrl` already defaults to `https://moodle26.technion.ac.il` in `appsettings.json`. The server refuses to start without an access key of 24+ characters, a base URL, and at least one data source: a Moodle token or calendar URL, GR++ credentials, or Technion grades credentials.

Test it with the MCP Inspector:

```bash
npx @modelcontextprotocol/inspector
```

Choose transport **Streamable HTTP**, URL `http://localhost:5000/mcp`, and add the header `Authorization: Bearer YOUR_ACCESS_KEY`. Call `moodle_get_profile` first.

### ⚙️ Configuration

| Setting | Env var | Notes |
|---|---|---|
| `Moodle:BaseUrl` | `Moodle__BaseUrl` | e.g. `https://moodle26.technion.ac.il` |
| `Moodle:Token` | `Moodle__Token` | Secret |
| `Moodle:CalendarExportUrl` | `Moodle__CalendarExportUrl` | Optional, secret (it has a key in it) |
| `Moodle:TimeZone` | `Moodle__TimeZone` | Default `Asia/Jerusalem` |
| `GradesPlus:Username` | `GradesPlus__Username` | Optional, secret. Technion username for GR++ |
| `GradesPlus:Password` | `GradesPlus__Password` | Optional, secret |
| `GradesPlus:BaseUrl` | `GradesPlus__BaseUrl` | Default `https://grades.cs.technion.ac.il` |
| `Grades:Username` | `Grades__Username` | Optional, secret. Technion username for grades.technion.ac.il |
| `Grades:Password` | `Grades__Password` | Optional, secret |
| `Grades:BaseUrl` | `Grades__BaseUrl` | Default `https://grades.technion.ac.il` |
| `Mcp:AccessKey` | `Mcp__AccessKey` | Secret, 24+ chars. `dotnet run -- new-key` makes one |
| `Notion:Token` | `Notion__Token` | Secret. Only for [the daily export](#-2b-optional-daily-export-from-your-own-pc) |
| `Notion:PageId` | `Notion__PageId` | The export page's id or link. Only for the daily export |

---

## 🏠 2b. Optional: daily export from your own PC

Since December 2026 the Technion sites don't answer connections from outside Israel, so a server hosted abroad can't read them. The `export` command runs on a computer in Israel instead. It reads Moodle and GR++, and replaces the content of one private Notion page that Claude can read through its Notion connector.

It exports deadlines, courses, assignments with their submission status, exam dates and announcements, under the names of the MCP tools. Grades are left out. Your Moodle token and Technion password stay on the PC and never appear in the export. The page opens with an `export_status` block that says when the data was read and whether each site worked.

These steps are for Windows, in PowerShell, and need the .NET 11 SDK.

**1. Make the Notion page and its token**

1. In Notion, create a private page, e.g. "Technion export". Leave it empty: each run replaces everything on it.
2. In the [Notion developer portal](https://app.notion.com/developers/connections), choose **New connection**, pick **API token** as the authentication method and create it.
3. On its **Configuration** tab, leave only the update content capability on, and copy the **API token**.
4. On its **Content access** tab, choose **Edit access** and select only the export page.

**2. Store the settings on the PC**

```powershell
cd src
dotnet user-secrets set "Moodle:Token" "YOUR_TOKEN"
dotnet user-secrets set "GradesPlus:Username" "YOUR_USER"
dotnet user-secrets set "GradesPlus:Password" "YOUR_PASSWORD"
dotnet user-secrets set "Notion:Token" "YOUR_NOTION_TOKEN"
dotnet user-secrets set "Notion:PageId" "LINK_TO_THE_EXPORT_PAGE"
```

User secrets are kept in your Windows profile, outside the repo, but not encrypted. The export doesn't need `Mcp:AccessKey`.

**3. Try it**

```powershell
dotnet publish -c Release -o "$env:LOCALAPPDATA\technion-mcp"
& "$env:LOCALAPPDATA\technion-mcp\TechnionMcp.exe" export --print   # shows the result, sends nothing
& "$env:LOCALAPPDATA\technion-mcp\TechnionMcp.exe" export           # saves it to the Notion page
```

Publish again after you pull a new version.

**4. Run it every day**

```powershell
$action   = New-ScheduledTaskAction -Execute "$env:LOCALAPPDATA\technion-mcp\TechnionMcp.exe" -Argument "export"
$triggers = (New-ScheduledTaskTrigger -Daily -At "06:05"), (New-ScheduledTaskTrigger -Daily -At "22:00")
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -WakeToRun -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 10)
Register-ScheduledTask -TaskName "Technion export" -Action $action -Trigger $triggers -Settings $settings
Start-ScheduledTask -TaskName "Technion export"   # test run
```

The evening run is a backup for mornings when the PC is off.

| At 06:05 the PC is... | What happens |
|---|---|
| On, and you're signed in (locked is fine) | The export runs. A console window may show for a moment. |
| Asleep | Windows wakes it to run, if wake timers are allowed in the power plan. |
| Off, or nobody is signed in | Nothing runs until you're back; Windows then starts the missed run, usually after about 10 minutes. Until then the page holds the last export, with its own date. |

If no site answers, the command tries three times and then leaves the last export as it is. To see why a run failed, run `export` by hand. Its exit code, which Task Scheduler shows as **Last Run Result**, is `0` when everything was saved, `1` when it was saved with something missing, and `2` when nothing was saved.

---

## 🔒 3. How the endpoint is protected

Everything except `/health` answers **404** unless the request carries the access key, in one of two ways:

- `POST /mcp` with `Authorization: Bearer {AccessKey}`, for the Inspector, Claude Code and scripts.
- `POST /k/{AccessKey}/mcp`, for Claude's custom connectors, which take only a URL.

The second form puts the key in the URL, so treat that URL as the secret. To rotate it, set a new `Mcp__AccessKey` and update the connector. A proper OAuth login would be the next step if you ever share this with other people; for a single-user server the secret URL is the usual approach.

---

## ☁️ 4. Deploy to Azure Container Apps

> [!IMPORTANT]
> Since December 2026 the Technion sites don't answer from outside Israel, so the tools time out on a server hosted abroad. Use [the daily export](#-2b-optional-daily-export-from-your-own-pc) from a PC in Israel instead.

Claude connects from the internet, so the server needs a public `https` address. Container Apps gives you one, scales to zero, and its free monthly grant easily covers one person's use.

```bash
az login
az group create -n technion-mcp-rg -l germanywestcentral

# Creates the app with public HTTPS ingress, from a sample image until CI deploys the real one
az containerapp env create -n technion-mcp-env -g technion-mcp-rg -l germanywestcentral
az containerapp create -n technion-mcp -g technion-mcp-rg --environment technion-mcp-env \
  --image mcr.microsoft.com/dotnet/samples:aspnetapp --ingress external --target-port 8080

# Store secrets as Container Apps secrets, then point env vars at them
az containerapp secret set -n technion-mcp -g technion-mcp-rg \
  --secrets moodle-token=YOUR_TOKEN access-key=YOUR_ACCESS_KEY gr-user=YOUR_USER gr-pass=YOUR_PASSWORD
az containerapp update -n technion-mcp -g technion-mcp-rg --set-env-vars \
  Moodle__BaseUrl=https://moodle26.technion.ac.il \
  Moodle__Token=secretref:moodle-token \
  Mcp__AccessKey=secretref:access-key

# Your address
az containerapp show -n technion-mcp -g technion-mcp-rg --query properties.configuration.ingress.fqdn -o tsv
```

Once the first deploy (below) is done, check it: `curl https://YOUR_FQDN/health` should print `"ok"`. Container Apps isn't offered in Israel Central, so these commands use Germany West Central. Any region that offers Container Apps works.

### 🔁 Deploy on every push to main (GitHub Actions)

After the first `az containerapp create`, CI can ship each push to `main` for you: the `deploy` job in `.github/workflows/ci.yml` runs after build, tests and the image build pass, pushes the image to GitHub Container Registry (`ghcr.io`) tagged with the commit SHA, points the container app at it, and checks `/health`. It signs in to Azure with OpenID Connect, so no Azure password is stored in GitHub. Until the variables below are set, the job is skipped.

One-time setup (names match the commands above; use your own):

```bash
# An identity for GitHub Actions, trusted only for pushes to main of this repo.
# GitHub puts the owner's and repo's numeric ids in the token subject
# (repo:owner@OWNER_ID/repo@REPO_ID:...), so a recreated repo with the same name can't match.
OWNER_ID=$(gh api repos/talisraeli/technion-mcp --jq .owner.id)
REPO_ID=$(gh api repos/talisraeli/technion-mcp --jq .id)
APP_ID=$(az ad app create --display-name technion-mcp-github --query appId -o tsv)
az ad sp create --id "$APP_ID"
az ad app federated-credential create --id "$APP_ID" --parameters "{
  \"name\": \"github-main\",
  \"issuer\": \"https://token.actions.githubusercontent.com\",
  \"subject\": \"repo:talisraeli@$OWNER_ID/technion-mcp@$REPO_ID:ref:refs/heads/main\",
  \"audiences\": [\"api://AzureADTokenExchange\"]
}"

# Least access: update this one app
CA_ID=$(az containerapp show -n technion-mcp -g technion-mcp-rg --query id -o tsv)
az role assignment create --assignee "$APP_ID" --role Contributor --scope "$CA_ID"
```

In the portal, the federated credential's **GitHub Actions deploying Azure resources** scenario asks for the same Organization ID and Repository ID. Contributor is scoped to the container app alone: the built-in Container Apps Contributor role can't read the app itself (it has `containerApps/*/read` but not `containerApps/read`), so `az containerapp update` reports that the app doesn't exist.

Then in GitHub, **Settings > Secrets and variables > Actions**:

| Kind | Name | Value |
|---|---|---|
| Secret | `AZURE_CLIENT_ID` | `$APP_ID` from above |
| Secret | `AZURE_TENANT_ID` | `az account show --query tenantId -o tsv` |
| Secret | `AZURE_SUBSCRIPTION_ID` | `az account show --query id -o tsv` |
| Variable | `AZURE_CONTAINER_APP` | e.g. `technion-mcp` |
| Variable | `AZURE_RESOURCE_GROUP` | e.g. `technion-mcp-rg` |

A new `ghcr.io` package is private, so the first deploy fails: change the package's visibility to **Public** in its **Package settings**, then re-run the failed job.

The app's secrets and env vars (`Moodle__Token`, `Mcp__AccessKey` and so on) stay in Container Apps; a deploy only changes the image.

Azure App Service works too (Linux, .NET 11, set the same settings as app settings). Any Docker host works with the included `Dockerfile` (`docker build -t technion-mcp . && docker run -p 8080:8080 -e ... technion-mcp`).

The image holds a native executable, compiled with [Native AOT](https://learn.microsoft.com/dotnet/core/deploying/native-aot/), so a server that scaled to zero wakes up faster and uses less memory. `dotnet run` and the plain `dotnet publish` of the daily export still use the regular runtime, so the PC needs only the .NET SDK. Native AOT can't build JSON code at run time: add every new type a tool returns to `Tools/ToolJson.cs`.

---

## 🤖 5. Add it to Claude

1. In Claude, open **Settings > Plugins** (or **Connections**, or **Connectors** on claude.ai) and choose **Add custom connector**.
2. Name: `Technion MCP`.
3. URL: `https://YOUR_FQDN/k/YOUR_ACCESS_KEY/mcp`
4. Leave the OAuth fields empty and save.

Then ask something like "what's due this week?", "what did the TA announce in Data Structures?" or "when is my next exam?".

---

## 🗂️ Project layout

```
src/
  Program.cs                 config checks, DI, MCP over stateless Streamable HTTP
  AccessKeyMiddleware.cs     bearer or key-in-path check, 404 otherwise
  TokenTools.cs              `decode-token` and `new-key` commands
  SiteServices.cs            registers the site clients, for the server and the export
  Export/                    `export` command: reads the sites, writes the Notion page
  Moodle/MoodleClient.cs     REST calls to webservice/rest/server.php, error mapping
  Moodle/CalendarFeedClient.cs  iCal export reader (no-token fallback)
  Moodle/TimeFormat.cs       unix time to local ISO, HTML to plain text
  Tools/MoodleTools.cs       the nine Moodle MCP tools
  Tools/GradesPlusTools.cs   the five GR++ MCP tools
  Tools/GradesTools.cs       the three Technion grades MCP tools
  Tools/ToolRunner.cs        error handling shared by all tool sets
  Tools/ToolJson.cs          the types the tools return, for build-time JSON code
  GradesPlus/                GR++ login client, HTML parser, semester codes
  Grades/                    grades.technion.ac.il login client, HTML parser, semester codes
tests/TechnionMcp.Tests/    NUnit tests (parsers on HTML fixtures, client login flows)
Dockerfile
```
