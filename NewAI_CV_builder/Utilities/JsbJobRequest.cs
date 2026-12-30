using System.Text.Json;
using System.Text.Json.Serialization;

namespace NewAI_CV_builder.Utilities
{
    /// <summary>
    /// A job sent by JobSearchBuilder over the local bridge (contract version 1, see
    /// docs/jsb-bridge-contract.md). Every field except <see cref="Version"/> is optional,
    /// but at least one of title, company or job description must be present.
    /// </summary>
    public sealed class JsbJobRequest
    {
        public const int ContractVersion = 1;
        public const int MaxUrlLength = 2048;
        public const int MaxShortFieldLength = 300;
        public const int MaxJobDescriptionLength = 100_000;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("url")]
        public string? Url { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("company")]
        public string? Company { get; set; }

        [JsonPropertyName("location")]
        public string? Location { get; set; }

        [JsonPropertyName("jobDescription")]
        public string? JobDescription { get; set; }

        /// <summary>
        /// Parses and validates a request body. Blank fields become null and every field is
        /// trimmed. Unknown fields are ignored so JobSearchBuilder can add optional ones later.
        /// </summary>
        public static JsbJobParseResult Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return JsbJobParseResult.Fail("The request body is empty.");

            JsbJobRequest? request;
            try
            {
                request = JsonSerializer.Deserialize<JsbJobRequest>(json, JsonOptions);
            }
            catch (JsonException)
            {
                return JsbJobParseResult.Fail("The request body is not valid JSON for this contract.");
            }

            if (request is null)
                return JsbJobParseResult.Fail("The request body is not valid JSON for this contract.");

            if (request.Version != ContractVersion)
                return JsbJobParseResult.Fail($"Unsupported contract version {request.Version}. Expected {ContractVersion}.");

            request.Url = Clean(request.Url);
            request.Title = Clean(request.Title);
            request.Company = Clean(request.Company);
            request.Location = Clean(request.Location);
            request.JobDescription = Clean(request.JobDescription);

            var error = Validate(request);
            return error is null ? JsbJobParseResult.Ok(request) : JsbJobParseResult.Fail(error);
        }

        /// <summary>
        /// The text to put in the job description boxes: the description itself when it was
        /// sent, otherwise the known details so the user can paste the description beneath them.
        /// </summary>
        public string ToJobDescriptionText()
        {
            if (JobDescription is not null)
                return JobDescription;

            var lines = new List<string>();
            if (Title is not null) lines.Add("Position: " + Title);
            if (Company is not null) lines.Add("Company: " + Company);
            if (Location is not null) lines.Add("Location: " + Location);
            if (Url is not null) lines.Add("Job posting: " + Url);

            return string.Join(Environment.NewLine, lines) + Environment.NewLine + Environment.NewLine;
        }

        private static string? Validate(JsbJobRequest request)
        {
            if (request.Title is null && request.Company is null && request.JobDescription is null)
                return "Send at least one of title, company or jobDescription.";

            if (request.Url is not null)
            {
                if (request.Url.Length > MaxUrlLength)
                    return $"url is longer than {MaxUrlLength} characters.";

                if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                    return "url must be an absolute http or https address.";
            }

            if (request.Title?.Length > MaxShortFieldLength)
                return $"title is longer than {MaxShortFieldLength} characters.";

            if (request.Company?.Length > MaxShortFieldLength)
                return $"company is longer than {MaxShortFieldLength} characters.";

            if (request.Location?.Length > MaxShortFieldLength)
                return $"location is longer than {MaxShortFieldLength} characters.";

            if (request.JobDescription?.Length > MaxJobDescriptionLength)
                return $"jobDescription is longer than {MaxJobDescriptionLength} characters.";

            return null;
        }

        private static string? Clean(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public sealed record JsbJobParseResult(JsbJobRequest? Request, string? Error)
    {
        public static JsbJobParseResult Ok(JsbJobRequest request) => new(request, null);

        public static JsbJobParseResult Fail(string error) => new(null, error);
    }

    /// <summary>
    /// What the form did with an incoming job. <see cref="CvPath"/> is where the tailored CV PDF
    /// will be written, set only when the job was applied and the download settings exist.
    /// </summary>
    public sealed record JsbJobResult(JsbJobOutcome Outcome, string? CvPath = null);

    /// <summary>What the form did with an incoming job.</summary>
    public enum JsbJobOutcome
    {
        /// <summary>The job details are now in the job description boxes.</summary>
        Applied,

        /// <summary>A tailoring run, a proposal or a dialog was in progress, so nothing changed.</summary>
        Busy,

        /// <summary>The user chose to keep the text that was already in the boxes.</summary>
        Declined
    }
}
