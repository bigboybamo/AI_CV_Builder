using NewAI_CV_builder.Utilities;

namespace NewAI_CV_builder.Tests;

public class AtsResumePromptBuilderTests
{
    [Test]
    public void Build_WhenJobDescriptionIsEmpty_Throws()
    {
        //Arrange
        const string jobDescription = "";
        const string resumeJson = "{\"basics\":{}}";

        //Act
        var exception = Assert.Throws<ArgumentException>(() =>
            AtsResumePromptBuilder.Build(jobDescription, resumeJson));

        //Assert
        Assert.That(exception?.ParamName, Is.EqualTo("jobDescription"));
    }

    [Test]
    public void Build_WhenResumeJsonIsEmpty_Throws()
    {
        //Arrange
        const string jobDescription = "Build a .NET API";
        const string resumeJson = "";

        //Act
        var exception = Assert.Throws<ArgumentException>(() =>
            AtsResumePromptBuilder.Build(jobDescription, resumeJson));

        //Assert
        Assert.That(exception?.ParamName, Is.EqualTo("resumeJson"));
    }

    [Test]
    public void Build_IncludesResumeJobDescriptionAndJsonOutputRules()
    {
        //Arrange
        const string jobDescription = "Need a .NET developer with Azure and PostgreSQL experience.";
        const string resumeJson = "{\"skills\":[{\"name\":\"Backend\",\"keywords\":[\"[LANGUAGE_1]\"]}]}";

        //Act
        var prompt = AtsResumePromptBuilder.Build(jobDescription, resumeJson);

        //Assert
        Assert.Multiple(() =>
        {
            Assert.That(prompt, Does.Contain("Need a .NET developer with Azure and PostgreSQL experience."));
            Assert.That(prompt, Does.Contain("\"[LANGUAGE_1]\""));
            Assert.That(prompt, Does.Contain("Return ONLY the full edited JSON"));
            Assert.That(prompt, Does.Contain("The final JSON MUST NOT contain any square-bracket placeholder tokens"));
        });
    }

    [Test]
    public void BuildUpwork_InsertsRuntimeRulesAndRemovesTemplateTokens()
    {
        //Arrange
        var request = new UpworkProposalRequest
        {
            JobDescription = "Need a WinForms developer to maintain a desktop reporting tool.",
            JobType = "Desktop Developer",
            RuntimeRules = new[] { "Mention maintenance experience early." },
            ProjectHighlights = new[]
            {
                new ProjectHighlight
                {
                    Name = "Job Search Builder",
                    Description = "A desktop automation tool for managing job applications.",
                    PictureUrl = "https://example.com/job-search-builder.png"
                }
            }
        };

        //Act
        var prompt = AtsResumePromptBuilder.BuildUpwork(request);

        //Assert
        Assert.Multiple(() =>
        {
            Assert.That(prompt, Does.Contain("Need a WinForms developer to maintain a desktop reporting tool."));
            Assert.That(prompt, Does.Contain("Mention maintenance experience early."));
            Assert.That(prompt, Does.Contain("A desktop automation tool for managing job applications."));
            Assert.That(prompt, Does.Not.Contain("<<GEN_RULES>>"));
            Assert.That(prompt, Does.Not.Contain("<<REVERSE_HOOK>>"));
            Assert.That(prompt, Does.Not.Contain("<<JOB_SEARCH_BUILDER>>"));
        });
    }

    [TestCase("Web Developer", "FirstBank")]
    [TestCase("Desktop Developer", "Product Match")]
    [TestCase("Technical Writer", "Devart")]
    [TestCase("AI Developer", "structured outputs")]
    [TestCase("Other", "transferable strengths")]
    public void BuildCoverLetter_ForEveryJobType_UsesFormalRoleContent(
        string jobType,
        string expectedContent)
    {
        var request = new CoverLetterRequest
        {
            JobDescription = "We need someone to improve a production system.",
            JobType = jobType,
            ResumeJson = "{\"basics\":{\"name\":\"Ola Example\"}}"
        };

        var prompt = AtsResumePromptBuilder.BuildCoverLetter(request);

        Assert.Multiple(() =>
        {
            Assert.That(prompt, Does.Contain(expectedContent));
            Assert.That(prompt, Does.Contain(request.ResumeJson));
            Assert.That(prompt, Does.Contain("\"greeting\""));
            Assert.That(prompt, Does.Not.Contain("<<REVERSE_HOOK>>"));
            Assert.That(prompt, Does.Not.Contain("reverse-psychology"));
            Assert.That(prompt, Does.Not.Contain("Upwork").IgnoreCase);
            Assert.That(prompt, Does.Not.Contain("Loom").IgnoreCase);
        });
    }

