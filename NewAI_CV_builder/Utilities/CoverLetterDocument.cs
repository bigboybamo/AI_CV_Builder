namespace NewAI_CV_builder.Utilities
{
    public class CoverLetterDocument
    {
        public required string Greeting { get; init; }
        public required IReadOnlyList<string> Paragraphs { get; init; }
        public required string Closing { get; init; }

        public string ToPlainText() => string.Join(
            Environment.NewLine + Environment.NewLine,
            new[] { Greeting }
                .Concat(Paragraphs)
                .Append(Closing));
    }
}
