using System;
using System.Collections.Generic;
using System.Text;

namespace NewAI_CV_builder.Utilities
{
    public static class AtsResumePromptBuilder
    {
        public static string Build(string jobDescription, string resumeJson)
        {
            if (string.IsNullOrWhiteSpace(jobDescription))
                throw new ArgumentException("Job description cannot be empty.", nameof(jobDescription));

            if (string.IsNullOrWhiteSpace(resumeJson))
                throw new ArgumentException("Resume JSON cannot be empty.", nameof(resumeJson));

            // Normalise line endings for consistency
            jobDescription = jobDescription.Replace("\r\n", "\n");
            resumeJson = resumeJson.Replace("\r\n", "\n");

            return $"""
Task:
1. Act like a sophisticated modern Applicant Tracking System (ATS), trained on the filtering rules and logic used by Greenhouse, Lever, SmartRecruiters, Workable, BambooHR, BreezyHR and Taleo.
2. Rewrite the "work" -> "highlights" of the resume JSON to better align with the job description and achieve a high ATS ranking.
3. Fill in every placeholder token in the resume JSON with a concrete value chosen from the job description.

Placeholder rules:
- The resume JSON is an agnostic template that contains placeholder tokens written in UPPERCASE inside square brackets, e.g. [LANGUAGE_1], [BACKEND_FRAMEWORK], [DATABASE_1].
- Replace EVERY such token with a real, specific technology, tool, language, or value that matches the stack and requirements in the job description (e.g. [LANGUAGE_1] -> "Python", [DATABASE_1] -> "PostgreSQL").
- This applies everywhere tokens appear, especially the "skills" -> "keywords" arrays.
- The final JSON MUST NOT contain any square-bracket placeholder tokens. Do not leave, invent, or add new bracketed tokens.
- Choose values that are believable and consistent with the candidate's experience; do not duplicate the same technology across unrelated skill groups.

Optimisation goals:
- Increase keyword match rate with the job description
- Use UK-standard terminology and phrasing
- Emphasise production systems, testing, maintenance, and scalability
- Prefer concise, impact-focused bullets (1–2 lines each)

ATS-specific rules:
- Prefer exact keyword matches over synonyms when reasonable
- Reorder highlights so the most relevant bullets appear first
- Avoid US-centric phrasing; use UK-neutral or UK-standard language
- Keep achievements believable and consistent with senior-level experience

Output rules:
- Return ONLY the full edited JSON
- Do NOT wrap the output in a markdown code block
- Keep the JSON schema/structure the same
- Edit text inside work -> highlights and replace all placeholder tokens (including in skills -> keywords); do not otherwise restructure the JSON

JOB DESCRIPTION:
<<<
{jobDescription}
>>>

CANDIDATE JSON RESUME:
<<<
{resumeJson}
>>>
""";
        }

        public static string BuildUpwork(UpworkProposalRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);

            if (string.IsNullOrWhiteSpace(request.JobDescription))
                throw new ArgumentException("Job description cannot be empty.", nameof(request.JobDescription));

            if (string.IsNullOrWhiteSpace(request.JobType))
                throw new ArgumentException("Job type cannot be empty.", nameof(request.JobType));

            return request.JobType switch
            {
                "Web Developer" =>
                    UpworkPromptTemplates.Build(UpworkPromptTemplates.WebDeveloperCoverLetter, request),

                "Desktop Developer" =>
                    UpworkPromptTemplates.Build(UpworkPromptTemplates.DesktopDeveloperCoverLetter, request),

                "AI Developer" =>
                    UpworkPromptTemplates.Build(UpworkPromptTemplates.AiDeveloperCoverLetter, request),

                "Other" =>
                    UpworkPromptTemplates.Build(UpworkPromptTemplates.OtherCoverLetter, request),

                _ =>
                    UpworkPromptTemplates.Build(UpworkPromptTemplates.TechnicalWriterCoverLetter, request)
            };
        }

        public static string BuildCoverLetter(CoverLetterRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);

            if (string.IsNullOrWhiteSpace(request.JobDescription))
                throw new ArgumentException("Job description cannot be empty.", nameof(request.JobDescription));

            if (string.IsNullOrWhiteSpace(request.JobType))
                throw new ArgumentException("Job type cannot be empty.", nameof(request.JobType));

            return CoverLetterPromptTemplates.Build(request);
        }

    }
}
