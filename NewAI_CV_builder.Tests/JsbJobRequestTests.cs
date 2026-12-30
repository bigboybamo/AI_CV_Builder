using NewAI_CV_builder.Utilities;

namespace NewAI_CV_builder.Tests;

public class JsbJobRequestTests
{
    [Test]
    public void Parse_WhenAllFieldsAreValid_ReturnsTrimmedRequest()
    {
        //Arrange
        const string json = """
            {
              "version": 1,
              "url": " https://jobs.example.com/123 ",
              "title": "  Senior .NET Developer ",
              "company": "Contoso",
              "location": "Remote",
              "jobDescription": "  Build things.  "
            }
            """;

        //Act
        var result = JsbJobRequest.Parse(json);

        //Assert
        Assert.That(result.Error, Is.Null);
        Assert.That(result.Request, Is.Not.Null);
        Assert.That(result.Request!.Url, Is.EqualTo("https://jobs.example.com/123"));
        Assert.That(result.Request.Title, Is.EqualTo("Senior .NET Developer"));
        Assert.That(result.Request.Company, Is.EqualTo("Contoso"));
        Assert.That(result.Request.Location, Is.EqualTo("Remote"));
        Assert.That(result.Request.JobDescription, Is.EqualTo("Build things."));
    }

    [Test]
    public void Parse_WhenUnknownFieldsArePresent_IgnoresThem()
    {
        //Act
        var result = JsbJobRequest.Parse("""{ "version": 1, "title": "Dev", "matchScore": 87 }""");

        //Assert
        Assert.That(result.Request?.Title, Is.EqualTo("Dev"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("not json")]
    [TestCase("[1, 2]")]
    [TestCase("null")]
    public void Parse_WhenBodyIsMissingOrMalformed_ReturnsError(string? json)
    {
        //Act
        var result = JsbJobRequest.Parse(json);

        //Assert
        Assert.That(result.Request, Is.Null);
        Assert.That(result.Error, Is.Not.Empty);
    }

    [TestCase("""{ "title": "Dev" }""")]
    [TestCase("""{ "version": 2, "title": "Dev" }""")]
    public void Parse_WhenVersionIsMissingOrUnsupported_ReturnsVersionError(string json)
    {
        //Act
        var result = JsbJobRequest.Parse(json);

        //Assert
        Assert.That(result.Error, Does.Contain("version"));
    }

    [Test]
    public void Parse_WhenTitleCompanyAndDescriptionAreAllBlank_ReturnsError()
    {
        //Act
        var result = JsbJobRequest.Parse("""{ "version": 1, "url": "https://jobs.example.com/1", "title": "  " }""");

        //Assert
        Assert.That(result.Error, Does.Contain("at least one"));
    }

    [TestCase("ftp://jobs.example.com/1")]
    [TestCase("/relative/path")]
    [TestCase("javascript:alert(1)")]
    public void Parse_WhenUrlIsNotAbsoluteHttp_ReturnsError(string url)
    {
        //Act
        var result = JsbJobRequest.Parse($$"""{ "version": 1, "title": "Dev", "url": "{{url}}" }""");

        //Assert
        Assert.That(result.Error, Does.Contain("url"));
    }

    [Test]
    public void Parse_WhenJobDescriptionIsTooLong_ReturnsError()
    {
        //Arrange
        var description = new string('a', JsbJobRequest.MaxJobDescriptionLength + 1);

        //Act
        var result = JsbJobRequest.Parse($$"""{ "version": 1, "jobDescription": "{{description}}" }""");

        //Assert
        Assert.That(result.Error, Does.Contain("jobDescription"));
    }

    [Test]
    public void Parse_WhenTitleIsTooLong_ReturnsError()
    {
        //Arrange
        var title = new string('a', JsbJobRequest.MaxShortFieldLength + 1);

        //Act
        var result = JsbJobRequest.Parse($$"""{ "version": 1, "title": "{{title}}" }""");

        //Assert
        Assert.That(result.Error, Does.Contain("title"));
    }

    [Test]
    public void ToJobDescriptionText_WhenDescriptionWasSent_ReturnsItUnchanged()
    {
        //Arrange
        var request = JsbJobRequest.Parse("""{ "version": 1, "title": "Dev", "jobDescription": "Full text" }""").Request!;

        //Act
        var text = request.ToJobDescriptionText();

        //Assert
        Assert.That(text, Is.EqualTo("Full text"));
    }

    [Test]
    public void ToJobDescriptionText_WhenDescriptionIsMissing_ListsKnownDetails()
    {
        //Arrange
        var request = JsbJobRequest.Parse(
            """{ "version": 1, "title": "Dev", "company": "Contoso", "url": "https://jobs.example.com/1" }""").Request!;

        //Act
        var text = request.ToJobDescriptionText();

        //Assert
        Assert.That(text, Does.Contain("Position: Dev"));
        Assert.That(text, Does.Contain("Company: Contoso"));
        Assert.That(text, Does.Contain("Job posting: https://jobs.example.com/1"));
        Assert.That(text, Does.Not.Contain("Location:"));
    }
}
