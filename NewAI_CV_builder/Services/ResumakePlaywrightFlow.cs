using Microsoft.Playwright;
using NewAI_CV_builder.Utilities;
using Serilog;
using System.Net;
using System.Text;
using System.Text.Json;

namespace NewAI_CV_builder.Services
{
    public static class ResumakePlaywrightFlow
    {
        /// <summary>
        /// Takes resume JSON (JSON Resume schema), renders it into a styled HTML
        /// document (ported from generate_resume.py) and prints it to a PDF at
        /// <see cref="ResumePdfRequest.OutputPdfFilePath"/> using headless Chromium via Playwright.
        /// All highlights from every job are always rendered — nothing is dropped.
        /// Cancelling via <paramref name="cancellationToken"/> throws
        /// <see cref="OperationCanceledException"/> and removes any half-written PDF.
        /// <see cref="ResumePdfRequest.AccentColor"/> is a hex colour for section headers, links,
        /// the header underline and skill tags; leave it unset for the default blue.
        /// </summary>
        public static async Task GeneratePdfFromJsonAsync(
            ResumePdfRequest request,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);

            var resumeJson = request.ResumeJson;
            var outputPdfFilePath = request.OutputPdfFilePath;
            var headless = request.Headless;

            if (string.IsNullOrWhiteSpace(resumeJson))
                throw new ArgumentException("Resume JSON is empty.", nameof(resumeJson));

            if (string.IsNullOrWhiteSpace(outputPdfFilePath))
                throw new ArgumentException("Output path is empty.", nameof(outputPdfFilePath));

            // Ensure we got a FILE path, not a folder
            var outputDir = Path.GetDirectoryName(outputPdfFilePath);
            if (string.IsNullOrWhiteSpace(outputDir))
                throw new ArgumentException("Output path must include a directory and filename (e.g. C:\\Users\\...\\Downloads\\resume.pdf)");

            // Rejects anything that is not a plain hex colour before it can reach the stylesheet.
            var accent = ResumeAccentColor.Normalize(request.AccentColor);

            Directory.CreateDirectory(outputDir);

            cancellationToken.ThrowIfCancellationRequested();

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(resumeJson);
            }
            catch (JsonException ex)
            {
                Log.Error(ex, "Resume JSON could not be parsed.");
                throw new ArgumentException("Resume JSON is not valid JSON.", nameof(resumeJson), ex);
            }

            try
            {
                var html = RenderHtml(document.RootElement, accent);

                Log.Information("Rendering resume PDF via headless Chromium to {OutputPath} with AccentColor={AccentColor}...", outputPdfFilePath, accent);

                // The Playwright APIs below take no CancellationToken, so cancellation is
                // honoured at the boundary of each expensive step instead.
                cancellationToken.ThrowIfCancellationRequested();
                using var playwright = await Playwright.CreateAsync().ConfigureAwait(false);

                // PDF generation requires headless Chromium.
                cancellationToken.ThrowIfCancellationRequested();
                await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
                {
                    Headless = headless
                }).ConfigureAwait(false);

                var page = await browser.NewPageAsync().ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();
                await page.SetContentAsync(html, new PageSetContentOptions
                {
                    WaitUntil = WaitUntilState.NetworkIdle
                }).ConfigureAwait(false);

                // The @page rule in the HTML defines A4 + margins; honour it via PreferCSSPageSize.
                cancellationToken.ThrowIfCancellationRequested();
                await page.PdfAsync(new PagePdfOptions
                {
                    Path = outputPdfFilePath,
                    PrintBackground = true,
                    PreferCSSPageSize = true
                }).ConfigureAwait(false);

                await browser.CloseAsync().ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();

                var fi = new FileInfo(outputPdfFilePath);
                if (!fi.Exists || fi.Length == 0)
                    throw new IOException("Generated PDF is empty (0 bytes).");

