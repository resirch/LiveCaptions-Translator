using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace LiveCaptionsTranslator.utils
{
    public static class UpdateUtil
    {
        public const string GitHubRepoUrl = "https://github.com/resirch/LiveCaptions-Translator";
        public const string GitHubReleasesUrl = "https://github.com/resirch/LiveCaptions-Translator/releases";
        public const string GitHubLatestReleaseApi = "https://api.github.com/repos/resirch/LiveCaptions-Translator/releases/latest";

        public static async Task<string> GetLatestVersion()
        {
            string apiUrl = GitHubLatestReleaseApi;

            using var client = new HttpClient()
            {
                Timeout = TimeSpan.FromSeconds(3)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LiveCaptions-Translator");
            using var responseMessage = await client.GetAsync(apiUrl);
            // Nothing has been released yet.
            if (responseMessage.StatusCode == HttpStatusCode.NotFound)
                return string.Empty;
            responseMessage.EnsureSuccessStatusCode();
            string response = await responseMessage.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(response);
            var latestVersionRaw = doc.RootElement.GetProperty("tag_name").GetString();
            var latestVersion = string.IsNullOrEmpty(latestVersionRaw)
                ? String.Empty
                : RegexPatterns.VersionNumber().Replace(latestVersionRaw, "");
            return latestVersion;
        }

        public static bool IsNewer(string? latestVersion, Version? currentVersion)
        {
            return Version.TryParse(latestVersion, out var latest) && currentVersion != null &&
                   Normalize(latest) > Normalize(currentVersion);
        }

        // "1.8.0" and "1.8.0.0" are the same version, but `Version` does not think so.
        private static Version Normalize(Version version) => new(
            version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
    }
}
