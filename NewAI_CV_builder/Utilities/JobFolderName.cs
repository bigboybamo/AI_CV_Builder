using System.Text;

namespace NewAI_CV_builder.Utilities
{
    /// <summary>
    /// Builds the per-job subfolder name used for CVs made from JobSearchBuilder jobs, for example
    /// "Senior Software Engineer" at "Amazon" becomes "senior-software-engineer-amazon".
    /// Only a-z, 0-9 and single hyphens are kept, so the name is always safe as one folder
    /// segment and can never point outside the download folder.
    /// </summary>
    public static class JobFolderName
    {
        public const int MaxLength = 80;

        private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "con", "prn", "aux", "nul",
            "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
            "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9"
        };

        /// <summary>
        /// Returns the folder name for a title and company, or null when neither has any
        /// letters or digits.
        /// </summary>
        public static string? Create(string? title, string? company)
        {
            var builder = new StringBuilder();
            foreach (var ch in $"{title} {company}".ToLowerInvariant())
            {
                if (ch is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
                    builder.Append(ch);
                else if (builder.Length > 0 && builder[^1] != '-')
                    builder.Append('-');
            }

            var name = builder.ToString();
            if (name.Length > MaxLength)
                name = name.Substring(0, MaxLength);

            name = name.Trim('-');
            if (name.Length == 0)
                return null;

            return ReservedNames.Contains(name) ? name + "-job" : name;
        }
    }
}
