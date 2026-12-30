using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using NewAI_CV_builder.Services;
using NewAI_CV_builder.Utilities;

namespace NewAI_CV_builder.Tests;

[NonParallelizable]
public class JsbBridgeServerTests
{
    private const string Token = "test-token-0123456789";
    private const string CvPath = @"C:\Downloads\dev-contoso\MyCV.pdf";
    private const string ValidJob = """{ "version": 1, "title": "Dev", "company": "Contoso", "jobDescription": "Build things." }""";

    private JsbBridgeServer _server = null!;
    private HttpClient _client = null!;
    private List<JsbJobRequest> _receivedJobs = null!;
    private JsbJobOutcome _outcome;

    [SetUp]
    public void SetUp()
    {
        _receivedJobs = new List<JsbJobRequest>();
        _outcome = JsbJobOutcome.Applied;

        var settings = new JsbBridgeSettings(FindFreePort(), Token);
        _server = new JsbBridgeServer(settings, job =>
        {
            _receivedJobs.Add(job);
            return Task.FromResult(new JsbJobResult(_outcome, _outcome == JsbJobOutcome.Applied ? CvPath : null));
        });
        _server.Start();

        _client = new HttpClient { BaseAddress = _server.BaseAddress };
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        _server.Dispose();
    }

    [Test]
    public async Task Health_WithToken_ReturnsOkAndVersion()
    {
        //Act
        using var response = await _client.SendAsync(CreateRequest(HttpMethod.Get, JsbBridgeServer.HealthPath));
        var body = await response.Content.ReadAsStringAsync();

        //Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body, Does.Contain("\"status\":\"ok\""));
        Assert.That(body, Does.Contain("\"version\":1"));
    }

    [Test]
    public async Task PostJob_WhenValid_PassesJobToHandlerAndReturnsApplied()
    {
        //Act
        using var response = await _client.SendAsync(CreateJobRequest(ValidJob));
        var body = await response.Content.ReadAsStringAsync();

        //Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body, Does.Contain("\"status\":\"applied\""));
        Assert.That(body, Does.Contain("\"cvPath\":\"C:\\\\Downloads\\\\dev-contoso\\\\MyCV.pdf\""));
        Assert.That(_receivedJobs, Has.Count.EqualTo(1));
        Assert.That(_receivedJobs[0].Company, Is.EqualTo("Contoso"));
    }

    [TestCase(JsbJobOutcome.Busy, "busy")]
    [TestCase(JsbJobOutcome.Declined, "declined")]
    public async Task PostJob_WhenFormDoesNotApply_ReturnsConflictWithStatus(JsbJobOutcome outcome, string status)
    {
        //Arrange
        _outcome = outcome;

        //Act
        using var response = await _client.SendAsync(CreateJobRequest(ValidJob));
        var body = await response.Content.ReadAsStringAsync();

        //Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(body, Does.Contain($"\"status\":\"{status}\""));
        Assert.That(body, Does.Not.Contain("cvPath"));
    }

    [TestCase(null)]
    [TestCase("Bearer wrong-token-0123456789")]
    [TestCase("Basic " + Token)]
    public async Task PostJob_WhenTokenIsMissingOrWrong_ReturnsUnauthorized(string? authorization)
    {
        //Arrange
        var request = CreateJobRequest(ValidJob, authorization: null);
        if (authorization is not null)
            request.Headers.TryAddWithoutValidation("Authorization", authorization);

        //Act
        using var response = await _client.SendAsync(request);

        //Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(_receivedJobs, Is.Empty);
    }

    [Test]
    public async Task PostJob_WhenOriginHeaderIsPresent_ReturnsForbidden()
    {
        //Arrange
        var request = CreateJobRequest(ValidJob);
        request.Headers.Add("Origin", "https://evil.example.com");

        //Act
        using var response = await _client.SendAsync(request);

        //Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(_receivedJobs, Is.Empty);
    }

    [Test]
    public async Task PostJob_WhenBodyIsTooLarge_ReturnsPayloadTooLarge()
    {
        //Arrange
        var description = new string('a', JsbBridgeServer.MaxBodyBytes);
        var json = $$"""{ "version": 1, "jobDescription": "{{description}}" }""";

        //Act
        using var response = await _client.SendAsync(CreateJobRequest(json));

        //Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
        Assert.That(_receivedJobs, Is.Empty);
    }

    [Test]
    public async Task PostJob_WhenBodyIsInvalid_ReturnsBadRequestWithReason()
    {
        //Act
        using var response = await _client.SendAsync(CreateJobRequest("""{ "version": 2, "title": "Dev" }"""));
        var body = await response.Content.ReadAsStringAsync();

        //Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(body, Does.Contain("version"));
    }

    [Test]
    public async Task PostJob_WhenContentTypeIsNotJson_ReturnsUnsupportedMediaType()
    {
        //Arrange
        var request = CreateRequest(HttpMethod.Post, JsbBridgeServer.JobsPath);
        request.Content = new StringContent(ValidJob, Encoding.UTF8, "text/plain");

        //Act
        using var response = await _client.SendAsync(request);

        //Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.UnsupportedMediaType));
    }

    [Test]
    public async Task GetJobs_ReturnsMethodNotAllowed()
    {
        //Act
        using var response = await _client.SendAsync(CreateRequest(HttpMethod.Get, JsbBridgeServer.JobsPath));

        //Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
    }

    [Test]
    public async Task UnknownPath_ReturnsNotFound()
    {
        //Act
        using var response = await _client.SendAsync(CreateRequest(HttpMethod.Get, "/api/v1/other"));

        //Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task PostJob_WhenHandlerThrows_ReturnsServerError()
    {
        //Arrange
        _server.Dispose();
        var settings = new JsbBridgeSettings(FindFreePort(), Token);
        _server = new JsbBridgeServer(settings, _ => throw new InvalidOperationException("boom"));
        _server.Start();
        _client.Dispose();
        _client = new HttpClient { BaseAddress = _server.BaseAddress };

        //Act
        using var response = await _client.SendAsync(CreateJobRequest(ValidJob));

        //Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string path, string? authorization = "Bearer " + Token)
    {
        var request = new HttpRequestMessage(method, path);
        if (authorization is not null)
            request.Headers.Authorization = AuthenticationHeaderValue.Parse(authorization);
        return request;
    }

    private static HttpRequestMessage CreateJobRequest(string json, string? authorization = "Bearer " + Token)
    {
        var request = CreateRequest(HttpMethod.Post, JsbBridgeServer.JobsPath, authorization);
        request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return request;
    }

    private static int FindFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
