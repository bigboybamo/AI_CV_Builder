using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NewAI_CV_builder.Utilities;
using Serilog;

namespace NewAI_CV_builder.Services
{
    /// <summary>
    /// Local HTTP endpoint that lets JobSearchBuilder send a job to this app
    /// (contract version 1, see docs/jsb-bridge-contract.md). Listens on 127.0.0.1 only.
    /// Web pages open in a browser can also reach localhost, so every request must carry the
    /// shared token, must not carry an Origin header, and must address 127.0.0.1 or localhost.
    /// </summary>
    public sealed class JsbBridgeServer : IDisposable
    {
        public const int MaxBodyBytes = 256 * 1024;
        public const string HealthPath = "/api/v1/health";
        public const string JobsPath = "/api/v1/jobs";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };

        private readonly JsbBridgeSettings _settings;
        private readonly Func<JsbJobRequest, Task<JsbJobResult>> _handleJobAsync;
        private readonly HttpListener _listener = new();
        private readonly byte[] _tokenBytes;

        /// <param name="handleJobAsync">
        /// Called on a thread-pool thread for each valid job. It is responsible for moving to
        /// the UI thread.
        /// </param>
        public JsbBridgeServer(JsbBridgeSettings settings, Func<JsbJobRequest, Task<JsbJobResult>> handleJobAsync)
        {
            _settings = settings;
            _handleJobAsync = handleJobAsync;
            _tokenBytes = Encoding.UTF8.GetBytes(settings.Token);
            _listener.Prefixes.Add($"http://127.0.0.1:{settings.Port}/");
        }

        public Uri BaseAddress => new($"http://127.0.0.1:{_settings.Port}/");

        /// <summary>
        /// Starts listening. Throws <see cref="HttpListenerException"/> when the port is taken.
        /// </summary>
        public void Start()
        {
            _listener.Start();
            Log.Information("JobSearchBuilder bridge listening. Address={Address}", BaseAddress);
            _ = ListenLoopAsync();
        }

        public void Dispose()
        {
            var wasListening = _listener.IsListening;
            _listener.Close();

            if (wasListening)
                Log.Information("JobSearchBuilder bridge stopped.");
        }

        private async Task ListenLoopAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    // Raised when Dispose closes the listener while waiting.
                    return;
                }

                _ = Task.Run(() => HandleRequestAsync(context));
            }
        }

        private async Task HandleRequestAsync(HttpListenerContext context)
        {
            var request = context.Request;
            var path = request.Url?.AbsolutePath ?? string.Empty;

            try
            {
                var (statusCode, body) = await ProcessAsync(request, path).ConfigureAwait(false);
                Log.Information("JobSearchBuilder bridge request. Method={Method} Path={Path} StatusCode={StatusCode}",
                    request.HttpMethod, path, statusCode);
                await WriteJsonAsync(context.Response, statusCode, body).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "JobSearchBuilder bridge request failed. Method={Method} Path={Path}",
                    request.HttpMethod, path);
                try
                {
                    await WriteJsonAsync(context.Response, 500, new BridgeResponse("error", "The CV builder could not handle the request."))
                        .ConfigureAwait(false);
                }
                catch (Exception writeEx) when (writeEx is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    // The client went away or the response was already started; nothing more to do.
                }
            }
        }

        private async Task<(int StatusCode, BridgeResponse Body)> ProcessAsync(HttpListenerRequest request, string path)
        {
            if (!IsAllowedHost(request.Headers["Host"]))
                return (400, new BridgeResponse("error", "Unexpected Host header."));

            // Browsers always send Origin on cross-site requests; JobSearchBuilder never does.
            if (request.Headers["Origin"] is not null)
                return (403, new BridgeResponse("error", "Browser requests are not accepted."));

            if (!HasValidToken(request.Headers["Authorization"]))
                return (401, new BridgeResponse("error", "Missing or wrong bridge token."));

            if (string.Equals(path, HealthPath, StringComparison.OrdinalIgnoreCase))
            {
                return request.HttpMethod == "GET"
                    ? (200, new BridgeResponse("ok", null, JsbJobRequest.ContractVersion, Environment.ProcessId))
                    : (405, new BridgeResponse("error", "Use GET."));
            }

            if (!string.Equals(path, JobsPath, StringComparison.OrdinalIgnoreCase))
                return (404, new BridgeResponse("error", "Unknown path."));

            if (request.HttpMethod != "POST")
                return (405, new BridgeResponse("error", "Use POST."));

            if (request.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) != true)
                return (415, new BridgeResponse("error", "Send the body as application/json."));

            var json = await ReadBodyAsync(request).ConfigureAwait(false);
            if (json is null)
                return (413, new BridgeResponse("error", $"The body is larger than {MaxBodyBytes} bytes."));

            var parsed = JsbJobRequest.Parse(json);
            if (parsed.Request is null)
                return (400, new BridgeResponse("error", parsed.Error));

            var job = parsed.Request;
            Log.Information(
                "JobSearchBuilder job received. Company={Company} Title={Title} HasUrl={HasUrl} JobDescriptionLength={JobDescriptionLength}",
                job.Company, job.Title, job.Url is not null, job.JobDescription?.Length ?? 0);

            var result = await _handleJobAsync(job).ConfigureAwait(false);
            Log.Information("JobSearchBuilder job handled. Outcome={Outcome} CvPath={CvPath}", result.Outcome, result.CvPath);

            return result.Outcome switch
            {
                JsbJobOutcome.Applied => (200, new BridgeResponse("applied", null) { CvPath = result.CvPath }),
                JsbJobOutcome.Declined => (409, new BridgeResponse("declined", "The user kept the text already in the CV builder.")),
                _ => (409, new BridgeResponse("busy", "The CV builder is busy. Try again when the current run has finished."))
            };
        }

        private bool IsAllowedHost(string? host) =>
            string.Equals(host, $"127.0.0.1:{_settings.Port}", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(host, $"localhost:{_settings.Port}", StringComparison.OrdinalIgnoreCase);

        private bool HasValidToken(string? authorization)
        {
            const string scheme = "Bearer ";
            if (authorization is null || !authorization.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
                return false;

            var supplied = Encoding.UTF8.GetBytes(authorization.Substring(scheme.Length).Trim());
            return CryptographicOperations.FixedTimeEquals(supplied, _tokenBytes);
        }

        /// <summary>Reads the body as UTF-8, or returns null when it exceeds <see cref="MaxBodyBytes"/>.</summary>
        private static async Task<string?> ReadBodyAsync(HttpListenerRequest request)
        {
            if (request.ContentLength64 > MaxBodyBytes)
                return null;

            // ContentLength64 is -1 for chunked bodies, so cap the read as well.
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await request.InputStream.ReadAsync(chunk).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxBodyBytes)
                    return null;

                buffer.Write(chunk, 0, read);
            }

            return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }

        private static async Task WriteJsonAsync(HttpListenerResponse response, int statusCode, BridgeResponse body)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(body, JsonOptions);
            response.StatusCode = statusCode;
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength64 = bytes.Length;
            await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
            response.Close();
        }

        private sealed record BridgeResponse(string Status, string? Error, int? Version = null, int? ProcessId = null)
        {
            public string? CvPath { get; init; }
        }
    }
}
