using NewAI_CV_builder.Utilities;

namespace NewAI_CV_builder.Tests;

public class JobFolderNameTests
{
    [TestCase("Senior Software Engineer", "Amazon", "senior-software-engineer-amazon")]
    [TestCase("SWE", "Amazon", "swe-amazon")]
    [TestCase("  C# / .NET Developer (Remote) ", "Contoso, Inc.", "c-net-developer-remote-contoso-inc")]
    [TestCase("Dev", null, "dev")]
    [TestCase(null, "Contoso", "contoso")]
    [TestCase("Développeur", "Société", "d-veloppeur-soci-t")]
    public void Create_WhenTitleOrCompanyHasText_ReturnsLowercaseHyphenatedName(string? title, string? company, string expected)
    {
        //Act
        var result = JobFolderName.Create(title, company);

        //Assert
        Assert.That(result, Is.EqualTo(expected));
    }

    [TestCase(null, null)]
    [TestCase("  ", "")]
    [TestCase("!!!", "---")]
    public void Create_WhenNothingUsable_ReturnsNull(string? title, string? company)
    {
        //Act
        var result = JobFolderName.Create(title, company);

        //Assert
        Assert.That(result, Is.Null);
    }

    [TestCase(@"..\..\Windows", "System32")]
    [TestCase("../../etc", "passwd")]
    [TestCase(@"C:\Temp", "x")]
    public void Create_WhenInputLooksLikeAPath_ReturnsSingleSafeSegment(string title, string company)
    {
        //Act
        var result = JobFolderName.Create(title, company);

        //Assert
        Assert.That(result, Does.Match("^[a-z0-9]+(-[a-z0-9]+)*$"));
    }

    [Test]
    public void Create_WhenNameIsLong_TruncatesWithoutTrailingHyphen()
    {
        //Arrange
        var title = string.Join(" ", Enumerable.Repeat("engineer", 20));

        //Act
        var result = JobFolderName.Create(title, "Amazon");

        //Assert
        Assert.That(result!.Length, Is.LessThanOrEqualTo(JobFolderName.MaxLength));
        Assert.That(result, Does.Not.EndWith("-"));
    }

    [Test]
    public void Create_WhenNameIsReservedOnWindows_AddsSuffix()
    {
        //Act
        var result = JobFolderName.Create("CON", null);

        //Assert
        Assert.That(result, Is.EqualTo("con-job"));
    }
}
