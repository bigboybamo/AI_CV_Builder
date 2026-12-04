using System.Text;

namespace NewAI_CV_builder.Utilities
{
    public static class CoverLetterPromptTemplates
    {
        private const string WebDeveloperContent = """
            Emphasise experience building and consuming APIs for enterprise and production systems, including:
            - FirstBank: https://firstdirect2.firstbanknigeria.com
            - Fintellia core banking platform: https://www.fintellia.com/core-banking/
            - Novo Health Ijele HMO application: https://ijele.novohealthafrica.org/

            Relevant C#/.NET articles:
            - https://dev.to/bigboybamo/part-1-high-volume-ticket-booking-system-using-c-ef-core-redis-cache-and-sql-server-3oc
            - https://dev.to/bigboybamo/part-2-high-volume-ticket-booking-system-using-c-ef-core-redis-cache-and-sql-server-6jd
            - https://dev.to/bigboybamo/using-mockaroo-and-entity-framework-to-seed-sample-data-for-net-applications-2pdg
            """;

        private const string DesktopDeveloperContent = """
            Emphasise relevant Windows desktop development work:
            - Product Match: https://dataladder.com/products/product-match/
            - Text-to-Speech desktop application: https://github.com/bigboybamo/Text2speeech
            - Contributions to the official .NET documentation: https://github.com/dotnet/docs/pulls?q=is%3Apr+is%3Aclosed+author%3Abigboybamo
            - ClickOnce installer guide: https://dev.to/bigboybamo/how-to-create-an-installer-for-a-winforms-application-using-clickonce-for-visual-studio-2022-3272
            - WiX installer guide: https://dev.to/bigboybamo/how-to-create-an-installer-for-a-winforms-application-using-wix-for-visual-studio-2022-1c47
            - Visual Studio Installer guide: https://dev.to/bigboybamo/how-to-create-an-installer-for-a-winforms-application-using-visual-studio-2022-installer-project-5nh
            """;

        private const string TechnicalWriterContent = """
            Emphasise relevant technical writing and documentation work:
            - Shesha documentation and how-to guides: https://docs.shesha.io/docs/get-started/Introduction/ and https://github.com/shesha-io/docs.shesha
            - Step-by-step tutorials with runnable examples: https://dev.to/bigboybamo
            - Maintained example projects: https://github.com/bigboybamo
            - Devart articles: https://www.devart.com/dotconnect/sqlite/connect-sqlite-in-net.html, https://www.devart.com/dotconnect/postgresql/connect-postgresql-in-net.html, and https://www.devart.com/dotconnect/mysql/maui-mysql-crud-operations.html
            - Contributions to the official .NET documentation: https://github.com/dotnet/docs/pulls?q=is%3Apr+is%3Aclosed+author%3Abigboybamo
            """;

        private const string AiDeveloperContent = """
            Emphasise the ability to assess business problems and design practical AI solutions using LLMs, agents, RAG pipelines, and API integrations. Include hands-on production experience with Claude API and OpenAI API, prompt design, structured outputs, response validation, fallback handling, observability, maintainable code, and clear documentation. Mention practical use of Claude Code and OpenAI Codex to accelerate delivery without compromising quality. Reference the public implementation and architecture work at https://github.com/bigboybamo and https://dev.to/bigboybamo.
            """;

        private const string OtherContent = """
            This role is outside the usual role categories. Base the letter on the job description and resume only. Do not claim prior experience in a field unless the resume supports it. Focus on relevant transferable strengths such as clear communication, reliability, learning quickly, and methodical problem solving. GitHub (https://github.com/bigboybamo) and the technical blog (https://dev.to/bigboybamo) may be used only as evidence of how the candidate works.
            """;

