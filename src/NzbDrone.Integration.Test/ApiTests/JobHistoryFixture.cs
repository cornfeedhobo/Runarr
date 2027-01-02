using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;

namespace NzbDrone.Integration.Test.ApiTests
{
    public class JobHistoryFixture : IntegrationTest
    {
        [TestCase(false)]
        [TestCase(true)]
        public async Task localized_history_keeps_failed_and_empty_queues_distinct(bool audioOnly)
        {
            await using var server = WebApplication.CreateBuilder().Build();
            server.Urls.Add("http://127.0.0.1:0");
            server.MapGet("/{name}/api/v3/system/status", () => Results.Ok(new { version = "4.0.0" }));
            server.MapGet("/failed/api/v3/queue", () => Results.Text("private error", statusCode: 403));
            server.MapGet("/empty/api/v3/queue", () => Results.Ok(new { page = 1, pageSize = 100, totalRecords = 0, records = Array.Empty<object>() }));
            server.MapGet("/empty/api/v3/series", () => Results.Ok(new[]
            {
                new { id = 1, tvdbId = 2, title = "Show", path = "/library/show", translations = Array.Empty<object>(), alternateTitles = Array.Empty<object>() }
            }));
            server.MapGet("/empty/api/v3/rootfolder", () => Results.Ok(new[] { new { path = "/library" } }));
            await server.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            async Task<int> Connect(string name)
            {
                var response = await client.PostAsJsonAsync("applications", new
                {
                    name, implementation = "Sonarr", configContract = "SonarrSettings",
                    fields = new[] { new { name = "baseUrl", value = server.Urls.Single() + "/" + name }, new { name = "apiKey", value = "secret" } }
                });
                response.EnsureSuccessStatusCode();
                return (int)(await response.Content.ReadFromJsonAsync<JsonNode>())["id"];
            }

            var ids = new[] { await Connect("failed"), await Connect("empty") };
            using var root = audioOnly ? await client.PostAsJsonAsync("rootfolder", new { path = GetTempDirectory("downloads") }) : null;
            root?.EnsureSuccessStatusCode();
            object options = audioOnly ? new { matchMethod = "audioOnly", keepAudioLanguages = new[] { 1 } } : new { keepTitleLanguages = new[] { 1 } };
            var created = await client.PostAsJsonAsync("jobs", new
            {
                name = "Preview", jobType = "removeLocalizedReleases", applicationIds = ids, cleanupOptions = options
            });
            created.EnsureSuccessStatusCode();
            var jobId = (int)(await created.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var path = $"jobs/{jobId}";
            (await client.PostAsync(path + "/run", null)).EnsureSuccessStatusCode();
            var job = await JobsFixture.WaitForResult(client, path);
            job["state"].ToString().Should().Be("partial");
            var results = job["latestAttempt"]["results"].AsArray();
            results.Should().HaveCount(2);
            var rows = (await client.GetFromJsonAsync<JsonNode>($"jobs/history?jobId={jobId}"))["records"].AsArray();
            rows.Should().HaveCount(2);
            foreach (var row in rows)
            {
                row["cleanup"].Should().BeNull();
                var detail = await client.GetFromJsonAsync<JsonNode>($"jobs/history/{row["id"]}");
                var cleanup = detail["cleanup"];
                cleanup.ToString().Should().NotContain("secret").And.NotContain("/library").And.NotContain("private error");
                cleanup.ToJsonString().Should().Be(results[(int)row["ordinal"]]["cleanup"].ToJsonString());
                if ((int)row["applicationId"] == ids[0])
                {
                    ((int)cleanup["failure"]["statusCode"]).Should().Be(403);
                    cleanup["matched"].Should().BeNull();
                    cleanup["eligible"].Should().BeNull();
                    detail["state"].ToString().Should().Be("failed");
                }
                else
                {
                    cleanup["failure"].Should().BeNull();
                    ((int)cleanup["eligible"]).Should().Be(0);
                    if (audioOnly)
                    {
                        cleanup.AsObject().ContainsKey("matched").Should().BeFalse();
                        cleanup.AsObject().ContainsKey("titleLanguageNames").Should().BeFalse();
                        cleanup["options"]["matchMethod"].ToString().Should().Be("audioOnly");
                        cleanup["keepAudioLanguageNames"][0].ToString().Should().Be("English");
                    }
                    else
                    {
                        ((int)cleanup["matched"]).Should().Be(0);
                    }

                    detail["state"].ToString().Should().Be("succeeded");
                }
            }

            (await client.DeleteAsync(path)).EnsureSuccessStatusCode();
            if (root != null)
            {
                (await client.DeleteAsync(root.Headers.Location)).EnsureSuccessStatusCode();
            }

            foreach (var id in ids)
            {
                (await client.DeleteAsync($"applications/{id}")).EnsureSuccessStatusCode();
            }
        }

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
            cleanup["nameKey"].ToString().Should().Be("JobQueueRemoveDownloadsFromTheWrongSeries");
            cleanup["descriptionKey"].ToString().Should().Be("JobQueueRemoveDownloadsFromTheWrongSeriesHelp");
            cleanup["implementations"].AsArray().ToJsonString().Should().Be("[\"Sonarr\"]");
            var search = System.Linq.Enumerable.Single(types, t => (string)t["id"] == "searchMissing");
            search["nameKey"].ToString().Should().Be("JobSearchMissingContent");
            search["descriptionKey"].ToString().Should().Be("JobSearchMissingContentHelp");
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
