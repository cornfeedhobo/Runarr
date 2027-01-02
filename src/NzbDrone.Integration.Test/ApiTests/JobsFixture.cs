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
        [TestCase("Sonarr", "ignore", "blocklistOnly", "removeFromClient=false&blocklist=true&skipRedownload=true&changeCategory=false")]
        [TestCase("Radarr", "removeFromClient", "doNotBlocklist", "removeFromClient=true&blocklist=false&skipRedownload=true&changeCategory=false")]
        [TestCase("Radarr", "changeCategory", "blocklistAndSearch", "removeFromClient=false&blocklist=true&skipRedownload=false&changeCategory=true")]
        public async Task hash_filename_cleanup_lists_once_and_rechecks_only_blocked_matches(string provider, string removalMethod, string blocklistMethod, string flags)
        {
            await using var server = WebApplication.CreateBuilder().Build();
            server.Urls.Add("http://127.0.0.1:0");
            var listings = new ConcurrentQueue<string>();
            var previews = new ConcurrentQueue<string>();
            var writes = new ConcurrentQueue<string>();
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            server.MapGet("/api/v3/system/status", () => new { version = "9.1.0" });
            server.MapGet("/api/v3/rootfolder", () => new[] { new { path = "/library" } });
            server.MapGet("/api/v3/queue", () =>
            {
                var records = Enumerable.Range(1, 6).Where(id => id != 1 || writes.IsEmpty).Select(id => new
                {
                    id, title = $"Release{id}", outputPath = $"/downloads/Release{id}", size = 1234, downloadClient = "Downloader",
                    downloadId = $"transfer{id}", downloadClientHasPostImportCategory = true, status = "completed",
                    trackedDownloadState = id == 2 ? "importPending" : "importBlocked",
                    seriesId = provider == "Sonarr" ? id : (int?)null, movieId = provider == "Radarr" ? id : (int?)null
                }).ToArray();
                return new { page = 1, pageSize = 100, totalRecords = records.Length, records };
            });
            server.MapGet("/api/v3/filesystem/mediafiles", async (string path) =>
            {
                listings.Enqueue(path);
                started.TrySetResult();
                await release.Task;
                return Enumerable.Range(1, 6).Select(id => new
                {
                    path = $"/downloads/Release{id}/{(id <= 4 ? new string('a', 32) : "Readable")}.mkv.strm"
                });
            });
            server.MapGet("/api/v3/manualimport", (string downloadId, bool filterExistingFiles) =>
            {
                previews.Enqueue(downloadId);
                var id = downloadId.Last();
                var file = id is '1' or '2' or '4' || (id == '3' && filterExistingFiles) ? new string('a', 32) : "Readable";
                var size = id == '4' && !filterExistingFiles ? 1235 : 1234;
                return new[] { new { downloadId, path = $"/downloads/Release{id}/{file}.mkv.strm", size } };
            });
            server.MapDelete("/api/v3/queue/{id}", (HttpRequest request) =>
            {
                writes.Enqueue(request.Path + request.QueryString);
                return Results.NoContent();
            });
            await server.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            var saved = await client.PostAsJsonAsync("applications", new
            {
                name = provider + " hash filename cleanup", implementation = provider, configContract = provider + "Settings",
                fields = new[] { new { name = "baseUrl", value = server.Urls.Single() }, new { name = "apiKey", value = "dummy" } }
            });
            saved.EnsureSuccessStatusCode();
            var appId = (int)(await saved.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var body = new { name = "Hashes", jobType = "hashedFilenames", applicationIds = new[] { appId } };
            var created = await client.PostAsJsonAsync("jobs", body);
            created.EnsureSuccessStatusCode();
            var jobId = (int)(await created.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var path = $"jobs/{jobId}";
            (await client.PostAsync(path + "/run", null)).EnsureSuccessStatusCode();
            try
            {
                await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                var jobs = await client.GetFromJsonAsync<JsonArray>("jobs?includeLatestAttempt=false");
                var progress = jobs.Single(j => (int)j["id"] == jobId)["progress"];
                progress["stage"].ToString().Should().Be("files");
                ((int)progress["total"]).Should().Be(6);
                var page = await client.GetFromJsonAsync<JsonNode>($"jobs/history?jobId={jobId}");
                var detail = await client.GetFromJsonAsync<JsonNode>($"jobs/history/{page["records"][0]["id"]}");
                detail["progress"].ToJsonString().Should().Be(progress.ToJsonString());
                listings.Should().Equal("/downloads");
            }
            finally
            {
                release.TrySetResult();
            }

            var preview = await WaitForResult(client, path);
            preview["progress"].Should().BeNull();
            ((int)preview["latestAttempt"]["counts"]["flagged"]).Should().Be(4);
            listings.Should().Equal("/downloads");
            previews.Should().BeEmpty();
            writes.Should().BeEmpty();
            var options = new { removalMethod, blocklistMethod, confirmEnabled = true };
            (await client.PutAsJsonAsync(path, new { body.name, body.jobType, body.applicationIds, cleanupOptions = options })).EnsureSuccessStatusCode();
            (await client.PostAsync(path + "/run", null)).EnsureSuccessStatusCode();
            var result = await WaitForResult(client, path);
            var unverified = removalMethod == "removeFromClient";
            result["state"].ToString().Should().Be(unverified ? "partial" : "succeeded");
            var report = result["latestAttempt"]["cleanup"];
            report["items"].AsArray().Select(item => (string)item["reason"]).Should().Equal(
                unverified ? "unconfirmed" : "hashedRemoved", "importPending", "changed", "changed");
            listings.Should().Equal("/downloads", "/downloads");
            previews.Should().Equal("transfer1", "transfer1", "transfer3", "transfer3", "transfer4", "transfer4");
            writes.Should().Equal("/api/v3/queue/1?" + flags);
            (await client.DeleteAsync(path)).EnsureSuccessStatusCode();
            (await client.DeleteAsync($"applications/{appId}")).EnsureSuccessStatusCode();
        }

        [Test]
        public async Task localized_language_selection_is_explicit_and_round_trips()
        {
            await using var server = WebApplication.CreateBuilder().Build();
            var requests = new ConcurrentQueue<string>();
            const string title = "La.Vida.Moderna.de.Rocko.S02E01";
            var episode = new { id = 7, seriesId = 1, seasonNumber = 2, episodeNumber = 1, title = "I Have No Son" };
            var active = 1;
            server.Run(async context =>
            {
                var path = context.Request.Path.Value;
                requests.Enqueue(context.Request.Method + " " + path);
                if (context.Request.Method == "DELETE" && path == "/api/v3/queue/8")
                {
                    System.Threading.Interlocked.Exchange(ref active, 0);
                    context.Response.StatusCode = 204;
                    return;
                }

                var rows = System.Threading.Volatile.Read(ref active) == 0 ? Array.Empty<object>() : new object[]
                {
                    new
                    {
                        id = 8, episode, episodeId = 7, seriesId = 1, seasonNumber = 2, status = "completed", trackedDownloadState = "importBlocked",
                        title, downloadClient = "client", downloadId = "example-1", size = 1200, outputPath = "/downloads/" + title
                    }
                };
                object response = path switch
                {
                    "/api/v3/system/status" => new { version = "4.0.0" },
                    "/api/v3/series" => new[]
                    {
                        new
                        {
                            id = 1, tvdbId = 75729, title = "Rocko's Modern Life", path = "/tv/show", qualityProfileId = 1, originalLanguage = new { id = 1 },
                            translations = new[] { new { title = "La Vida Moderna de Rocko", language = new { id = 3 } } }, alternateTitles = Array.Empty<object>()
                        }
                    },
                    "/api/v3/episode" => new[] { episode },
                    "/api/v3/manualimport" => new[] { new { downloadId = "example-1", path = $"/downloads/{title}/{title}.mkv.strm", size = 191 } },
                    "/api/v3/qualityprofile" => new[] { new { id = 1, name = "Balanced", formatItems = Array.Empty<object>() } },
                    "/api/v3/customformat" => Array.Empty<object>(),
                    "/api/v3/history" => new { page = 1, pageSize = 100, totalRecords = 1, records = new[] { new { id = 1, seriesId = 1, episodeId = 7, eventType = "grabbed", downloadId = "example-1", sourceTitle = title, data = new { releaseSource = "Rss" } } } },
                    "/api/v3/config/downloadclient" => new { autoRedownloadFailed = true, autoRedownloadFailedFromInteractiveSearch = false },
                    "/api/v3/rootfolder" => new[] { new { path = "/tv" } },
                    "/api/v3/queue" => new { page = 1, pageSize = 100, totalRecords = rows.Length, records = rows },
                    _ => throw new InvalidOperationException()
                };
                await context.Response.WriteAsJsonAsync(response);
            });
            server.Urls.Add("http://127.0.0.1:0");
            await server.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            var types = await client.GetFromJsonAsync<JsonArray>("jobs/types");
            const string type = "removeLocalizedReleases";
            var descriptor = types.Single(t => (string)t["id"] == type);
            descriptor["hasRootFolders"].GetValue<bool>().Should().BeFalse();
            descriptor["implementations"].AsArray().ToJsonString().Should().Be("[\"Sonarr\"]");
            descriptor["titleLanguages"].AsArray().Single(t => (int)t["id"] == 3)["name"].ToString().Should().Be("Spanish");
            var created = await client.PostAsJsonAsync("applications", new
            {
                name = "Local Sonarr", implementation = "Sonarr", configContract = "SonarrSettings",
                fields = new[] { new { name = "baseUrl", value = server.Urls.Single() }, new { name = "apiKey", value = "secret" } }
            });
            var appId = (int)(await created.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var body = new { name = "Localized", jobType = type, applicationIds = new[] { appId }, cleanupOptions = new { keepTitleLanguages = new[] { 4, 1 } } };
            foreach (var ids in new int[][] { null, [], [3, 3], [-2], [0], [1000] })
            {
                (await client.PostAsJsonAsync("jobs", body with { cleanupOptions = new { keepTitleLanguages = ids } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            }

            var legacy = await client.PostAsJsonAsync("jobs", new
            {
                body.name, body.jobType, body.applicationIds, cleanupOptions = new { titleLanguages = new[] { 3 } }
            });
            legacy.EnsureSuccessStatusCode();
            var converted = (await legacy.Content.ReadFromJsonAsync<JsonNode>())["cleanupOptions"];
            converted["titleLanguages"].Should().BeNull();
            converted["keepTitleLanguages"].AsArray().Select(v => (int)v).Should().Contain(1).And.NotContain(3);
            (await client.DeleteAsync(legacy.Headers.Location)).EnsureSuccessStatusCode();

            var response = await client.PostAsJsonAsync("jobs", body);
            response.EnsureSuccessStatusCode();
            var id = (int)(await response.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var url = $"jobs/{id}";
            var saved = await client.GetFromJsonAsync<JsonNode>(url);
            saved["cleanupOptions"]["keepTitleLanguages"].ToJsonString().Should().Be("[1,4]");
            ((bool)saved["cleanupOptions"]["confirmEnabled"]).Should().BeFalse();
            saved["cleanupOptions"]["blocklistMethod"].ToString().Should().Be("doNotBlocklist");
            (await client.PutAsJsonAsync(url, body with { jobType = "removeWrongSeriesDownloads" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

            var audio = new { body.name, body.jobType, body.applicationIds, cleanupOptions = new { matchMethod = "audioOnly", keepAudioLanguages = new[] { 8, 1 }, confirmEnabled = true } };
            (await client.PutAsJsonAsync(url, audio)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await client.PostAsJsonAsync("jobs", audio)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var only = new
            {
                body.name, body.jobType, body.applicationIds, intervalMinutes = 30,
                cleanupOptions = new { matchMethod = "audioOnly", keepAudioLanguages = new[] { 1 }, confirmEnabled = true, blocklistMethod = "blocklistAndSearch" }
            };
            (await client.PostAsJsonAsync("jobs", only)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var root = await client.PostAsJsonAsync("rootfolder", new { path = GetTempDirectory("downloads") });
            root.EnsureSuccessStatusCode();
            foreach (var ids in new int[][] { [], [1, 1], [0], [1000] })
            {
                (await client.PutAsJsonAsync(url, audio with { cleanupOptions = audio.cleanupOptions with { keepAudioLanguages = ids } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            }

            (await client.PutAsJsonAsync(url, audio)).EnsureSuccessStatusCode();
            (await client.GetFromJsonAsync<JsonNode>(url))["cleanupOptions"]["keepAudioLanguages"].ToJsonString().Should().Be("[1,8]");
            async Task<bool> Confirmed() => (bool)(await client.GetFromJsonAsync<JsonNode>(url))["cleanupOptions"]["confirmEnabled"];
            (await Confirmed()).Should().BeFalse();
            (await client.PutAsJsonAsync(url, audio)).EnsureSuccessStatusCode();
            (await client.PutAsJsonAsync(url, audio with { cleanupOptions = audio.cleanupOptions with { keepAudioLanguages = [1, 8] } })).EnsureSuccessStatusCode();
            (await Confirmed()).Should().BeTrue();
            (await client.PutAsJsonAsync(url, audio with { cleanupOptions = audio.cleanupOptions with { keepAudioLanguages = [1] } })).EnsureSuccessStatusCode();
            (await Confirmed()).Should().BeFalse();
            (await client.PutAsJsonAsync(url, audio)).EnsureSuccessStatusCode();
            (await client.PutAsJsonAsync(url, audio)).EnsureSuccessStatusCode();
            foreach (var options in new object[]
            {
                new { keepAudioLanguages = new[] { 1 } },
                new { titleLanguages = new[] { 3 }, keepTitleLanguages = new[] { 1 } },
                new { matchMethod = "audioOnly", keepTitleLanguages = new[] { 1 }, keepAudioLanguages = new[] { 1 } },
                new { matchMethod = "titleAndAudio", keepTitleLanguages = new[] { 1 }, keepAudioLanguages = new[] { 8 } },
                new { keepTitleLanguages = new[] { 1 }, keepAudioLanguages = new[] { 8 } },
                new { titleLanguages = new[] { 3 }, keepAudioLanguages = new[] { 8 } },
                new { matchMethod = "audioOnly", keepAudioLanguages = new[] { 0 } },
                new { matchMethod = "unknown", keepTitleLanguages = new[] { 1 } }
            })
            {
                (await client.PutAsJsonAsync(url, new { body.name, body.jobType, body.applicationIds, cleanupOptions = options })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            }

            (await client.PutAsJsonAsync(url, only)).StatusCode.Should().Be(HttpStatusCode.Accepted);
            var updated = await client.GetFromJsonAsync<JsonNode>(url);
            updated["cleanupOptions"]["matchMethod"].ToString().Should().Be("audioOnly");
            updated["cleanupOptions"]["keepTitleLanguages"].Should().BeNull();
            updated["cleanupOptions"]["keepAudioLanguages"].ToJsonString().Should().Be("[1]");
            ((int)updated["intervalMinutes"]).Should().Be(30);
            (await Confirmed()).Should().BeFalse();
            (await client.PutAsJsonAsync(url, only)).EnsureSuccessStatusCode();
            (await Confirmed()).Should().BeTrue();
            (await client.PutAsJsonAsync(url, audio)).EnsureSuccessStatusCode();
            (await Confirmed()).Should().BeFalse();
            (await client.PutAsJsonAsync(url, audio)).EnsureSuccessStatusCode();
            (await client.DeleteAsync(root.Headers.Location)).EnsureSuccessStatusCode();
            (await Confirmed()).Should().BeFalse();
            (await client.PutAsJsonAsync(url, audio)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var disabled = audio with { cleanupOptions = audio.cleanupOptions with { confirmEnabled = false } };
            (await client.PutAsJsonAsync(url, disabled)).EnsureSuccessStatusCode();
            (await client.PutAsJsonAsync(url, disabled with { name = "Changed" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await client.PostAsync(url + "/run", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await client.PutAsJsonAsync(url, body)).EnsureSuccessStatusCode();
            requests.Should().Equal("GET /api/v3/system/status");
            (await client.PostAsync(url + "/run", null)).EnsureSuccessStatusCode();
            var preview = await WaitForResult(client, url);
            preview["state"].ToString().Should().Be("succeeded");
            ((int)preview["latestAttempt"]["cleanup"]["eligible"]).Should().Be(1);
            preview["latestAttempt"]["cleanup"]["keepTitleLanguageNames"][0].ToString().Should().Be("English");
            var enabled = new
            {
                body.name, body.jobType, body.applicationIds, intervalMinutes = 1,
                cleanupOptions = new { keepTitleLanguages = new[] { 1 }, confirmEnabled = true, removalMethod = "ignore", blocklistMethod = "blocklistAndSearch" }
            };
            (await client.PutAsJsonAsync(url, enabled)).EnsureSuccessStatusCode();
            (await Confirmed()).Should().BeFalse();
            (await client.PutAsJsonAsync(url, enabled)).EnsureSuccessStatusCode();
            (await Confirmed()).Should().BeTrue();
            requests.Should().OnlyContain(r => r.StartsWith("GET "));
            (await client.PostAsync(url + "/run", null)).EnsureSuccessStatusCode();
            var manual = await WaitForResult(client, url);
            ((int)manual["latestAttempt"]["cleanup"]["cleared"]).Should().Be(1);
            System.Threading.Interlocked.Exchange(ref active, 1);
            WaitForCompletion(() => requests.Count(r => r == "DELETE /api/v3/queue/8") == 2, 95000);
            var scheduled = await WaitForResult(client, url);
            scheduled["latestAttempt"]["trigger"].ToString().Should().Be("scheduled");
            scheduled["latestAttempt"]["cleanup"]["items"][0]["localized"]["replacement"].ToString().Should().Be("requested");
            var page = await client.GetFromJsonAsync<JsonNode>($"jobs/history?jobId={id}");
            var records = page["records"].AsArray();
            records.Should().HaveCount(3);
            records.Should().OnlyContain(r => r["cleanup"] == null);
            (await client.DeleteAsync(url)).EnsureSuccessStatusCode();
            var original = await client.GetFromJsonAsync<JsonNode>($"jobs/history/{records.Last()["id"]}");
            original["cleanup"]["items"][0]["reason"].ToString().Should().Be("preview");
            original.ToString().Should().NotContain("/downloads/").And.NotContain("secret");
            (await client.DeleteAsync($"applications/{appId}")).EnsureSuccessStatusCode();
        }

        [Test]
        public async Task cleanup_keeps_unidentified_items_and_records_both_triggers()
        {
            await using var server = WebApplication.CreateBuilder().Build();
            var requests = new ConcurrentQueue<string>();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            server.Run(async context =>
            {
                var request = context.Request;
                requests.Enqueue(request.Method + " " + request.Path);
                if (request.Path == "/api/v3/system/status")
                {
                    await context.Response.WriteAsJsonAsync(new { version = "9.0.0" });
                    return;
                }

                await release.Task.WaitAsync(TimeSpan.FromSeconds(10));
                var row = new { id = 2, title = "/private/test-secret", status = "completed", trackedDownloadState = "importBlocked", downloadId = "ambiguous" };
                await context.Response.WriteAsJsonAsync(new { page = 1, pageSize = 100, totalRecords = 1, records = new[] { row } });
            });
            server.Urls.Add("http://127.0.0.1:0");
            await server.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            var created = await client.PostAsJsonAsync("applications", new
            {
                name = "Cleanup Sonarr",
                implementation = "Sonarr",
                configContract = "SonarrSettings",
                fields = new[] { new { name = "baseUrl", value = server.Urls.Single() }, new { name = "apiKey", value = "test-secret" } }
            });
            var appId = (int)(await created.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var body = new { name = "Wrong series", jobType = "removeWrongSeriesDownloads", applicationIds = new[] { appId }, intervalMinutes = 1 };
            (await client.PostAsJsonAsync("jobs", body with { applicationIds = new[] { appId, appId } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            var job = await client.PostAsJsonAsync("jobs", body);
            job.EnsureSuccessStatusCode();
            var id = (int)(await job.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var path = $"jobs/{id}";
            var original = await client.GetFromJsonAsync<JsonNode>(path);
            ((bool)original["cleanupOptions"]["confirmEnabled"]).Should().BeFalse();
            var options = new { removalMethod = "changeCategory", blocklistMethod = "blocklistAndSearch", confirmEnabled = true };
            var edit = new { body.name, body.jobType, body.applicationIds, body.intervalMinutes, cleanupOptions = options };
            (await client.PutAsJsonAsync(path, edit with { cleanupOptions = options with { removalMethod = "typo" } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await client.PutAsJsonAsync(path, edit)).EnsureSuccessStatusCode();
            requests.Should().Equal("GET /api/v3/system/status");
            try
            {
                (await client.PostAsync(path + "/run", null)).StatusCode.Should().Be(HttpStatusCode.Accepted);
                (await client.PostAsync(path + "/run", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
            }
            finally
            {
                release.TrySetResult();
            }

            var result = await WaitForResult(client, path);
            ((int)result["latestAttempt"]["cleanup"]["kept"]).Should().Be(1);
            WaitForCompletion(() => requests.Count >= 3, 95000);
            (await WaitForResult(client, path))["state"].ToString().Should().Be("succeeded");
            var page = await client.GetFromJsonAsync<JsonNode>($"jobs/history?jobId={id}");
            var rows = page["records"].AsArray();
            rows.Select(r => (string)r["trigger"]).Should().Equal("scheduled", "manual");
            foreach (var row in rows)
            {
                row["cleanup"].Should().BeNull();
                var detail = await client.GetFromJsonAsync<JsonNode>($"jobs/history/{row["id"]}");
                detail.ToString().Should().NotContain("/private").And.NotContain("test-secret");
                detail["cleanup"]["items"][0]["outcome"].ToString().Should().Be("kept");
                var recorded = detail["cleanup"]["options"];
                ((bool)recorded["confirmEnabled"]).Should().BeTrue();
                ((string)recorded["removalMethod"]).Should().Be("changeCategory");
                ((string)recorded["blocklistMethod"]).Should().Be("blocklistAndSearch");
            }

            requests.Should().Equal("GET /api/v3/system/status", "GET /api/v3/queue", "GET /api/v3/queue");
            (await client.DeleteAsync(path)).EnsureSuccessStatusCode();
            (await client.DeleteAsync($"applications/{appId}")).EnsureSuccessStatusCode();
        }

        [Test]
        public async Task verifier_key_cannot_move_with_masked_edits()
        {
            await using var server = WebApplication.CreateBuilder().Build();
            server.Run(c => c.Response.WriteAsJsonAsync(new { version = "9.0.0" }));
            server.Urls.Add("http://127.0.0.1:0");
            await server.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            var created = await client.PostAsJsonAsync("applications", new
            {
                name = "Verifier",
                implementation = "Sonarr",
                configContract = "SonarrSettings",
                fields = new[]
                {
                    new { name = "baseUrl", value = server.Urls.Single() },
                    new { name = "apiKey", value = "test-secret" },
                    new { name = "nzbDavClientName", value = "dav" },
                    new { name = "nzbDavBaseUrl", value = "https://dav" },
                    new { name = "nzbDavApiKey", value = "private-key" }
                }
            });
            created.EnsureSuccessStatusCode();
            var saved = await created.Content.ReadFromJsonAsync<JsonObject>();
            var path = $"applications/{saved["id"]}";
            var fields = saved["fields"].AsArray();
            var verifier = fields.Where(f => ((string)f["name"]).StartsWith("nzbDav", StringComparison.Ordinal)).ToArray();
            verifier.Should().HaveCount(3);
            saved.ToString().Should().NotContain("private-key");
            (await client.PutAsJsonAsync(path, saved)).EnsureSuccessStatusCode();
            verifier[1]["value"] = "https://changed";
            (await client.PutAsJsonAsync(path + "?forceSave=true", saved)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            saved["configContract"] = "sonarrsettings";
            (await client.PutAsJsonAsync(path + "?forceSave=true", saved)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            saved["configContract"] = "SonarrSettings";
            fields.Remove(verifier[2]);
            (await client.PutAsJsonAsync(path, saved)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            fields.Remove(verifier[0]);
            fields.Remove(verifier[1]);
            (await client.PutAsJsonAsync(path, saved)).EnsureSuccessStatusCode();
            (await client.GetStringAsync(path)).Should().Contain("https://dav");
            foreach (var field in verifier)
            {
                field["value"] = "";
                fields.Add(field);
            }

            (await client.PutAsJsonAsync(path, saved)).EnsureSuccessStatusCode();
            (await client.GetStringAsync(path)).Should().NotContain("https://dav");
            (await client.DeleteAsync(path)).EnsureSuccessStatusCode();
        }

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
                    "/api/v3/queue" => """{"page":1,"pageSize":100,"totalRecords":1,"records":[{"id":42,"title":"Example","downloadId":"abc","outputPath":"/private/Example","status":"completed","trackedDownloadState":"importPending"}]}""",
                    "/api/v3/filesystem/mediafiles" => """[{"path":"/private/Example/0123456789abcdef0123456789abcdef.mkv.strm"}]""",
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
            requests.Last().Should().Be("GET /api/v3/filesystem/mediafiles?path=%2Fprivate");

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
                    records = new[] { new { id = 1, title = provider, downloadId = "same", outputPath = "/private/Show", status = "completed", trackedDownloadState = "importBlocked" } }
                });
            });
            app.MapGet("/{provider}/api/v3/filesystem/mediafiles", () => Results.Ok(new[] { new { path = "/private/Show/0123456789abcdef0123456789abcdef.mkv" } }));
            await app.StartAsync();

            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            var types = await client.GetFromJsonAsync<JsonArray>("jobs/types");
            var type = types.Single(t => (string)t["id"] == "hashedFilenames");
            type["nameKey"].ToString().Should().Be("JobQueueRemoveDownloadsWithHashFilenames");
            type["descriptionKey"].ToString().Should().Be("JobQueueRemoveDownloadsWithHashFilenamesHelp");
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

        internal static async Task<JsonNode> WaitForResult(HttpClient client, string path)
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
