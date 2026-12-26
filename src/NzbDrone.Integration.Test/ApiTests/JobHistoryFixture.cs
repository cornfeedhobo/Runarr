using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using FluentAssertions;
using NUnit.Framework;

namespace NzbDrone.Integration.Test.ApiTests
{
    public class JobHistoryFixture : IntegrationTest
    {
        [Test]
        public async Task only_authenticated_reads_with_valid_options_are_allowed()
        {
            using var client = new HttpClient { BaseAddress = new System.Uri(RootUrl + "api/v1/") };
            const string path = "jobs/history";
            (await client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await client.GetAsync(path + "/1")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            var types = await client.GetFromJsonAsync<JsonArray>("jobs/types");
            var cleanup = System.Linq.Enumerable.Single(types, t => (string)t["id"] == "removeWrongSeriesDownloads");
            cleanup["nameKey"].ToString().Should().Be("JobRemoveWrongSeriesDownloads");
            cleanup["implementations"].AsArray().ToJsonString().Should().Be("[\"Sonarr\"]");
            var search = System.Linq.Enumerable.Single(types, t => (string)t["id"] == "searchMissing");
            search["nameKey"].ToString().Should().Be("JobSearchMissing");
            search["implementations"].AsArray().ToJsonString().Should().Contain("Radarr").And.Contain("Sonarr");
            var page = await client.GetFromJsonAsync<JsonNode>(path + "?jobId=9999&page=8");
            ((int)page["totalRecords"]).Should().Be(0);
            ((int)page["pageSize"]).Should().Be(20);
            ((int)page["page"]).Should().Be(1);
            foreach (var option in new[] { "jobId=0", "page=0", "pageSize=10", "sortKey=name", "sortDirection=other" })
            {
                (await client.GetAsync(path + "?" + option)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            }

            (await client.GetAsync(path + "/99999")).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.PostAsync(path, null)).IsSuccessStatusCode.Should().BeFalse();
            (await client.GetAsync("history")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
    }
}