        public static string Build(CoverLetterRequest request)
        {
            var roleContent = request.JobType switch
            {
                "Web Developer" => WebDeveloperContent,
                "Desktop Developer" => DesktopDeveloperContent + BuildProjectHighlights(request.ProjectHighlights),
                "AI Developer" => AiDeveloperContent + BuildProjectHighlights(request.ProjectHighlights),
                "Other" => OtherContent,
                _ => TechnicalWriterContent
            };

            var recipientGuidance = BuildRecipientGuidance(request);
            var positionGuidance = BuildPositionGuidance(request);
            var runtimeRules = BuildRuntimeRules(request.RuntimeRules);
            var signOffGuidance = string.IsNullOrWhiteSpace(request.CandidateName)
                ? "Use the candidate's full name from the supplied material in the sign-off."
                : $"Sign the letter as {request.CandidateName.Trim()}.";
            var resumeBlock = string.IsNullOrWhiteSpace(request.ResumeJson)
                ? "No resume is needed for this letter. Make only claims supported by the job description and verified role content below."
                : $"""
                  Use the following resume JSON as the source of truth. Do not invent employers, experience, skills, achievements, qualifications, or personal details that it does not support:
                  <<<
                  {request.ResumeJson.Replace("\r\n", "\n")}
                  >>>
                  """;

            return $$"""
                Write a formal, concise cover letter for the position described below.

                The selected job type, "{{request.JobType}}", is an internal content category only. It must never be used as the position title in the letter.
                {{positionGuidance}}

                Letter structure:
                - Use a professional greeting, three or four short body paragraphs, and a formal closing that asks for an interview.
                - Keep the complete letter short enough to fit on one A4 page.
                - Use UK-standard spelling and natural, direct language.
                - Open formally and directly; do not use a marketing hook, proposal language, platform-specific wording, headings, bullet points, emojis, or a video link.
                - Do not repeat the job description or stack links unnaturally.
                - {{signOffGuidance}}
                {{recipientGuidance}}
                {{runtimeRules}}

                The role-specific evidence and links below are verified candidate material. Include the most relevant items naturally even when their links are not embedded in the resume; use the resume as the source of truth for every other claim:
                {{roleContent}}

                {{resumeBlock}}

                JOB DESCRIPTION:
                <<<
                {{request.JobDescription.Replace("\r\n", "\n")}}
                >>>

                Return ONLY one valid JSON object with exactly this shape:
                {
                  "greeting": "Dear Hiring Manager,",
                  "paragraphs": ["First paragraph", "Second paragraph", "Third paragraph"],
                  "closing": "Yours sincerely,\nFull Name"
                }

                Do not wrap the JSON in markdown and do not include any text before or after it.
                """;
        }

        private static string BuildRecipientGuidance(CoverLetterRequest request)
        {
            var companyName = request.CompanyName?.Trim();
            var hiringManagerName = request.HiringManagerName?.Trim();

            if (!string.IsNullOrWhiteSpace(hiringManagerName) && !string.IsNullOrWhiteSpace(companyName))
                return $"Address the letter to {hiringManagerName}. Name {companyName} naturally in the opening paragraph.";

            if (!string.IsNullOrWhiteSpace(hiringManagerName))
                return $"Address the letter to {hiringManagerName}.";

            if (!string.IsNullOrWhiteSpace(companyName))
                return $"Use 'Dear Hiring Manager,' and name {companyName} naturally in the opening paragraph.";

            return "Use company and recipient names only when they are explicitly present in the job description. Otherwise use 'Dear Hiring Manager,'. Never invent either name.";
        }

        private static string BuildPositionGuidance(CoverLetterRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.PositionTitle))
                return $"The exact advertised position title is \"{request.PositionTitle.Trim()}\". Use that title naturally when referring to the position.";

            return "Extract the exact position title from the job description when it is clearly stated. If no exact title is stated, avoid forcing a generic title into the opening sentence; refer naturally to the opportunity instead. Never substitute the internal job type.";
        }

        private static string BuildRuntimeRules(IEnumerable<string>? rules)
        {
            var selected = rules?.Where(rule => !string.IsNullOrWhiteSpace(rule)).ToList();
            return selected is { Count: > 0 }
                ? "Additional instructions:\n- " + string.Join("\n- ", selected)
                : string.Empty;
        }

        private static string BuildProjectHighlights(IEnumerable<ProjectHighlight>? highlights)
        {
            if (highlights is null)
                return string.Empty;

            var sb = new StringBuilder();
            foreach (var highlight in highlights)
            {
                if (string.IsNullOrWhiteSpace(highlight.Description) && string.IsNullOrWhiteSpace(highlight.PictureUrl))
                    continue;

                sb.Append($"\n- {highlight.Name}");
                if (!string.IsNullOrWhiteSpace(highlight.Description))
                    sb.Append($": {highlight.Description}");
                if (!string.IsNullOrWhiteSpace(highlight.PictureUrl))
                    sb.Append($" ({highlight.PictureUrl})");
            }

            return sb.Length == 0
                ? string.Empty
                : "\nRelevant personal projects:" + sb;
        }
    }
}
