using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using NUnit.Framework;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.RootFolders;
using Runarr.Api.V1.RootFolders;

namespace NzbDrone.Integration.Test.ApiTests
{
    public class RootFolderFixtureResourceTests
    {
        [TestCase(null)]
        [TestCase(0L)]
        [TestCase(1099511627776L)]
        public void distinguish_missing_space_from_zero(long? bytes)
        {
            var status = new FolderStatus(new RootFolder { Id = 42, Path = "/tv" }, true, bytes);
            var result = JsonNode.Parse(STJson.ToJson(RootFolderResource.From(status))).AsObject();
            result.ContainsKey("freeSpace").Should().Be(bytes.HasValue);
            (result["freeSpace"]?.GetValue<long>()).Should().Be(bytes);
        }
    }

    public class RootFolderFixture : IntegrationTest
    {
        [Test]
        public async Task mappings_are_scoped_to_the_application_and_survive_restart()
        {
            await using var server = WebApplication.CreateBuilder().Build();
            server.MapGet("/api/v3/system/status", () => new { version = "4.0.0" });
            server.Urls.Add("http://127.0.0.1:0");
            await server.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            const string url = "remotepathmapping";
            (await client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            var app = await client.PostAsJsonAsync("applications", new
            {
                name = "Sonarr", implementation = "Sonarr", configContract = "SonarrSettings",
                fields = new[] { new { name = "baseUrl", value = server.Urls.Single() }, new { name = "apiKey", value = "secret" } }
            });
            app.EnsureSuccessStatusCode();
            var appId = (int)(await app.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var path = GetTempDirectory("mapped");
            var root = await client.PostAsJsonAsync("rootfolder", new { path });
            var rootId = (int)(await root.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var request = new RemotePathMappingRequest(appId, "/downloads/", rootId);
            var invalid = new[]
            {
                request with { ApplicationId = -1 }, request with { RootFolderId = 0 },
                request with { RemotePath = "relative" }, request with { RemotePath = "/downloads/../tv" }
            };
            foreach (var bad in invalid)
            {
                (await client.PostAsJsonAsync(url, bad)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            }

            var response = await client.PostAsJsonAsync(url, request);
            response.StatusCode.Should().Be(HttpStatusCode.Created);
            var location = response.Headers.Location;
            var saved = await client.GetFromJsonAsync<RemotePathMapping>(location);
            saved.RemotePath.Should().Be("/downloads");
            saved.LocalPath.Should().Be(path);
            (await client.PostAsJsonAsync(url, request with { RemotePath = "/downloads" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await client.DeleteAsync(root.Headers.Location)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await client.PutAsJsonAsync(location, request with { RemotePath = "/completed" })).EnsureSuccessStatusCode();
            _runner.Restart();
            (await client.GetFromJsonAsync<RemotePathMapping[]>(url)).Single().Should().Be(saved with { RemotePath = "/completed" });
            (await client.DeleteAsync(location)).EnsureSuccessStatusCode();
            (await client.GetAsync(location)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.DeleteAsync(location)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await client.PostAsJsonAsync(url, request)).EnsureSuccessStatusCode();
            (await client.DeleteAsync($"applications/{appId}")).EnsureSuccessStatusCode();
            (await client.GetFromJsonAsync<RemotePathMapping[]>(url)).Should().BeEmpty();
            (await client.DeleteAsync(root.Headers.Location)).EnsureSuccessStatusCode();
        }

        [Test]
        public async Task last_root_disarms_audio_even_after_restore_and_restart()
        {
            await using var server = WebApplication.CreateBuilder().Build();
            server.MapGet("/api/v3/system/status", () => new { version = "4.0.0" });
            server.Urls.Add("http://127.0.0.1:0");
            await server.StartAsync();
            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            var app = await client.PostAsJsonAsync("applications", new
            {
                name = "Sonarr", implementation = "Sonarr", configContract = "SonarrSettings",
                fields = new[] { new { name = "baseUrl", value = server.Urls.Single() }, new { name = "apiKey", value = "secret" } }
            });
            var appId = (int)(await app.Content.ReadFromJsonAsync<JsonNode>())["id"];
            var path = GetTempDirectory("downloads");
            var root = await client.PostAsJsonAsync("rootfolder", new { path });
            var job = await client.PostAsJsonAsync("jobs", new
            {
                name = "Audio", jobType = "removeLocalizedReleases", applicationIds = new[] { appId }, intervalMinutes = 60,
                cleanupOptions = new { matchMethod = "audioOnly", keepAudioLanguages = new[] { 1 }, confirmEnabled = true }
            });
            job.EnsureSuccessStatusCode();
            var url = job.Headers.Location;
            Directory.Move(path, path + "-offline");
            ((bool)(await client.GetFromJsonAsync<JsonNode>(root.Headers.Location))["accessible"]).Should().BeFalse();
            ((bool)(await client.GetFromJsonAsync<JsonNode>(url))["cleanupOptions"]["confirmEnabled"]).Should().BeTrue();
            Directory.Move(path + "-offline", path);
            (await client.DeleteAsync(root.Headers.Location)).EnsureSuccessStatusCode();
            var added = await client.PostAsJsonAsync("rootfolder", new { path });
            added.EnsureSuccessStatusCode();
            _runner.Restart();
            var restored = await client.GetFromJsonAsync<JsonNode>(url);
            ((bool)restored["cleanupOptions"]["confirmEnabled"]).Should().BeFalse();
            ((int)restored["intervalMinutes"]).Should().Be(60);
            (await client.DeleteAsync(url)).EnsureSuccessStatusCode();
            (await client.DeleteAsync(added.Headers.Location)).EnsureSuccessStatusCode();
            (await client.DeleteAsync($"applications/{appId}")).EnsureSuccessStatusCode();
        }

        [Test]
        public async Task local_roots()
        {
            using var client = new HttpClient { BaseAddress = new Uri(RootUrl + "api/v1/") };
            const string url = "rootfolder";
            var tv = GetTempDirectory("TV");
            var movies = GetTempDirectory("Movies");
            var file = Path.Combine(tv, "sample.txt");
            File.WriteAllText(file, "keep");

            (await client.GetAsync(url)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await client.GetAsync(url + "/1")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await client.PostAsJsonAsync(url, new { path = tv })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            (await client.DeleteAsync(url + "/1")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
            client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
            (await client.GetFromJsonAsync<JsonArray>(url)).Count.Should().Be(0);
            (await client.GetAsync(url + "/1")).StatusCode.Should().Be(HttpStatusCode.NotFound);

            var create = await client.PostAsJsonAsync(url, new { path = tv, id = 345, pathKey = movies, accessible = false });
            create.StatusCode.Should().Be(HttpStatusCode.Created);
            var row = await create.Content.ReadFromJsonAsync<JsonObject>();
            var id = row["id"].GetValue<int>();
            id.Should().BePositive().And.NotBe(345);
            row.ContainsKey("pathKey").Should().BeFalse();
            row["accessible"].GetValue<bool>().Should().BeTrue();
            create.Headers.Location.AbsolutePath.Should().EndWith("/rootfolder/" + id);
            var detail = await client.GetFromJsonAsync<JsonObject>(create.Headers.Location);
            detail["path"].GetValue<string>().Should().Be(tv);

            foreach (var path in new[] { "", "relative", file, Path.Combine(tv, "missing"), tv + Path.DirectorySeparatorChar })
            {
                var invalid = await client.PostAsJsonAsync(url, new { path });
                invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
                (await invalid.Content.ReadFromJsonAsync<JsonArray>())[0]["errorMessage"].GetValue<string>().Should().NotBeEmpty();
            }

            var both = await Task.WhenAll(
                client.PostAsJsonAsync(url, new { path = movies }),
                client.PostAsJsonAsync(url, new { path = movies + Path.DirectorySeparatorChar }));
            both.Select(r => r.StatusCode).Should().BeEquivalentTo(new[] { HttpStatusCode.Created, HttpStatusCode.BadRequest });
            var list = await client.GetFromJsonAsync<JsonArray>(url);
            list.Select(r => r["path"].GetValue<string>()).Should().Equal(movies, tv);
            row["freeSpace"].GetValue<long>().Should().BeGreaterOrEqualTo(0);
            detail["freeSpace"].GetValue<long>().Should().BeGreaterOrEqualTo(0);
            var offline = tv + "-offline";
            Directory.Move(tv, offline);
            var mixed = await client.GetFromJsonAsync<JsonArray>(url);
            mixed[0]["accessible"].GetValue<bool>().Should().BeTrue();
            mixed[1]["accessible"].GetValue<bool>().Should().BeFalse();
            mixed[1].AsObject().ContainsKey("freeSpace").Should().BeFalse();
            Directory.Move(offline, tv);
            var restored = await client.GetFromJsonAsync<JsonObject>(create.Headers.Location);
            restored["id"].GetValue<int>().Should().Be(id);
            restored["accessible"].GetValue<bool>().Should().BeTrue();
            var removed = await client.DeleteAsync(create.Headers.Location);
            removed.StatusCode.Should().Be(HttpStatusCode.OK);
            (await removed.Content.ReadAsStringAsync()).Should().BeEmpty();
            (await client.DeleteAsync(create.Headers.Location)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            File.ReadAllText(file).Should().Be("keep");

            Directory.Delete(movies);
            var remaining = await client.GetFromJsonAsync<JsonArray>(url);
            remaining.Single()["path"].GetValue<string>().Should().Be(movies);
            var movieId = remaining.Single()["id"].GetValue<int>();
            (await client.DeleteAsync($"{url}/{movieId}")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await client.GetFromJsonAsync<JsonArray>(url)).Count.Should().Be(0);
            Directory.Exists(movies).Should().BeFalse();
        }
    }
}
