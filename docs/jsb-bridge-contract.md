# JobSearchBuilder → CV builder bridge, contract v1

This app (NewAI_CV_builder) runs a small HTTP endpoint on the local machine so that
[JobSearchBuilder](https://github.com/bigboybamo/JobSearchBuilder) can send it a job. The CV builder then
puts the job into the resume job description box. The user still reviews the text and clicks
**Tailor with AI** themselves.

**A job from JobSearchBuilder is always for CV PDF generation.** It never goes to the Upwork proposal or
cover letter side of the app, and there is no field to change that. See issue #37 and
bigboybamo/JobSearchBuilder#67.

The same file should live in both repos. If one side changes, update both copies.

## Settings (CV builder `.env`)

| Variable | Default | Meaning |
|---|---|---|
| `JSB_BRIDGE_ENABLED` | off | `true` to start the endpoint when the app opens |
| `JSB_BRIDGE_PORT` | `5187` | Port on `127.0.0.1`, from 1024 to 65535 |
| `JSB_BRIDGE_TOKEN` | none | Shared secret, at least 16 characters. JobSearchBuilder must use the same value |

To create a token in PowerShell:

```powershell
[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```

JobSearchBuilder needs the same port and token in its own settings (`appsettings.json`), for example
`CvBuilderBridge:BaseUrl` = `http://127.0.0.1:5187/` and `CvBuilderBridge:Token`.

## Rules for every request

- Address: `http://127.0.0.1:<port>/`. The endpoint listens on 127.0.0.1 only. The `Host` header must be
  `127.0.0.1:<port>` or `localhost:<port>`.
- Header `Authorization: Bearer <token>`. A missing or wrong token gets **401**.
- **No `Origin` header.** Browsers add one, and a request with it gets **403**. This stops web pages in Edge
  from sending jobs. .NET `HttpClient` doesn't add `Origin`, so don't set it.
- There is no CORS support, on purpose.

## `GET /api/v1/health`

Checks that the CV builder is running and the token is right.

```json
200 OK
{ "status": "ok", "version": 1, "processId": 12345 }
```

JobSearchBuilder can pass `processId` to `AllowSetForegroundWindow` just before posting a job, so that
Windows lets the CV builder come to the front instead of only flashing its taskbar button.

## `POST /api/v1/jobs`

`Content-Type: application/json`, body at most 256 KB (UTF-8).

```json
{
  "version": 1,
  "url": "https://boards.greenhouse.io/contoso/jobs/123",
  "title": "Senior .NET Developer",
  "company": "Contoso",
  "location": "Remote (UK)",
  "jobDescription": "Full job description text as read from the page..."
}
```

| Field | Required | Limit | Notes |
|---|---|---|---|
| `version` | yes | must be `1` | Anything else gets 400 |
| `url` | no | 2048 chars | Absolute `http` or `https` address |
| `title` | no* | 300 chars | Shown in the replace prompt and status bar |
| `company` | no* | 300 chars | Shown in the replace prompt and status bar |
| `location` | no | 300 chars | |
| `jobDescription` | no* | 100,000 chars | The page text. JobSearchBuilder reads it from the Edge tab through OpenCLI |

\* At least one of `title`, `company` or `jobDescription` must be present. Blank strings count as missing,
and values are trimmed. Unknown fields are ignored, so new optional fields can be added without
changing the version.

If `jobDescription` is missing, the box gets the title, company, location and URL as lines, and the
user pastes the description underneath.

### What happens in the CV builder

1. If a resume tailoring run, a queued or running CV PDF generation, or any dialog is in progress, nothing
   changes and the reply is `busy`. An Upwork proposal in progress does not block, because it uses
   separate boxes.
2. The window comes to the front.
3. If the resume job description box already has text, the user is asked whether to replace it (default No).
   **The HTTP reply waits for that answer**, so use a client timeout of about 2 minutes.
4. The text goes into the resume job description box only. The proposal and cover letter boxes are never
   touched, and generated output is never cleared.
5. The CV PDF for this job is saved in its own subfolder of the download folder (see below), so CVs for
   several jobs sit side by side and don't overwrite each other.

### Where the CV is saved

`RESUME_DOWNLOAD_PATH\<job folder>\RESUME_FILE_NAME`, for example
`C:\Users\me\Downloads\senior-software-engineer-amazon\MyCV.pdf`.

The job folder is made from `title` then `company`: lowercased, every run of characters other than `a-z`
and `0-9` becomes one hyphen, leading and trailing hyphens are removed, and it is cut to 80 characters.
Windows reserved names such as `con` get `-job` added. If neither title nor company has any letters or
digits, the folder is `job-<yyyyMMdd-HHmmss>`. Sending the same title and company again reuses the same
folder, so the newest CV replaces the older one for that job.

**Don't rebuild this path in JobSearchBuilder.** The `applied` reply carries the full path as `cvPath`.
The file appears there only after the user clicks **Tailor with AI** and the PDF finishes, so check that
the file exists (and is newer than the request) before attaching it.

The folder applies until the resume box is emptied (the Clear button or deleting the text) or another job
arrives. CVs made without a JobSearchBuilder job still go straight into `RESUME_DOWNLOAD_PATH`.

### Replies

| Status code | Body `status` | Meaning |
|---|---|---|
| 200 | `applied` | The job is in the CV builder. `cvPath` is where its CV will be saved (absent if the download settings are missing) |
| 409 | `busy` | The CV builder is in the middle of something. Try again later |
| 409 | `declined` | The user kept their existing text |
| 400 | `error` | Invalid body, with `error` explaining why |
| 401 | `error` | Missing or wrong token |
| 403 | `error` | `Origin` header present |
| 404 / 405 | `error` | Wrong path or method |
| 413 | `error` | Body over 256 KB |
| 415 | `error` | Body not sent as `application/json` |
| 500 | `error` | Unexpected failure in the CV builder (details in its log) |

Every reply body is JSON: `{ "status": "...", "error": "..." }`, where `error` is only present when there
is something to say. An `applied` reply looks like:

```json
{ "status": "applied", "cvPath": "C:\\Users\\me\\Downloads\\senior-software-engineer-amazon\\MyCV.pdf" }
``` Connection refused means the CV builder isn't running or the bridge is off.

## Trying it by hand

With the app running and the bridge enabled:

```powershell
$headers = @{ Authorization = "Bearer $env:JSB_BRIDGE_TOKEN" }
Invoke-RestMethod http://127.0.0.1:5187/api/v1/health -Headers $headers

$job = @{ version = 1; title = "Senior .NET Developer"; company = "Contoso"; jobDescription = "Build things." } | ConvertTo-Json
Invoke-RestMethod http://127.0.0.1:5187/api/v1/jobs -Method Post -Headers $headers -ContentType 'application/json' -Body $job
```

## Privacy

Neither side logs the job description text or document contents. The CV builder logs the company,
title, description length and outcome.

## Not in v1

Telling JobSearchBuilder when the PDF is ready (it gets the path up front and checks for the file), job ids
and polling, and cancelling from JobSearchBuilder.
These are workflow (2) in #37 and will need contract v2.
