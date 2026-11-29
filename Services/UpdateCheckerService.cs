using System;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ETS2_ModTool
{
    public sealed record UpdateCheckResult(bool IsUpdateAvailable, string LatestVersionTag, string ReleaseUrl);

    public static class UpdateCheckerService
    {
        /// <summary>
        /// Set to false in frozen legacy builds to disable online GitHub release checks completely.
        /// </summary>
        public const bool EnableUpdateCheck = true;

        public const string LatestReleaseApiUrl = "https://api.github.com/repos/refskegg/ETS2-Economy-Equalizer/releases/latest";
        public const string FallbackReleasesPageUrl = "https://github.com/refskegg/ETS2-Economy-Equalizer/releases";

        private static readonly HttpClient HttpClient = new()
        {
            Timeout = TimeSpan.FromSeconds(5)
        };

        public static async Task<UpdateCheckResult?> CheckForUpdateAsync(string currentVersionRaw, CancellationToken cancellationToken = default)
        {
#pragma warning disable CS0162
            if (!EnableUpdateCheck)
                return null;
#pragma warning restore CS0162

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
                request.Headers.UserAgent.ParseAdd($"ETS2-Economy-Equalizer/{currentVersionRaw}");
                request.Headers.Accept.ParseAdd("application/vnd.github+json");

                using HttpResponseMessage response = await HttpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    return null;

                string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(json))
                    return null;

                using JsonDocument doc = JsonDocument.Parse(json);
                JsonElement root = doc.RootElement;

                if (!root.TryGetProperty("tag_name", out JsonElement tagEl))
                    return null;

                string? latestTag = tagEl.GetString();
                if (string.IsNullOrWhiteSpace(latestTag))
                    return null;

                string releaseUrl = root.TryGetProperty("html_url", out JsonElement urlEl) && !string.IsNullOrWhiteSpace(urlEl.GetString())
                    ? urlEl.GetString()!
                    : FallbackReleasesPageUrl;

                bool isNewer = IsNewerVersion(latestTag, currentVersionRaw);
                return new UpdateCheckResult(isNewer, latestTag, releaseUrl);
            }
            catch
            {
                return null;
            }
        }

        public static bool IsNewerVersion(string latestTag, string currentVersion)
        {
            Version? latestNorm = ParseNormalizedVersion(latestTag);
            Version? currentNorm = ParseNormalizedVersion(currentVersion);
            if (latestNorm == null || currentNorm == null)
                return false;

            return latestNorm > currentNorm;
        }

        private static Version? ParseNormalizedVersion(string? input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return null;

            Match match = Regex.Match(input.Trim(), @"\d+(\.\d+){1,3}");
            if (!match.Success)
                return null;

            if (!Version.TryParse(match.Value, out Version? parsed))
                return null;

            return new Version(
                parsed.Major,
                Math.Max(0, parsed.Minor),
                Math.Max(0, parsed.Build),
                Math.Max(0, parsed.Revision));
        }
    }
}
