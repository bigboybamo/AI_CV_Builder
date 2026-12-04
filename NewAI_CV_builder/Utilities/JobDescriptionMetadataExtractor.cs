using System.Text.RegularExpressions;

namespace NewAI_CV_builder.Utilities
{
    public sealed record JobDescriptionMetadata(string? CompanyName, string? PositionTitle);

    public static partial class JobDescriptionMetadataExtractor
    {
        public static JobDescriptionMetadata Extract(string? jobDescription)
        {
            if (string.IsNullOrWhiteSpace(jobDescription))
                return new JobDescriptionMetadata(null, null);

            var lines = jobDescription
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(line => line.Length <= 240)
                .ToList();

            var companyName = FindLabelledValue(lines, CompanyLabelRegex());
            var positionTitle = FindLabelledValue(lines, PositionLabelRegex());

            foreach (var line in lines)
            {
                if (!string.IsNullOrWhiteSpace(companyName) && !string.IsNullOrWhiteSpace(positionTitle))
                    break;

                var match = HiringTitleAtCompanyRegex().Match(line);
                if (match.Success)
                {
                    companyName ??= CleanCompanyName(match.Groups["company"].Value);
                    positionTitle ??= CleanValue(match.Groups["title"].Value);
                    continue;
                }

                match = CompanyHiringTitleRegex().Match(line);
                if (match.Success)
                {
                    companyName ??= CleanCompanyName(match.Groups["company"].Value);
                    positionTitle ??= CleanValue(match.Groups["title"].Value);
                    continue;
                }

                match = PositionAtCompanyRegex().Match(line);
                if (match.Success)
                {
                    companyName ??= CleanCompanyName(match.Groups["company"].Value);
                    positionTitle ??= CleanValue(match.Groups["title"].Value);
                    continue;
                }

                match = AboutCompanyRegex().Match(line);
                if (match.Success)
                    companyName ??= CleanCompanyName(match.Groups["company"].Value);
            }

            return new JobDescriptionMetadata(companyName, positionTitle);
        }

        private static string? FindLabelledValue(IEnumerable<string> lines, Regex regex)
        {
            foreach (var line in lines)
            {
                var match = regex.Match(line);
                if (match.Success)
                    return CleanValue(match.Groups["value"].Value);
            }

            return null;
        }

        private static string? CleanCompanyName(string value)
        {
            var cleaned = CleanValue(value);
            if (cleaned is null)
                return null;

            cleaned = Regex.Replace(cleaned, @"^(?:our\s+client|the\s+company)[,\s]+", string.Empty,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Trim();

            return cleaned.Equals("we", StringComparison.OrdinalIgnoreCase) ||
                   cleaned.Equals("our team", StringComparison.OrdinalIgnoreCase)
                ? null
                : cleaned;
        }

        private static string? CleanValue(string value)
        {
            var cleaned = value.Trim().Trim('"', '\'', '“', '”', '.', ',', ';', ':', '-', '–', '—');
            return string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
        }

        [GeneratedRegex(@"^(?:company(?:\s+name)?|organisation|organization|employer)\s*[:\-–—]\s*(?<value>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex CompanyLabelRegex();

        [GeneratedRegex(@"^(?:job\s+title|position(?:\s+title)?|role)\s*[:\-–—]\s*(?<value>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex PositionLabelRegex();

        [GeneratedRegex(@"^(?<company>.+?)\s+(?:is|are)\s+(?:currently\s+)?(?:hiring|seeking|looking\s+for)\s+(?:an?\s+)?(?<title>.+?)(?:\s+to\s+join\b.*|\s+who\s+will\b.*|[!?]|\.?$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex CompanyHiringTitleRegex();

        [GeneratedRegex(@"^(?:we(?:'re|\s+are)?\s+)?(?:are\s+)?(?:hiring|seeking|looking\s+for)\s+(?:an?\s+)?(?<title>.+?)\s+at\s+(?<company>[^.!?]+)[.!?]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex HiringTitleAtCompanyRegex();

        [GeneratedRegex(@"^(?:apply(?:ing)?\s+for\s+)?(?:the\s+)?(?<title>.+?)\s+(?:role|position)\s+at\s+(?<company>[^.!?]+)[.!?]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex PositionAtCompanyRegex();

        [GeneratedRegex(@"^about\s+(?<company>[^:|]+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex AboutCompanyRegex();
    }
}
