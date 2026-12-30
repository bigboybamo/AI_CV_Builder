namespace NewAI_CV_builder.Utilities
{
    /// <summary>
    /// Settings for the local JobSearchBuilder bridge, read from JSB_BRIDGE_ENABLED,
    /// JSB_BRIDGE_PORT and JSB_BRIDGE_TOKEN. The bridge is off unless explicitly enabled.
    /// </summary>
    public sealed record JsbBridgeSettings(int Port, string Token)
    {
        public const int DefaultPort = 5187;
        public const int MinTokenLength = 16;

        public const string EnabledSetting = "JSB_BRIDGE_ENABLED";
        public const string PortSetting = "JSB_BRIDGE_PORT";
        public const string TokenSetting = "JSB_BRIDGE_TOKEN";

        /// <summary>
        /// Reads the settings through <paramref name="getVariable"/> (normally
        /// <see cref="Environment.GetEnvironmentVariable(string)"/>). Returns no settings and no
        /// problem when the bridge is disabled, and a problem when it is enabled but misconfigured.
        /// </summary>
        public static JsbBridgeSettingsResult Load(Func<string, string?> getVariable)
        {
            if (!IsEnabled(getVariable(EnabledSetting)))
                return new JsbBridgeSettingsResult(null, null);

            var port = DefaultPort;
            var portText = getVariable(PortSetting);
            if (!string.IsNullOrWhiteSpace(portText) &&
                (!int.TryParse(portText.Trim(), out port) || port < 1024 || port > 65535))
            {
                return new JsbBridgeSettingsResult(null,
                    $"{PortSetting} must be a whole number from 1024 to 65535.");
            }

            var token = getVariable(TokenSetting)?.Trim();
            if (string.IsNullOrEmpty(token) || token.Length < MinTokenLength)
            {
                return new JsbBridgeSettingsResult(null,
                    $"{TokenSetting} must be set to a secret of at least {MinTokenLength} characters.");
            }

            return new JsbBridgeSettingsResult(new JsbBridgeSettings(port, token), null);
        }

        // The generated record ToString would print the token; keep it out of logs and debuggers.
        public override string ToString() => $"JsbBridgeSettings {{ Port = {Port}, Token = (hidden) }}";

        private static bool IsEnabled(string? value) =>
            value?.Trim().ToLowerInvariant() is "true" or "1" or "yes";
    }

    public sealed record JsbBridgeSettingsResult(JsbBridgeSettings? Settings, string? Problem);
}
