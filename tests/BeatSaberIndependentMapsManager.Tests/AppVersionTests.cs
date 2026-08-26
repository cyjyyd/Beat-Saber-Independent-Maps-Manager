using System.Threading.Tasks;
using Xunit;

namespace BeatSaberIndependentMapsManager.Tests
{
    public class AppVersionTests
    {
        [Fact]
        public void CurrentVersion_IsSemver()
        {
            Assert.Matches(@"^\d+\.\d+\.\d+$", AppVersion.CurrentVersion);
            Assert.Equal("v" + AppVersion.CurrentVersion, AppVersion.VersionString);
        }

        [Fact]
        public void CompareTo_SameVersion_IsZero()
        {
            Assert.Equal(0, AppVersion.CompareTo(AppVersion.CurrentVersion));
            Assert.Equal(0, AppVersion.CompareTo(AppVersion.VersionString));
        }

        [Fact]
        public void IsUpdateAvailable_HigherMajor_True()
        {
            var parts = AppVersion.CurrentVersion.Split('.');
            parts[0] = (int.Parse(parts[0]) + 1).ToString();
            Assert.True(AppVersion.IsUpdateAvailable(string.Join(".", parts)));
        }

        [Fact]
        public void IsUpdateAvailable_CurrentOrOlder_False()
        {
            Assert.False(AppVersion.IsUpdateAvailable(AppVersion.VersionString));
            Assert.False(AppVersion.IsUpdateAvailable("1.0.0"));
        }

        [Fact]
        public async Task CheckForUpdateAsync_LiveGitHubLatest_HasZipAndRespectsCurrentVersion()
        {
            using var manager = new UpdateManager(new Config());
            using var client = new GitHubReleaseClient();
            var release = await client.GetLatestReleaseAsync();

            Assert.NotNull(release);
            Assert.False(string.IsNullOrWhiteSpace(release!.TagName));
            Assert.False(release.Prerelease);
            Assert.False(release.Draft);

            var zip = client.GetZipAsset(release);
            Assert.NotNull(zip);
            Assert.EndsWith(".zip", zip!.Name, System.StringComparison.OrdinalIgnoreCase);
            Assert.True(zip.Size > 0);

            var info = await manager.CheckForUpdateAsync();
            if (AppVersion.IsUpdateAvailable(release.TagName))
            {
                Assert.NotNull(info);
                Assert.Equal(release.TagName, info!.NewVersion);
                Assert.Equal(AppVersion.VersionString, info.CurrentVersion);
                Assert.False(string.IsNullOrWhiteSpace(info.DownloadUrl));
            }
            else
            {
                Assert.Null(info);
            }
        }
    }
}
