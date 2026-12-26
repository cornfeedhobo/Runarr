using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR.Client;
using NUnit.Framework;

namespace NzbDrone.Integration.Test.ApiTests
{
    [TestFixture]
    public class JobsFixture : IntegrationTest
    {
        [TestCase("Sonarr", "includeUnknownSeriesItems")]
        [TestCase("Radarr", "includeUnknownMovieItems")]
        public async Task scan_saved_app_without_writes(string provider, string flag)
        {
            var reject = false;
            var requests = new ConcurrentQueue<string>();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var app = WebApplication.CreateBuilder().Build();
            app.Run(async context =>
            {
                var request = context.Request;
                requests.Enqueue($"{request.Method} {request.Path}{request.QueryString}");
                if (reject || request.Headers["X-Api-Key"] != "test-secret")
                {
                    context.Response.StatusCode = 401;
                    await context.Response.WriteAsync("test-secret /private/");
                    return;
                }

                if (request.Path == "/api/v3/queue")
                {
                    await release.Task.WaitAsync(TimeSpan.FromSeconds(10));
                }

                await context.Response.WriteAsync(request.Path.Value switch
                {
                    "/api/v3/system/status" => """{"version":"9.1.0"}""",
                    "/api/v3/queue" => """{"page":1,"pageSize":100,"totalRecords":1,"records":[{"id":42,"title":"Example","downloadId":"abc","status":"completed","trackedDownloadState":"importPending"}]}""",
                    "/api/v3/manualimport" => """[{"path":"/private/0123456789abcdef0123456789abcdef.mkv"}]""",
                    _ => throw new InvalidOperationException()
                });
            });
            app.Urls.Add("http://127.0.0.1:0");
            await app.StartAsync();

            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            (await client.GetAsync("jobs")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            var settings = new
            {
                name = provider,
                implementation = provider,
                configContract = provider + "Settings",
                fields = new[] { new { name = "baseUrl", value = app.Urls.Single() }, new { name = "apiKey", value = "test-secret" } }
            };
            var saved = await client.PostAsJsonAsync("applications", settings);
            saved.EnsureSuccessStatusCode();
            var applicationId = (int)(await saved.Content.ReadFromJsonAsync<JsonNode>())["id"];
            requests.Clear();
            var messages = new ConcurrentQueue<JsonNode>();
            await using var hub = new HubConnectionBuilder().WithUrl(RootUrl + "signalr/messages", options => options.Headers.Add("X-Api-Key", ApiKey)).Build();
            hub.On<JsonNode>("receiveMessage", message =>
            {
                if ((string)message["name"] == "jobs")
                {
                    messages.Enqueue(message["body"]);
                }
            });
            await hub.StartAsync();

            var body = new { name = "Import scan", applicationId };
            (await client.PostAsJsonAsync("jobs", new { name = " ", applicationId })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await client.PostAsJsonAsync("jobs", new { body.name, applicationId = 0 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var created = await client.PostAsJsonAsync("jobs", new { body.name, applicationId, state = "running", revision = 100, nextDueUtc = DateTime.UtcNow });
            created.StatusCode.Should().Be(HttpStatusCode.Created);
            var id = (int)(await created.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var path = $"jobs/{id}";
            (await client.GetStringAsync(path)).Should().Contain("neverRun").And.NotContain("revision");
            (await client.PutAsJsonAsync(path, new { id = id + 1, body.name, applicationId })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            using var anonymous = new HttpClient { BaseAddress = client.BaseAddress };
            (await anonymous.PostAsync(path + "/run", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await client.PutAsJsonAsync(path, new { body.name, applicationId, intervalMinutes = 0 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await client.PutAsJsonAsync(path, new { body.name, applicationId, intervalMinutes = 1.5 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await client.GetFromJsonAsync<JsonNode>(path))["nextDueUtc"].Should().BeNull();
            var timed = new { body.name, applicationId, intervalMinutes = 10 };
            var update = await client.PutAsJsonAsync(path, timed);
            update.StatusCode.Should().Be(HttpStatusCode.Accepted);
            var due = (await update.Content.ReadFromJsonAsync<JsonNode>())["nextDueUtc"].GetValue<DateTime>();
            due.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(10), TimeSpan.FromSeconds(5));
            requests.Should().BeEmpty();
            try
            {
                (await client.PostAsync(path + "/run", null)).StatusCode.Should().Be(HttpStatusCode.Accepted);
                (await client.PostAsync(path + "/run", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
                (await client.PutAsJsonAsync(path, timed with { name = "Renamed" })).StatusCode.Should().Be(HttpStatusCode.Accepted);
                (await client.DeleteAsync(path)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            }
            finally
            {
                release.TrySetResult();
            }

            var result = await WaitForResult(client, path);
            var definitions = await client.GetFromJsonAsync<JsonArray>("jobs?includeLatestAttempt=false");
            definitions.Single(j => (int)j["id"] == id).AsObject().ContainsKey("latestAttempt").Should().BeFalse();
            var full = await client.GetFromJsonAsync<JsonArray>("jobs");
            full.Single(j => (int)j["id"] == id)["latestAttempt"].Should().NotBeNull();
            result["nextDueUtc"].GetValue<DateTime>().Should().Be(due);
            result["name"].ToString().Should().Be("Renamed");
            result["state"].ToString().Should().Be("succeeded");
            ((int)result["latestAttempt"]["counts"]["flagged"]).Should().Be(1);
            result.ToJsonString().Should().NotContain("test-secret").And.NotContain("/private/");
            requests.Should().HaveCount(2);
            requests.First().Should().StartWith("GET /api/v3/queue?").And.Contain(flag + "=true");
            requests.Last().Should().Be("GET /api/v3/manualimport?downloadId=abc&filterExistingFiles=true");

            reject = true;
            (await client.PostAsync(path + "/run", null)).EnsureSuccessStatusCode();
            var failed = await WaitForResult(client, path);
            failed["state"].ToString().Should().Be("failed");
            var attempt = failed["latestAttempt"];
            attempt["reason"].ToString().Should().Be("credentialsRejected");
            attempt["counts"].Should().BeNull();
            attempt["findings"].Should().BeNull();
            failed.ToJsonString().Should().NotContain("test-secret").And.NotContain("/private/");
            reject = false;
            (await client.PostAsync(path + "/run", null)).EnsureSuccessStatusCode();
            (await WaitForResult(client, path))["state"].ToString().Should().Be("succeeded");
            await hub.StopAsync();
            messages.Should().NotBeEmpty();
            foreach (var message in messages)
            {
                message["action"].ToString().Should().Be("sync");
                message["resource"].Should().BeNull();
            }

            requests.Clear();
            release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                (await client.PostAsync(path + "/run", null)).EnsureSuccessStatusCode();
                WaitForCompletion(() => !requests.IsEmpty, 5000);
                _runner.Restart();
            }
            finally
            {
                release.TrySetResult();
            }

            var interrupted = await WaitForResult(client, path);
            interrupted["state"].ToString().Should().Be("interrupted");
            interrupted["latestAttempt"]["finishedAt"].Should().BeNull();
            interrupted["latestAttempt"]["findings"].Should().BeNull();
            requests.Should().HaveCount(1);

            (await client.DeleteAsync($"applications/{applicationId}")).EnsureSuccessStatusCode();
            (await client.PostAsync(path + "/run", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await client.DeleteAsync(path)).StatusCode.Should().Be(HttpStatusCode.OK);
            (await client.GetAsync(path)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        [Test]
        public async Task multi_app_job_keeps_independent_results_and_continues_after_failure()
        {
            await using var app = WebApplication.CreateBuilder().Build();
            app.Urls.Add("http://127.0.0.1:0");
            var reject = false;
            app.MapGet("/{provider}/api/v3/system/status", () => Results.Ok(new { version = "9.1.0" }));
            app.MapGet("/{provider}/api/v3/queue", (string provider) =>
            {
                if (reject && provider == "Sonarr")
                {
                    return Results.Unauthorized();
                }

                return Results.Ok(new
                {
                    page = 1, pageSize = 100, totalRecords = 1,
                    records = new[] { new { id = 1, title = provider, downloadId = "same", status = "completed", trackedDownloadState = "importBlocked" } }
                });
            });
            app.MapGet("/{provider}/api/v3/manualimport", () => Results.Ok(new[] { new { path = "/private/0123456789abcdef0123456789abcdef.mkv" } }));
            await app.StartAsync();

            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            var types = await client.GetFromJsonAsync<JsonArray>("jobs/types");
            var type = types.Single(t => (string)t["id"] == "hashedFilenames");
            type["implementations"].AsArray().Select(n => (string)n).Should().Contain("Sonarr").And.Contain("Radarr");

            async Task<int> Connect(string provider)
            {
                var saved = await client.PostAsJsonAsync("applications", new
                {
                    name = provider + " multi",
                    implementation = provider,
                    configContract = provider + "Settings",
                    fields = new[] { new { name = "baseUrl", value = app.Urls.Single() + "/" + provider }, new { name = "apiKey", value = "dummy" } }
                });
                saved.EnsureSuccessStatusCode();
                return (int)(await saved.Content.ReadFromJsonAsync<JsonNode>())["id"];
            }

            var first = await Connect("Sonarr");
            var second = await Connect("Radarr");
            var settings = new { name = "Both", jobType = "hashedFilenames", applicationIds = new[] { first, second } };
            (await client.PostAsJsonAsync("jobs", settings with { jobType = "unknown" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await client.PostAsJsonAsync("jobs", settings with { applicationIds = Array.Empty<int>() })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await client.PostAsJsonAsync("jobs", settings with { applicationIds = new[] { first, first } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var created = await client.PostAsJsonAsync("jobs", settings);
            created.EnsureSuccessStatusCode();
            var id = (int)(await created.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var path = "jobs/" + id;

            async Task<JsonNode> Run(string state)
            {
                (await client.PostAsync(path + "/run", null)).EnsureSuccessStatusCode();
                var result = await WaitForResult(client, path);
                result["state"].ToString().Should().Be(state);
                return result["latestAttempt"];
            }

            var both = await Run("succeeded");
            ((int)both["counts"]["flagged"]).Should().Be(2);
            both["results"].AsArray().Select(r => (int)r["applicationId"]).Should().Equal(first, second);
            reject = true;
            var partial = await Run("partial");
            partial["results"][0]["reason"].ToString().Should().Be("credentialsRejected");
            ((int)partial["results"][1]["counts"]["flagged"]).Should().Be(1);
            ((int)partial["counts"]["checked"]).Should().Be(1);
            (await client.DeleteAsync($"applications/{first}")).EnsureSuccessStatusCode();
            var missing = await Run("partial");
            missing["results"][0]["reason"].ToString().Should().Be("missingTarget");
            ((int)missing["counts"]["flagged"]).Should().Be(1);
            (await client.PutAsJsonAsync(path, settings with { applicationIds = new[] { second } })).EnsureSuccessStatusCode();
            (await client.GetFromJsonAsync<JsonNode>(path))["latestAttempt"]["results"].AsArray().Count.Should().Be(2);
            (await client.DeleteAsync(path)).EnsureSuccessStatusCode();
            (await client.DeleteAsync($"applications/{second}")).EnsureSuccessStatusCode();
            var page = await client.GetFromJsonAsync<JsonNode>($"jobs/history?jobId={id}");
            var rows = page["records"].AsArray();
            rows.Count.Should().Be(6);
            rows[0]["jobMissing"].GetValue<bool>().Should().BeTrue();
            rows[0]["applicationMissing"].GetValue<bool>().Should().BeTrue();
            rows.ToJsonString().Should().NotContain("findings").And.NotContain("credentialsRejected");
            var failure = await client.GetFromJsonAsync<JsonNode>($"jobs/history/{rows[2]["id"]}");
            failure["reason"].ToString().Should().Be("credentialsRejected");
            failure["findings"].Should().BeNull();
            var success = await client.GetFromJsonAsync<JsonNode>($"jobs/history/{rows[3]["id"]}");
            ((int)success["counts"]["flagged"]).Should().Be(1);
            success.ToJsonString().Should().NotContain("credentialsRejected").And.NotContain("/private/");
        }

        [Test]
        public async Task search_scope_and_delivery_across_four_instances()
        {
            var commands = new ConcurrentQueue<string>();
            var pairs = new ConcurrentDictionary<char, TaskCompletionSource>();
            var concurrent = false;
            var mode = "normal";
            await using var app = WebApplication.CreateBuilder().Build();
            app.Urls.Add("http://127.0.0.1:0");
            app.MapGet("/{key}/api/v3/system/status", () => Results.Ok(new { version = "9.1.0" }));
            app.MapGet("/{key}/api/v3/wanted/missing", (string key) =>
            {
                var movie = new { id = key[1] - '0', tmdbId = 77, title = "Movie", monitored = true, isAvailable = true };
                var records = mode == "empty" ? Array.Empty<object>() : new object[] { movie, movie };
                return Results.Ok(new { page = 1, pageSize = 100, totalRecords = records.Length, records });
            });
            app.MapGet("/{key}/api/v3/series", (string key) => Results.Ok(new[]
            {
                new
                {
                    id = key[1] - '0', tvdbId = 77, title = "Series", monitored = true,
                    seasons = new[] { new { seasonNumber = 2, monitored = true, statistics = new { episodeFileCount = 9, episodeCount = 10 } } }
                }
            }));
            app.MapGet("/{key}/api/v3/queue", (string key) =>
            {
                if (mode == "unreadable")
                {
                    return Results.Unauthorized();
                }

                var records = mode == "queued" ? new object[] { new { id = 1, movieId = key[1] - '0', status = "paused" } } : Array.Empty<object>();
                return Results.Ok(new { page = 1, pageSize = 100, totalRecords = records.Length, records });
            });
            app.MapPost("/{key}/api/v3/command", async (string key, HttpContext context) =>
            {
                var command = await context.Request.ReadFromJsonAsync<JsonNode>();
                var id = key[0] == 'r' ? command["movieIds"][0] : command["seriesId"];
                commands.Enqueue(key + "/" + id);
                if (concurrent)
                {
                    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    if (pairs.TryAdd(key[0], gate))
                    {
                        await gate.Task.WaitAsync(TimeSpan.FromSeconds(3));
                        await Task.Delay(50);
                    }
                    else
                    {
                        pairs[key[0]].TrySetResult();
                    }
                }

                if (mode == "lost")
                {
                    context.Abort();
                    return Results.Empty;
                }

                return mode == "refused" && key == "r1" ? Results.BadRequest("/private/secret") : Results.Ok(new { id = 9 });
            });
            await app.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            var ids = new System.Collections.Generic.List<int>();
            foreach (var key in new[] { "r1", "r2", "s3", "s4" })
            {
                var provider = key[0] == 'r' ? "Radarr" : "Sonarr";
                var saved = await client.PostAsJsonAsync("applications", new
                {
                    name = "Search " + key, implementation = provider, configContract = provider + "Settings",
                    fields = new[] { new { name = "baseUrl", value = app.Urls.Single() + "/" + key }, new { name = "apiKey", value = "dummy" } }
                });
                saved.EnsureSuccessStatusCode();
                ids.Add((int)(await saved.Content.ReadFromJsonAsync<JsonNode>())["id"]);
            }

            var settings = new { name = "Find", applicationIds = ids.ToArray(), jobType = "searchMissing" };
            var created = await client.PostAsJsonAsync("jobs", settings);
            created.EnsureSuccessStatusCode();
            var initial = await created.Content.ReadFromJsonAsync<JsonNode>();
            var path = "jobs/" + initial["id"];
            initial["searchScope"].ToString().Should().Be("onePerProvider");
            ((bool)initial["concurrentSearches"]).Should().BeFalse();
            foreach (var invalid in new object[] { "wrong", 0 })
            {
                (await client.PutAsJsonAsync(path, new { settings.name, settings.applicationIds, settings.jobType, searchScope = invalid })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            }

            (await client.PutAsJsonAsync(path, new { settings.name, settings.applicationIds, settings.jobType, concurrentSearches = "true" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            commands.Should().BeEmpty();

            async Task<JsonNode> Run()
            {
                pairs.Clear();
                commands.Clear();
                (await client.PostAsync(path + "/run", null)).StatusCode.Should().Be(HttpStatusCode.Accepted);
                return await WaitForResult(client, path);
            }

            foreach (var scope in new[] { "onePerProvider", "combined", "randomProvider" })
            {
                foreach (var enabled in new[] { false, true })
                {
                    concurrent = enabled;
                    var payload = new { settings.name, settings.applicationIds, settings.jobType, searchScope = scope, concurrentSearches = enabled };
                    (await client.PutAsJsonAsync(path, payload)).EnsureSuccessStatusCode();
                    var result = await Run();
                    result["state"].ToString().Should().Be("succeeded");
                    result["latestAttempt"]["results"].AsArray().Count.Should().Be(4);
                    var groups = scope == "onePerProvider" ? 2 : 1;
                    commands.Select(c => c[0]).Distinct().Count().Should().Be(groups);
                    commands.Count.Should().Be(groups * (enabled ? 2 : 1));
                    commands.Distinct().Count().Should().Be(commands.Count);
                    commands.Should().OnlyContain(c => c[1] == c[3]);
                }
            }

            (await client.PutAsJsonAsync(path, new { settings.name, settings.applicationIds, settings.jobType, concurrentSearches = true })).EnsureSuccessStatusCode();
            mode = "refused";
            var partial = await Run();
            partial["state"].ToString().Should().Be("partial");
            partial.ToJsonString().Should().Contain("searchRejected").And.NotContain("/private/");
            commands.Count.Should().Be(4);

            concurrent = false;
            (await client.PutAsJsonAsync(path, settings with { applicationIds = new[] { ids[0] } })).EnsureSuccessStatusCode();
            foreach (var (scenario, outcome, state) in new[]
            {
                ("empty", "noMissing", "succeeded"), ("queued", "allQueued", "succeeded"),
                ("unreadable", "failed", "failed"), ("lost", "unconfirmed", "partial")
            })
            {
                mode = scenario;
                var result = await Run();
                result["state"].ToString().Should().Be(state);
                result["latestAttempt"]["search"]["outcome"].ToString().Should().Be(outcome);
                commands.Count.Should().Be(mode == "lost" ? 1 : 0);
                var page = await client.GetFromJsonAsync<JsonNode>($"jobs/history?jobId={initial["id"]}");
                page.ToJsonString().Should().NotContain("\"search\"");
                var row = await client.GetFromJsonAsync<JsonNode>($"jobs/history/{page["records"][0]["id"]}");
                row["search"]["outcome"].ToString().Should().Be(outcome);
                row["counts"].Should().BeNull();
            }

            (await client.DeleteAsync(path)).EnsureSuccessStatusCode();
            foreach (var id in ids)
            {
                (await client.DeleteAsync("applications/" + id)).EnsureSuccessStatusCode();
            }
        }

        private static async Task<JsonNode> WaitForResult(HttpClient client, string path)
        {
            for (var i = 0; i < 100; i++)
            {
                var job = await client.GetFromJsonAsync<JsonNode>(path);
                if (job["state"].ToString() is not ("waiting" or "running"))
                {
                    return job;
                }

                await Task.Delay(50);
            }

            throw new TimeoutException("Job did not finish");
        }
    }
}