    [TestCase("", "Web Developer", "JobDescription")]
    [TestCase("A job description", "", "JobType")]
    public void BuildCoverLetter_WhenRequiredInputIsEmpty_Throws(
        string jobDescription,
        string jobType,
        string expectedParameter)
    {
        var request = new CoverLetterRequest
        {
            JobDescription = jobDescription,
            JobType = jobType
        };

        var exception = Assert.Throws<ArgumentException>(() =>
            AtsResumePromptBuilder.BuildCoverLetter(request));

        Assert.That(exception?.ParamName, Is.EqualTo(expectedParameter));
    }

    [Test]
    public void BuildCoverLetter_WhenResumeIsNotSupplied_DoesNotRequireOne()
    {
        var request = new CoverLetterRequest
        {
            JobDescription = "Need a .NET developer.",
            JobType = "Web Developer",
            CandidateName = "Olabamiji Oyetubo"
        };

        var prompt = AtsResumePromptBuilder.BuildCoverLetter(request);

        Assert.Multiple(() =>
        {
            Assert.That(prompt, Does.Contain("No resume is needed"));
            Assert.That(prompt, Does.Contain("Sign the letter as Olabamiji Oyetubo"));
        });
    }

    [Test]
    public void BuildCoverLetter_WhenCompanyAndHiringManagerAreGiven_IncludesBoth()
    {
        var request = new CoverLetterRequest
        {
            JobDescription = "Need a desktop developer.",
            JobType = "Desktop Developer",
            CandidateName = "Olabamiji Oyetubo",
            CompanyName = "Contoso",
            HiringManagerName = "Jane Smith"
        };

        var prompt = AtsResumePromptBuilder.BuildCoverLetter(request);

        Assert.Multiple(() =>
        {
            Assert.That(prompt, Does.Contain("Address the letter to Jane Smith"));
            Assert.That(prompt, Does.Contain("Name Contoso naturally in the opening paragraph"));
        });
    }

    [Test]
    public void BuildCoverLetter_WhenOnlyCompanyIsGiven_UsesHiringManagerFallback()
    {
        var request = new CoverLetterRequest
        {
            JobDescription = "Need a technical writer.",
            JobType = "Technical Writer",
            CompanyName = "Contoso"
        };

        var prompt = AtsResumePromptBuilder.BuildCoverLetter(request);

        Assert.Multiple(() =>
        {
            Assert.That(prompt, Does.Contain("Use 'Dear Hiring Manager,'"));
            Assert.That(prompt, Does.Contain("name Contoso naturally in the opening paragraph"));
        });
    }

    [Test]
    public void BuildCoverLetter_TreatsSelectedJobTypeAsInternalCategoryNotPositionTitle()
    {
        var request = new CoverLetterRequest
        {
            JobDescription = "Evil Corp is hiring a Senior Platform Engineer.",
            JobType = "Web Developer",
            CompanyName = "Evil Corp"
        };

        var prompt = AtsResumePromptBuilder.BuildCoverLetter(request);

        Assert.Multiple(() =>
        {
            Assert.That(prompt, Does.Contain("\"Web Developer\", is an internal content category only"));
            Assert.That(prompt, Does.Contain("Extract the exact position title from the job description"));
            Assert.That(prompt, Does.Contain("never substitute the internal job type").IgnoreCase);
            Assert.That(prompt, Does.Contain("Senior Platform Engineer"));
        });
    }

    [Test]
    public void BuildCoverLetter_WhenPositionTitleIsGiven_UsesItInsteadOfJobType()
    {
        var request = new CoverLetterRequest
        {
            JobDescription = "Evil Corp needs an experienced engineer.",
            JobType = "Web Developer",
            CompanyName = "Evil Corp",
            PositionTitle = "Senior Platform Engineer"
        };

        var prompt = AtsResumePromptBuilder.BuildCoverLetter(request);

        Assert.Multiple(() =>
        {
            Assert.That(prompt, Does.Contain("exact advertised position title is \"Senior Platform Engineer\""));
            Assert.That(prompt, Does.Contain("must never be used as the position title"));
            Assert.That(prompt, Does.Not.Contain("exact advertised position title is \"Web Developer\""));
        });
    }
}
