namespace Core.Supports.Configs
{
    /// <summary>Formats configuration keys for the error messages of the startup checks.</summary>
    public static class ConfigurationKeys
    {
        /// <summary>Returns the environment variable name of <paramref name="key"/>, e.g. <c>Api:AudDUrl</c> becomes <c>Api__AudDUrl</c>.</summary>
        public static string ToEnvironmentVariableName(string key) => key.Replace(":", "__");
    }
}
