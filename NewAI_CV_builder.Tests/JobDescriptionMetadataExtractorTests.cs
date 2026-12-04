using NewAI_CV_builder.Utilities;

namespace NewAI_CV_builder.Tests;

public class JobDescriptionMetadataExtractorTests
{
    [Test]
    public void Extract_WhenFieldsAreLabelled_ReturnsCompanyAndPosition()
    {
        const string jobDescription = """
            Company: Evil Corp
            Job Title: Senior Platform Engineer
            We need someone experienced with distributed systems.
            """;

        var result = JobDescriptionMetadataExtractor.Extract(jobDescription);

        Assert.Multiple(() =>
        {
            Assert.That(result.CompanyName, Is.EqualTo("Evil Corp"));
            Assert.That(result.PositionTitle, Is.EqualTo("Senior Platform Engineer"));
        });
    }

    [Test]
    public void Extract_WhenCompanyIsHiringTitle_ReturnsBothValues()
    {
        const string jobDescription = "Evil Corp is hiring a Senior Platform Engineer to join our payments team.";

        var result = JobDescriptionMetadataExtractor.Extract(jobDescription);

        Assert.Multiple(() =>
        {
            Assert.That(result.CompanyName, Is.EqualTo("Evil Corp"));
            Assert.That(result.PositionTitle, Is.EqualTo("Senior Platform Engineer"));
        });
    }

    [Test]
    public void Extract_WhenHiringTitleAtCompany_ReturnsBothValues()
    {
        const string jobDescription = "We are looking for a Technical Writer at Devart.";

        var result = JobDescriptionMetadataExtractor.Extract(jobDescription);

        Assert.Multiple(() =>
        {
            Assert.That(result.CompanyName, Is.EqualTo("Devart"));
            Assert.That(result.PositionTitle, Is.EqualTo("Technical Writer"));
        });
    }

    [Test]
    public void Extract_WhenOnlyGenericHiringPhraseExists_ReturnsPositionWithoutInventingCompany()
    {
        const string jobDescription = "We are looking for a Senior .NET Developer to join our team.";

        var result = JobDescriptionMetadataExtractor.Extract(jobDescription);

        Assert.Multiple(() =>
        {
            Assert.That(result.CompanyName, Is.Null);
            Assert.That(result.PositionTitle, Is.EqualTo("Senior .NET Developer"));
        });
    }

    [Test]
    public void Extract_WhenMetadataIsMissing_ReturnsNullValues()
    {
        const string jobDescription = "Build and maintain secure APIs using .NET and PostgreSQL.";

        var result = JobDescriptionMetadataExtractor.Extract(jobDescription);

        Assert.Multiple(() =>
        {
            Assert.That(result.CompanyName, Is.Null);
            Assert.That(result.PositionTitle, Is.Null);
        });
    }
}
