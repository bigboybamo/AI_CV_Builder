namespace NewAI_CV_builder.Utilities
{
    public class CoverLetterRequest
    {
        public required string JobDescription { get; init; }
        public required string JobType { get; init; }
        public string? ResumeJson { get; init; }
        public string? CandidateName { get; init; }
        public string? CompanyName { get; init; }
        public string? HiringManagerName { get; init; }
        public string? PositionTitle { get; init; }
        public IEnumerable<string>? RuntimeRules { get; init; }
        public IEnumerable<ProjectHighlight>? ProjectHighlights { get; init; }
    }
}
