using log4net;
using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HyperionScreenCap.Helper
{
    /// <summary>
    /// Checks the latest GitHub release of the fork.
    /// </summary>
    static class UpdateChecker
    {
        public const string REPOSITORY_URL = "https://github.com/Dranlion/HyperionScreenCap";
        private const string LATEST_RELEASE_API_URL = "https://api.github.com/repos/Dranlion/HyperionScreenCap/releases/latest";

        private static readonly ILog LOG = LogManager.GetLogger(typeof(UpdateChecker));

        public class Release
        {
            [JsonPropertyName("tag_name")]
            public string TagName { get; set; }

            [JsonPropertyName("name")]
            public string Name { get; set; }

            [JsonPropertyName("body")]
            public string Body { get; set; }

            [JsonPropertyName("html_url")]
            public string HtmlUrl { get; set; }

            [JsonPropertyName("published_at")]
            public DateTime PublishedAt { get; set; }

            public Version Version
            {
                get
                {
                    string text = (TagName ?? "").TrimStart('v', 'V');
                    int suffix = text.IndexOfAny(new[] { '-', '+' });
                    if ( suffix >= 0 )
                        text = text.Substring(0, suffix);
                    return Version.TryParse(text, out Version version) ? version : new Version(0, 0);
                }
            }
        }

        public static Version CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0);

        public static string CurrentVersionText
        {
            get
            {
                Version version = CurrentVersion;
                return $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
            }
        }

        public static async Task<Release> GetLatestReleaseAsync()
        {
            using ( var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) } )
            {
                client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("HyperionScreenCap", CurrentVersionText));
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
                string json = await client.GetStringAsync(LATEST_RELEASE_API_URL).ConfigureAwait(false);
                return JsonSerializer.Deserialize<Release>(json);
            }
        }

        /// <summary>
        /// Checks for an update in the background and shows the result on the UI thread.
        /// </summary>
        /// <param name="isStartupCheck">When true, nothing is shown if there is no update or the check fails.</param>
        public static async void StartUpdateCheck(bool isStartupCheck, IWin32Window owner = null)
        {
            LOG.Info("Starting update check");
            Release latest = null;
            try
            {
                latest = await GetLatestReleaseAsync();
            }
            catch ( Exception ex )
            {
                LOG.Warn($"Update check failed: {ex.Message}");
            }

            if ( latest != null && latest.Version > CurrentVersion )
            {
                LOG.Info($"Update available: {latest.TagName}");
                string notes = latest.Body ?? "";
                if ( notes.Length > 1200 )
                    notes = notes.Substring(0, 1200) + "…";
                string message = $"Version {latest.TagName} is available (you have {CurrentVersionText}).\n\n{notes}\n\nOpen the download page?";
                if ( MessageBox.Show(owner, message, "Hyperion Screen Capture update", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes )
                    MiscUtils.OpenUrl(latest.HtmlUrl ?? REPOSITORY_URL + "/releases");
            }
            else if ( !isStartupCheck )
            {
                string message = latest == null
                    ? "Unable to check for updates. Please check your internet connection."
                    : $"You have the latest version ({CurrentVersionText}).";
                MessageBox.Show(owner, message, "Hyperion Screen Capture update", MessageBoxButtons.OK,
                    latest == null ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
        }
    }
}