                Log.Information("Resume PDF written ({Bytes} bytes) to {OutputPath}.", fi.Length, outputPdfFilePath);
            }
            catch (OperationCanceledException)
            {
                Log.Information("PDF generation cancelled before completion for {OutputPath}.", outputPdfFilePath);
                DeleteIncompletePdf(outputPdfFilePath);
                throw;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error in GeneratePdfFromJsonAsync method.");
                throw;
            }
            finally
            {
                document.Dispose();
            }
        }

        public static async Task GenerateCoverLetterPdfAsync(
            CoverLetterPdfRequest request,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(request.CoverLetter);

            if (string.IsNullOrWhiteSpace(request.ResumeJson))
                throw new ArgumentException("Resume JSON is empty.", nameof(request.ResumeJson));

            if (string.IsNullOrWhiteSpace(request.OutputPdfFilePath))
                throw new ArgumentException("Output path is empty.", nameof(request.OutputPdfFilePath));

            var outputDir = Path.GetDirectoryName(request.OutputPdfFilePath);
            if (string.IsNullOrWhiteSpace(outputDir))
                throw new ArgumentException("Output path must include a directory and filename.", nameof(request.OutputPdfFilePath));

            var accent = ResumeAccentColor.Normalize(request.AccentColor);
            Directory.CreateDirectory(outputDir);
            cancellationToken.ThrowIfCancellationRequested();

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(request.ResumeJson);
            }
            catch (JsonException ex)
            {
                Log.Error(ex, "Resume JSON for the cover letter could not be parsed.");
                throw new ArgumentException("Resume JSON is not valid JSON.", nameof(request.ResumeJson), ex);
            }

            try
            {
                var html = RenderCoverLetterHtml(
                    document.RootElement,
                    request.CoverLetter,
                    accent,
                    request.LetterDate);

                Log.Information(
                    "Rendering cover letter PDF to {OutputPath} with AccentColor={AccentColor}...",
                    request.OutputPdfFilePath,
                    accent);

                cancellationToken.ThrowIfCancellationRequested();
                using var playwright = await Playwright.CreateAsync().ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();
                await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
                {
                    Headless = request.Headless
                }).ConfigureAwait(false);

                var page = await browser.NewPageAsync().ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();
                await page.SetContentAsync(html, new PageSetContentOptions
                {
                    WaitUntil = WaitUntilState.NetworkIdle
                }).ConfigureAwait(false);

                cancellationToken.ThrowIfCancellationRequested();
                await page.PdfAsync(new PagePdfOptions
                {
                    Path = request.OutputPdfFilePath,
                    PrintBackground = true,
                    PreferCSSPageSize = true
                }).ConfigureAwait(false);

                await browser.CloseAsync().ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();

                var file = new FileInfo(request.OutputPdfFilePath);
                if (!file.Exists || file.Length == 0)
                    throw new IOException("Generated cover letter PDF is empty (0 bytes).");

                Log.Information(
                    "Cover letter PDF written ({Bytes} bytes) to {OutputPath}.",
                    file.Length,
                    request.OutputPdfFilePath);
            }
            catch (OperationCanceledException)
            {
                Log.Information("Cover letter PDF generation cancelled for {OutputPath}.", request.OutputPdfFilePath);
                DeleteIncompletePdf(request.OutputPdfFilePath);
                throw;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Cover letter PDF generation failed for {OutputPath}.", request.OutputPdfFilePath);
                throw;
            }
            finally
            {
                document.Dispose();
            }
        }

        /// <summary>
        /// Removes an output PDF that was cut short by cancellation. A file that already
        /// carries a complete PDF trailer is left alone — that is a finished document from
        /// this or an earlier run, not debris.
        /// </summary>
        private static void DeleteIncompletePdf(string outputPdfFilePath)
        {
            try
            {
                var file = new FileInfo(outputPdfFilePath);
                if (!file.Exists)
                    return;

                if (file.Length > 0 && IsCompletePdf(outputPdfFilePath))
                {
                    Log.Debug("Leaving complete PDF at {OutputPath} in place after cancellation.", outputPdfFilePath);
                    return;
                }

                file.Delete();
                Log.Information("Deleted incomplete PDF ({Bytes} bytes) at {OutputPath} after cancellation.", file.Length, outputPdfFilePath);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to delete incomplete PDF at {OutputPath} after cancellation.", outputPdfFilePath);
            }
        }

        /// <summary>Checks for the <c>%%EOF</c> trailer that terminates a fully written PDF.</summary>
        private static bool IsCompletePdf(string path)
        {
            const string trailer = "%%EOF";

            try
            {
                using var stream = File.OpenRead(path);
                if (stream.Length < trailer.Length)
                    return false;

                var tailLength = (int)Math.Min(stream.Length, 1024);
                stream.Seek(-tailLength, SeekOrigin.End);

                var buffer = new byte[tailLength];
                stream.ReadExactly(buffer);

                return Encoding.ASCII.GetString(buffer)
                    .TrimEnd('\0', '\r', '\n', ' ')
                    .EndsWith(trailer, StringComparison.Ordinal);
            }
            catch (IOException ex)
            {
                Log.Warning(ex, "Could not read {Path} to check for a PDF trailer; treating it as incomplete.", path);
                return false;
            }
        }

        /// <summary>HTML-escape a value (ports the Python <c>e()</c> helper).</summary>
        private static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

        /// <summary>Reads a string property off an object element, returning "" when absent/null.</summary>
        private static string Str(JsonElement el, string property)
        {
            if (el.ValueKind == JsonValueKind.Object
                && el.TryGetProperty(property, out var value)
                && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString() ?? string.Empty;
            }
            return string.Empty;
        }

        /// <summary>Enumerates an array property, returning an empty sequence when absent.</summary>
        private static IEnumerable<JsonElement> Arr(JsonElement el, string property)
        {
            if (el.ValueKind == JsonValueKind.Object
                && el.TryGetProperty(property, out var value)
                && value.ValueKind == JsonValueKind.Array)
            {
                return value.EnumerateArray();
            }
            return Enumerable.Empty<JsonElement>();
        }

        /// <summary>Reads an array of strings (ignoring null/non-string entries).</summary>
        private static List<string> StrArr(JsonElement el, string property) =>
            Arr(el, property)
                .Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => x.GetString() ?? string.Empty)
                .ToList();

        public static string RenderCoverLetterHtml(
            JsonElement resumeData,
            CoverLetterDocument coverLetter,
            string? accentColor = null,
            DateOnly? letterDate = null)
        {
            ArgumentNullException.ThrowIfNull(coverLetter);

            var accent = ResumeAccentColor.Normalize(accentColor);
            var basics = resumeData.ValueKind == JsonValueKind.Object &&
                         resumeData.TryGetProperty("basics", out var b)
                ? b
                : default;

            var name = Str(basics, "name");
            if (string.IsNullOrWhiteSpace(name))
                name = LastNonEmptyLine(coverLetter.Closing);
            var email = Str(basics, "email");
            var phone = Str(basics, "phone");
            var website = FindLinkedInUrl(basics);
            if (string.IsNullOrWhiteSpace(website))
                website = Str(basics, "website");
            if (string.IsNullOrWhiteSpace(website))
                website = Str(basics, "url");
            var date = (letterDate ?? DateOnly.FromDateTime(DateTime.Today))
                .ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

            var contacts = new[] { email, phone }
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(E)
                .ToList();

            if (!string.IsNullOrWhiteSpace(website))
            {
                var label = website.Replace("https://", "").Replace("http://", "");
                contacts.Add($"<a href=\"{E(website)}\">{E(label)}</a>");
            }

            var contactHtml = string.Join("<span class=\"sep\">|</span>", contacts);
            var paragraphsHtml = string.Concat(coverLetter.Paragraphs.Select(paragraph => $"<p>{E(paragraph)}</p>"));
            var closingHtml = E(coverLetter.Closing)
                .Replace("\r\n", "<br>", StringComparison.Ordinal)
                .Replace("\n", "<br>", StringComparison.Ordinal);

            return $$"""
                <!doctype html>
                <html lang="en"><head><meta charset="utf-8">
                <title>{{E(name)}} — Cover Letter</title>
                <style>
                  @page { size: A4; margin: 18mm 20mm; }
                  * { box-sizing: border-box; }
                  body {
                    font-family: "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif;
                    color: #1f2933; font-size: 10.5pt; line-height: 1.48; margin: 0;
                    -webkit-print-color-adjust: exact; print-color-adjust: exact;
                  }
                  a { color: {{accent}}; text-decoration: none; }
                  header { border-bottom: 2.5px solid {{accent}}; padding-bottom: 8px; margin-bottom: 24px; }
                  h1 { font-size: 21pt; margin: 0; letter-spacing: .4px; color: #0b2545; }
                  .contact { margin-top: 5px; font-size: 9.2pt; color: #52606d; }
                  .sep { color: #cbd2d9; margin: 0 7px; }
                  .date { margin: 0 0 24px; color: #52606d; }
                  .greeting { margin-bottom: 15px; }
                  p { margin: 0 0 14px; }
                  .closing { margin-top: 22px; }
                </style></head><body>
                <header><h1>{{E(name)}}</h1><div class="contact">{{contactHtml}}</div></header>
                <div class="date">{{E(date)}}</div>
                <div class="greeting">{{E(coverLetter.Greeting)}}</div>
                <main>{{paragraphsHtml}}</main>
                <div class="closing">{{closingHtml}}</div>
                </body></html>
                """;
        }

        private static string FindLinkedInUrl(JsonElement basics)
        {
            foreach (var profile in Arr(basics, "profiles"))
            {
                if (string.Equals(Str(profile, "network"), "LinkedIn", StringComparison.OrdinalIgnoreCase))
                    return Str(profile, "url");
            }

            return string.Empty;
        }

        private static string LastNonEmptyLine(string value) => value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault() ?? string.Empty;

        /// <summary>
        /// Builds the polished resume HTML from the parsed JSON.
        /// Direct port of <c>render_html</c> in generate_resume.py, with the accent colour
        /// (default blue when <paramref name="accentColor"/> is omitted) made configurable.
        /// </summary>
        public static string RenderHtml(JsonElement data, string? accentColor = null)
        {
            var palette = ResumeAccentColor.PaletteFor(accentColor);

            var basics = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("basics", out var b)
                ? b
                : default;

            var name = Str(basics, "name");
            var website = Str(basics, "website");
            var contacts = new[] { Str(basics, "email"), Str(basics, "phone") }
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .ToList();

            var sb = new StringBuilder();

            sb.Append($$"""
<!doctype html>
<html lang="en"><head><meta charset="utf-8">
<title>{{E(name)}} — Resume</title>
<style>
  @page { size: A4; margin: 11mm 13mm; }
  * { box-sizing: border-box; }
  body {
    font-family: "Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif;
    color: #1f2933; font-size: 9.5pt; line-height: 1.3; margin: 0;
    -webkit-print-color-adjust: exact; print-color-adjust: exact;
  }
  a { color: {{palette.Accent}}; text-decoration: none; }
  header { border-bottom: 2.5px solid {{palette.Accent}}; padding-bottom: 6px; margin-bottom: 10px; }
  h1 { font-size: 20pt; margin: 0; letter-spacing: .5px; color: #0b2545; }
  .contact { margin-top: 4px; font-size: 9pt; color: #52606d; }
  .contact span { white-space: nowrap; }
  .sep { color: #cbd2d9; margin: 0 6px; }
  section { margin-bottom: 9px; }
  h2 {
    font-size: 10pt; text-transform: uppercase; letter-spacing: 1.2px;
    color: {{palette.Accent}}; margin: 0 0 5px; padding-bottom: 2px;
    border-bottom: 1px solid #e4e7eb;
  }
  .entry { margin-bottom: 7px; page-break-inside: avoid; }
  .entry-head { display: flex; justify-content: space-between; align-items: baseline; }
  .role { font-weight: 600; color: #0b2545; font-size: 10pt; }
  .company { font-weight: 600; color: #334e68; }
  .meta { color: #627d98; font-size: 8.8pt; white-space: nowrap; padding-left: 10px; }
  .subhead { display: flex; justify-content: space-between; font-size: 9pt; margin: 0 0 3px; }
  ul { margin: 3px 0 0; padding-left: 16px; }
  li { margin-bottom: 1.5px; }
  .skills-grid { display: grid; grid-template-columns: 1fr; gap: 3px; }
  .skill-row { display: flex; gap: 8px; align-items: baseline; }
  .skill-name { font-weight: 600; color: #334e68; min-width: 165px; }
  .tags span {
    display: inline-block; background: {{palette.TagBackground}}; color: {{palette.TagText}};
    border-radius: 4px; padding: 1px 6px; margin: 0 3px 3px 0; font-size: 8.6pt;
  }
  .edu-line, .award { margin-bottom: 5px; page-break-inside: avoid; }
  .award-title { font-weight: 600; color: #0b2545; }
  .award-summary { font-size: 8.8pt; color: #52606d; margin-top: 1px; }
</style></head><body>
""");

            // Header
            var contactHtml = new StringBuilder();
            if (contacts.Count > 0)
            {
                contactHtml.Append($"<span>{E(contacts[0])}</span>");
                foreach (var c in contacts.Skip(1))
                    contactHtml.Append($"<span class=\"sep\">|</span><span>{E(c)}</span>");
            }
            if (!string.IsNullOrWhiteSpace(website))
            {
                var label = website.Replace("https://", "").Replace("http://", "");
                contactHtml.Append($"<span class=\"sep\">|</span><span><a href=\"{E(website)}\">{E(label)}</a></span>");
            }
            sb.Append($"<header><h1>{E(name)}</h1><div class=\"contact\">{contactHtml}</div></header>");

            // Work
            sb.Append("<section><h2>Experience</h2>");
            foreach (var job in Arr(data, "work"))
            {
                sb.Append("<div class=\"entry\">");
                sb.Append($"<div class=\"entry-head\"><span class=\"role\">{E(Str(job, "position"))}</span>"
                    + $"<span class=\"meta\">{E(Str(job, "startDate"))} – {E(Str(job, "endDate"))}</span></div>");
                sb.Append($"<div class=\"subhead\"><span class=\"company\">{E(Str(job, "company"))}</span>"
                    + $"<span class=\"meta\">{E(Str(job, "location"))}</span></div>");
                var bullets = StrArr(job, "highlights").Where(h => !string.IsNullOrWhiteSpace(h)).ToList();
                if (bullets.Count > 0)
                    sb.Append("<ul>" + string.Concat(bullets.Select(h => $"<li>{E(h)}</li>")) + "</ul>");
                sb.Append("</div>");
            }
            sb.Append("</section>");

            // Skills
            var skills = Arr(data, "skills")
                .Where(s => StrArr(s, "keywords").Any(k => !string.IsNullOrWhiteSpace(k)))
                .ToList();
            if (skills.Count > 0)
            {
                sb.Append("<section><h2>Skills</h2><div class=\"skills-grid\">");
                foreach (var s in skills)
                {
                    var kws = StrArr(s, "keywords").Where(k => !string.IsNullOrWhiteSpace(k));
                    var tags = string.Concat(kws.Select(k => $"<span>{E(k)}</span>"));
                    sb.Append($"<div class=\"skill-row\"><span class=\"skill-name\">{E(Str(s, "name"))}</span>"
                        + $"<span class=\"tags\">{tags}</span></div>");
                }
                sb.Append("</div></section>");
            }

            // Education
            var education = Arr(data, "education").ToList();
            if (education.Count > 0)
            {
                sb.Append("<section><h2>Education</h2>");
                foreach (var ed in education)
                {
                    sb.Append("<div class=\"edu-line\">"
                        + $"<div class=\"entry-head\"><span class=\"role\">{E(Str(ed, "studyType"))}, {E(Str(ed, "area"))}</span>"
                        + $"<span class=\"meta\">{E(Str(ed, "startDate"))} – {E(Str(ed, "endDate"))}</span></div>"
                        + $"<div class=\"subhead\"><span class=\"company\">{E(Str(ed, "institution"))}</span>"
                        + $"<span class=\"meta\">{E(Str(ed, "location"))}</span></div></div>");
                }
                sb.Append("</section>");
            }

            // Awards / Certifications
            var awards = Arr(data, "awards").ToList();
            if (awards.Count > 0)
            {
                var headings = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("headings", out var h)
                    ? h
                    : default;
                var awardHeading = Str(headings, "awards");
                if (string.IsNullOrWhiteSpace(awardHeading))
                    awardHeading = "Certifications";

                sb.Append($"<section><h2>{E(awardHeading)}</h2>");
                foreach (var a in awards)
                {
                    sb.Append("<div class=\"award\">"
                        + $"<div class=\"entry-head\"><span class=\"award-title\">{E(Str(a, "title"))}</span>"
                        + $"<span class=\"meta\">{E(Str(a, "awarder"))} · {E(Str(a, "date"))}</span></div>"
                        + $"<div class=\"award-summary\">{E(Str(a, "summary"))}</div></div>");
                }
                sb.Append("</section>");
            }

            sb.Append("</body></html>");
            return sb.ToString();
        }
    }
}
