using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Common.Serializer;
using NzbDrone.Core.Applications;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Http;
using NzbDrone.Core.Jobs;
using NzbDrone.Core.RootFolders;

namespace NzbDrone.Core.Test.JobTests
{
    public partial class LocalizedRunnerFixture
    {
        protected override IAppJobHandler BuildHandler(Scenario scenario)
        {
            var client = new Mock<IHttpClient>(MockBehavior.Strict);
            client.Setup(c => c.ExecuteAsync(It.IsAny<HttpRequest>())).ReturnsAsync((HttpRequest r) => scenario.Respond(r));
            return new RemoveLocalizedReleases(client.Object, Mocker.Resolve<PendingCleanupRepository>(), Mocker.Resolve<HttpProxySettingsProvider>());
        }

        private static void WriteTracks(string path, params string[] titles)
        {
            var info = new ProcessStartInfo("ffmpeg")
            {
                UseShellExecute = false,
                ArgumentList = { "-v", "error", "-y", "-f", "lavfi", "-i", "anullsrc=r=8000:cl=mono", "-t", "0.1", "-c:a", "pcm_s16le" }
            };
            for (var index = 0; index < titles.Length; index++)
            {
                foreach (var arg in new[] { "-map", "0:a", $"-disposition:a:{index}", index == 0 ? "default" : "0", $"-metadata:s:a:{index}", titles[index] == "spa" ? "language=spa" : "title=" + titles[index] })
                {
                    info.ArgumentList.Add(arg);
                }
            }

            info.ArgumentList.Add(path);
            using var process = Process.Start(info);
            process.WaitForExit(5000).Should().BeTrue();
            process.ExitCode.Should().Be(0);
        }

        [TestCase("nzbdav", "localizedRemoved", 2)]
        [TestCase("proxy", "localizedRemoved", 2)]
        [TestCase("bypass", "localizedRemoved", 2)]
        [TestCase("proxyRedirect", "audioUnknown", 1)]
        [TestCase("proxyUnavailable", "audioUnknown", 0)]
        [TestCase("override", "preview", 2)]
        [TestCase("secondary", "wantedAudio", 1)]
        [TestCase("changed", "changed", 2)]
        [TestCase("redirect", "audioUnknown", 1)]
        [TestCase("unbound", "audioUnknown", 0)]
        [TestCase("oversized", "audioUnknown", 0)]
        public async Task probe_streams_without_exposing_the_pointer(string scenario, string reason, int requests)
        {
            using var socket = new TcpListener(IPAddress.Loopback, 0);
            socket.Start();
            var proxied = scenario is "proxy" or "proxyRedirect";
            if (proxied || scenario is "bypass" or "proxyUnavailable")
            {
                var config = Mocker.GetMock<IConfigService>();
                config.SetupGet(c => c.ProxyEnabled).Returns(true);
                config.SetupGet(c => c.ProxyHostname).Returns("127.0.0.1");
                config.SetupGet(c => c.ProxyPort).Returns(proxied ? ((IPEndPoint)socket.LocalEndpoint).Port : 1);
                config.SetupGet(c => c.ProxyUsername).Returns("user");
                config.SetupGet(c => c.ProxyPassword).Returns("p@ss");
                config.SetupGet(c => c.ProxyBypassLocalAddresses).Returns(scenario == "bypass");
            }

            var origin = proxied ? "http://stream.invalid" : $"http://{socket.LocalEndpoint}";
            var server = origin + "/dl";
            var s = new LocalizedScenario
            {
                Options = new CleanupOptions("ignore", "doNotBlocklist", scenario != "override", MatchMethod: "audioOnly", KeepAudioLanguages: [1])
            };
            s.Settings.NzbDavBaseUrl = server;
            if (scenario is "unbound" or "override")
            {
                s.Settings.NzbDavClientName = "another";
            }

            if (scenario == "override")
            {
                s.Settings.StrmBaseUrl = server + "/media";
            }

            var root = Directory.CreateTempSubdirectory();
            try
            {
                Mocker.Resolve<RootFolderRepository>().TryAdd(root.FullName, root.FullName);
                var folder = root.CreateSubdirectory("The.Clockwork.Badger.S02E01");
                s.History[0] = s.Rows[0] = s.Rows[0] with { Title = folder.Name, OutputPath = folder.FullName };
                var path = Path.Combine(folder.FullName, "episode.mkv.STRM");
                var prefix = scenario == "override" ? "media" : "view";
                var target = $"/dl/{prefix}/.ids/a/b?downloadKey=private&extension=mkv";
                var pointer = origin + target;
                File.WriteAllText(path, "\uFEFF" + pointer + "\r\n" + (scenario == "oversized" ? new string(' ', 8192) : ""));
                s.Candidates = [s.Candidate(path)];
                var media = Path.Combine(root.FullName, "episode.mkv");
                WriteTracks(media, "spa", scenario == "secondary" ? "English" : "Spanish");
                var body = File.ReadAllBytes(media);
                var reads = 0;
                s.Before = request =>
                {
                    if (scenario == "changed" && request.Url.FullUri.Contains("/manualimport") && ++reads == 2)
                    {
                        File.WriteAllText(path, "\uFEFF" + pointer.Replace("/a/b", "/a/c") + "\r\n");
                    }
                };

                async Task Serve()
                {
                    for (var i = 0; i < requests; i++)
                    {
                        using var client = await socket.AcceptTcpClientAsync();
                        using var stream = client.GetStream();
                        using var reader = new StreamReader(stream);
                        var expected = scenario == "changed" && i == 1 ? target.Replace("/a/b", "/a/c") : target;
                        (await reader.ReadLineAsync()).Should().Be($"GET {(proxied ? pointer : expected)} HTTP/1.1");
                        var authenticated = false;
                        while (await reader.ReadLineAsync() is { Length: > 0 } header)
                        {
                            if (header == "Proxy-Authorization: Basic dXNlcjpwQHNz")
                            {
                                authenticated = true;
                            }
                            else
                            {
                                header.Should().NotContain("secret").And.NotContain("Authorization");
                            }
                        }

                        authenticated.Should().Be(proxied);
                        var status = scenario is "redirect" or "proxyRedirect" ? $"302 Found\r\nLocation: {server}/other" : "200 OK";
                        await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nConnection: close\r\nContent-Length: {body.Length}\r\n\r\n"));
                        await stream.WriteAsync(body);
                    }
                }

                var served = Serve();
                RunJob(s).Should().Be(JobState.Succeeded);
                await served.WaitAsync(TimeSpan.FromSeconds(2));
                socket.Pending().Should().BeFalse();
                s.Report.Items.Single().Reason.Should().Be(reason);
                s.Writes.Should().Be(reason == "localizedRemoved" ? 1 : 0);
                STJson.ToJson(s.Report).Should().NotContain("private").And.NotContain("downloadKey").And.NotContain(server);
            }
            finally
            {
                root.Delete(true);
            }
        }

        [TestCase("mapped", "localizedRemoved")]
        [TestCase("preferred", "wantedAudio")]
        [TestCase("changed", "changed")]
        [TestCase("unmatched", "audioPathUnavailable")]
        [TestCase("missing", "audioPathUnavailable")]
        public void probe_only_the_mapped_download(string scenario, string reason)
        {
            var s = new LocalizedScenario
            {
                Options = new CleanupOptions("ignore", "doNotBlocklist", true, KeepAudioLanguages: [1], MatchMethod: "audioOnly")
            };
            var roots = Mocker.Resolve<RootFolderRepository>();
            var apps = Mocker.Resolve<ApplicationRepository>();
            var root = Directory.CreateTempSubdirectory();
            try
            {
                var remote = root.CreateSubdirectory("downloads");
                var local = root.CreateSubdirectory("mapped");
                var directId = roots.TryAdd(remote.FullName, remote.FullName).Value;
                var localId = roots.TryAdd(local.FullName, local.FullName).Value;
                var app = apps.Insert(new ApplicationDefinition { Name = "TV", Implementation = "Sonarr", Settings = s.Settings });
                var other = apps.Insert(new ApplicationDefinition { Name = "Anime", Implementation = "Sonarr", Settings = s.Settings });
                app.Id.Should().Be(1);
                roots.SaveMapping(null, other.Id, remote.FullName, directId);
                var mapping = roots.SaveMapping(null, app.Id, scenario == "unmatched" ? remote.FullName + "-other" : remote.FullName, localId);
                var folder = remote.CreateSubdirectory(s.Rows[0].Title);
                s.History[0] = s.Rows[0] = s.Rows[0] with { OutputPath = folder.FullName };
                var path = Path.Combine(folder.FullName, "part.mkv");
                WriteTracks(path, scenario == "mapped" ? "English" : "Spanish");
                if (scenario != "missing")
                {
                    WriteTracks(Path.Combine(local.CreateSubdirectory(folder.Name).FullName, "part.mkv"), scenario == "preferred" ? "English" : "Spanish");
                }

                s.Candidates = [s.Candidate(path)];
                if (scenario == "changed")
                {
                    var reads = 0;
                    s.Before = request =>
                    {
                        if (request.Url.FullUri.Contains("/manualimport") && ++reads == 2)
                        {
                            roots.SaveMapping(mapping.Id, app.Id, remote.FullName, directId);
                        }
                    };
                }

                RunJob(s).Should().Be(JobState.Succeeded);
                s.Report.Items.Single().Reason.Should().Be(reason);
                s.Writes.Should().Be(scenario == "mapped" ? 1 : 0);
                STJson.ToJson(s.Report).Should().NotContain(root.FullName);
            }
            finally
            {
                root.Delete(true);
            }
        }

        [TestCase("manual", "localizedRemoved")]
        [TestCase("scheduled", "localizedRemoved")]
        [TestCase("pending", "localizedRemoved")]
        [TestCase("preview", "preview")]
        [TestCase("secondary", "wantedAudio")]
        [TestCase("primary", "wantedAudio")]
        [TestCase("profile", "protectedLanguage")]
        [TestCase("unbound", "incompleteOwnership")]
        [TestCase("changed", "changed")]
        [TestCase("unknown", "audioUnknown")]
        public void audio_only_needs_verified_ownership_but_no_translation_or_episode_marker(string scenario, string reason)
        {
            var s = new LocalizedScenario
            {
                Fault = "missingCatalog", Score = 1, Rules = [LocalizedPreferenceFixture.Rule(8)],
                Options = new CleanupOptions("ignore", "blocklistAndSearch", scenario != "preview", KeepAudioLanguages: [1], MatchMethod: "audioOnly")
            };
            var root = Directory.CreateTempSubdirectory();
            try
            {
                Mocker.Resolve<RootFolderRepository>().TryAdd(root.FullName, root.FullName);
                const string title = "Rockos.Modern.Life";
                var folder = root.CreateSubdirectory(title);
                var row = s.Rows[0] with { Title = title, OutputPath = folder.FullName };
                s.History[0] = s.Rows[0] = row;
                var path = Path.Combine(folder.FullName, "part.mkv");
                WriteTracks(path, scenario == "primary" ? "English" : "Spanish", scenario switch { "secondary" => "English", "profile" => "Japanese", "unknown" => "Unidentified", _ => "Spanish" });
                s.Candidates = [s.Candidate(path)];
                var reads = 0;
                s.Before = request =>
                {
                    if (request.Url.FullUri.Contains("/manualimport") && ++reads == (scenario == "changed" ? 2 : 1) && scenario is "unbound" or "changed")
                    {
                        s.Candidates = [new { path, size = 100, row.DownloadId }];
                    }
                };

                RunJob(s, scheduled: scenario == "scheduled").Should().Be(JobState.Succeeded);
                var item = s.Report.Items.Single();
                item.Reason.Should().Be(reason);
                var report = STJson.ToJson(s.Report);
                report.Should().NotContain(root.FullName).And.NotContain("secret").And.NotContain("Unidentified")
                    .And.NotContain("\"translation\"").And.NotContain("\"languageId\"").And.NotContain("\"matched\"");
                s.Report.Matched.Should().BeNull();
                s.Report.Eligible.Should().Be(reason is "localizedRemoved" or "preview" ? 1 : 0);
                item.Localized.Translation.Should().BeNull();
                item.Localized.LanguageId.Should().BeNull();
                s.Writes.Should().Be(reason == "localizedRemoved" ? 1 : 0);
                s.Requests.Should().OnlyContain(r => r.Method == HttpMethod.Get || r.Method == HttpMethod.Delete);
                if (s.Writes == 1)
                {
                    var action = s.Requests.Single(r => r.Method == HttpMethod.Delete);
                    action.Url.FullUri.Should().Contain("removeFromClient=false").And.Contain("blocklist=true").And.Contain("skipRedownload=false");
                }

                if (scenario == "pending")
                {
                    var pending = Mocker.Resolve<PendingCleanupRepository>();
                    pending.Acquire(PendingCleanup.Create(s.Settings, row.DownloadClient, row.DownloadId, 1, 1, "ignore")).Should().BeTrue();
                    s.Rows.Add(row);
                    RunJob(s, scheduled: true).Should().Be(JobState.Partial);
                    s.Report.Items.Single().Reason.Should().Be("pending");
                    s.Writes.Should().Be(1);
                }
            }
            finally
            {
                root.Delete(true);
            }
        }

        [TestCase("English", "wantedAudio")]
        [TestCase("Japanese", "protectedLanguage")]
        [TestCase("redistribute", "changed")]
        [TestCase("profile", "changed")]
        public void every_file_and_profile_is_checked_as_a_unit(string fault, string reason)
        {
            var s = new LocalizedScenario { Score = 1, Rules = [LocalizedPreferenceFixture.Rule(8)] };
            s.Options = s.Options with { MatchMethod = "audioOnly", KeepTitleLanguages = null, ConfirmEnabled = true, KeepAudioLanguages = [1] };
            var root = Directory.CreateTempSubdirectory();
            try
            {
                Mocker.Resolve<RootFolderRepository>().TryAdd(root.FullName, root.FullName);
                const string title = "La.Vida.Moderna.de.Rocko.S02";
                var folder = root.CreateSubdirectory(title);
                var row = s.Rows[0] with { Title = title, OutputPath = folder.FullName };
                s.History[0] = s.Rows[0] = row;
                s.Episodes.Add(row.Episode with { Id = 2, EpisodeNumber = 2 });
                s.Rows.Add(row with { Id = 2, EpisodeId = 2, Episode = s.Episodes.Last() });
                var a = Path.Combine(folder.FullName, title + "E01.mkv");
                var b = Path.Combine(folder.FullName, title + "E02.mkv");
                WriteTracks(a, "Spanish");
                WriteTracks(b, "Spanish", fault is "Japanese" or "English" ? fault : "Spanish");
                s.Candidates = [s.Candidate(a), s.Candidate(b, 1)];

                var reads = 0;
                s.Before = r =>
                {
                    if (r.Url.FullUri.Contains("/manualimport") && ++reads == 2)
                    {
                        if (fault == "redistribute")
                        {
                            WriteTracks(a, "Spanish", "Spanish");
                            WriteTracks(b, "Spanish");
                        }
                        else if (fault == "profile")
                        {
                            s.Score++;
                        }
                    }
                };
                RunJob(s, scheduled: true).Should().Be(JobState.Succeeded);
                var item = s.Report.Items.Single();
                item.Reason.Should().Be(reason);
                if (fault == "Japanese")
                {
                    item.Localized.ProtectingLanguage.Should().Be("Japanese");
                    item.Localized.ProtectingFormat.Should().Be("Preference");
                }

                s.Requests.Count(r => r.Url.FullUri.Contains("/qualityprofile")).Should().Be(reads);
                s.Requests.Count(r => r.Url.FullUri.Contains("/customformat")).Should().Be(reads);
                s.Writes.Should().Be(0);
            }
            finally
            {
                root.Delete(true);
            }
        }

        [TestCase("English", "wantedAudio")]
        [TestCase("Unidentified", "audioUnknown")]
        [TestCase("Spanish", "preview")]
        [TestCase("Spanish", "localizedRemoved")]
        [TestCase("removedRoot", "changed")]
        [TestCase("changed", "changed")]
        public void check_every_audio_stream_before_removing(string second, string reason)
        {
            var scenario = new LocalizedScenario();
            scenario.Options = scenario.Options with { MatchMethod = "audioOnly", KeepTitleLanguages = null, KeepAudioLanguages = [1], ConfirmEnabled = reason != "preview" };
            var root = Directory.CreateTempSubdirectory();
            var row = scenario.Rows[0];
            var folder = root.CreateSubdirectory(row.Title);
            scenario.Rows[0] = row with { OutputPath = folder.FullName };
            var path = Path.Combine(folder.FullName, "part.mkv");
            scenario.Candidates = [scenario.Candidate(path)];

            void Write(string language) => WriteTracks(path, "spa", language);

            try
            {
                try
                {
                    Write(second is "changed" or "removedRoot" ? "Spanish" : second);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    Assert.Ignore("Requires FFmpeg to create the test media.");
                }

                var roots = Mocker.Resolve<RootFolderRepository>();
                var id = roots.TryAdd(root.FullName, root.FullName).Value;
                if (second == "removedRoot")
                {
                    scenario.Before = request =>
                    {
                        if (request.Url.Host == "dav")
                        {
                            roots.Remove(id);
                            scenario.Before = null;
                        }
                    };
                }

                if (second == "changed")
                {
                    var reads = 0;
                    scenario.Before = request =>
                    {
                        if (request.Url.FullUri.Contains("/manualimport") && ++reads == 2)
                        {
                            Write("English");
                        }
                    };
                }

                RunJob(scenario, scheduled: second == "English").Should().Be(JobState.Succeeded);
                var item = scenario.Report.Items.Single();
                item.Reason.Should().Be(reason);
                if (second == "English")
                {
                    item.Localized.AudioLanguages.Should().Equal("Spanish", "English");
                }

                scenario.Writes.Should().Be(reason == "localizedRemoved" ? 1 : 0);
            }
            finally
            {
                root.Delete(true);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void preferred_title_stops_cleanup_before_file_checks(bool scheduled)
        {
            var s = new LocalizedScenario();
            s.Options = s.Options with { KeepTitleLanguages = [3], ConfirmEnabled = true };
            RunJob(s, scheduled).Should().Be(JobState.Succeeded);
            s.Report.Items.Single().Reason.Should().Be("wantedTitle");
            s.Report.KeepTitleLanguageNames.Should().Equal("Spanish");
            s.Report.TitleLanguageNames.Should().BeNull();
            s.Report.Matched.Should().Be(0);
            s.Report.Eligible.Should().Be(0);
            s.Requests.Should().NotContain(r => r.Url.FullUri.Contains("/manualimport"));
            s.Writes.Should().Be(0);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void classify_before_acting(bool scheduled)
        {
            var scenario = new LocalizedScenario(true);
            if (scheduled)
            {
                scenario.Rows.Reverse();
            }

            RunJob(scenario, scheduled).Should().Be(JobState.Succeeded);
            scenario.Report.Evaluated.Should().Be(49);
            scenario.Report.Matched.Should().Be(29);
            scenario.Report.Eligible.Should().Be(29);
            scenario.Report.Kept.Should().Be(49);
            scenario.Report.Items.Count(i => i.Localized.Match == "sharedTitle").Should().Be(1);
            scenario.Report.Items.Count(i => i.Localized.Match == "outsideScope").Should().Be(19);
            scenario.Requests.Should().OnlyContain(r => r.Method == HttpMethod.Get && r.Url.Host != "api.tvmaze.com");
        }

        [TestCase(true)]
        [TestCase(false)]
        public void replace_only_the_29_unique_matches(bool scheduled)
        {
            var s = new LocalizedScenario(true);
            s.Options = s.Options with { ConfirmEnabled = true };
            RunJob(s, scheduled).Should().Be(JobState.Succeeded);
            s.Report.Removed.Should().Be(29);
            s.Requests.Count(r => r.Url.FullUri.Contains("/queue?page=1&")).Should().Be(1 + (3 * 29));
            s.Requests.Count(r => r.Url.FullUri.Contains("/manualimport?")).Should().Be(2 * 29);
            s.Report.Items.Count(i => i.Localized.Replacement == "requested").Should().Be(29);
            s.Report.Attempted.Should().Be(29);
            s.Rows.Should().HaveCount(20).And.OnlyContain(r => r.SeriesId != 75729);
            s.History.Should().Equal(s.Rows);
            RunJob(s).Should().Be(JobState.Succeeded);
            s.Writes.Should().Be(29);
            s.Requests.Should().OnlyContain(r => r.Method == HttpMethod.Get || (r.Method == HttpMethod.Delete && r.Url.Host == "sonarr"));
        }

        [Test]
        public void action_flags_and_minimal_reads(
            [Values("removeFromClient", "changeCategory", "ignore")] string removal,
            [Values("doNotBlocklist", "blocklistOnly", "blocklistAndSearch")] string blocklist)
        {
            var s = new LocalizedScenario { Options = new CleanupOptions(removal, blocklist, true, KeepTitleLanguages: [1]) };
            s.Rows[0] = s.Rows[0] with { DownloadClientHasPostImportCategory = true };
            RunJob(s).Should().Be(JobState.Succeeded);
            var request = s.Requests.Single(r => r.Method == HttpMethod.Delete);
            var flags = System.Web.HttpUtility.ParseQueryString(new System.Uri(request.Url.FullUri).Query);
            bool.Parse(flags["removeFromClient"]).Should().Be(removal == "removeFromClient");
            bool.Parse(flags["changeCategory"]).Should().Be(removal == "changeCategory");
            bool.Parse(flags["blocklist"]).Should().Be(blocklist != "doNotBlocklist");
            bool.Parse(flags["skipRedownload"]).Should().Be(blocklist != "blocklistAndSearch");
            s.Requests.Any(r => r.Url.FullUri.Contains("/history?")).Should().Be(blocklist != "doNotBlocklist");
            s.Requests.Any(r => r.Url.FullUri.Contains("/config/downloadclient")).Should().Be(blocklist == "blocklistAndSearch");
            s.Report.Items.Single().Outcome.Should().Be(removal == "removeFromClient" ? "removed" : "cleared");
            s.Report.Items.Single().Localized.Replacement.Should().Be(blocklist == "blocklistAndSearch" ? "requested" : "notRequested");
        }

        [Test]
        public void uncertain_send_survives_restart_until_original_verifier_proves_absence()
        {
            var s = new LocalizedScenario { LoseReply = true, KeepHistory = true };
            s.Options = s.Options with { ConfirmEnabled = true };
            var row = s.Rows.Single();
            RunJob(s).Should().Be(JobState.Partial);
            s.Report.Items.Single().Localized.Replacement.Should().Be("unknown");
            s.Rows.Add(row);
            RunJob(s).Should().Be(JobState.Partial);
            s.Report.Items.Single().Reason.Should().Be("pending");
            s.Report.Attempted.Should().Be(0);
            s.Rows.Clear();
            RunJob(s).Should().Be(JobState.Partial);
            s.Report.PendingReferences.Should().HaveCount(1);
            s.Report.Items.Should().BeEmpty();
            s.History.Clear();
            s.Settings.NzbDavBaseUrl = "https://different";
            RunJob(s).Should().Be(JobState.Partial);
            s.Settings.NzbDavBaseUrl = "https://dav/dl";
            RunJob(s).Should().Be(JobState.Succeeded);
            s.Writes.Should().Be(1);
            s.KeepHistory = s.LoseReply = false;
            var replacement = row with { DownloadId = System.Guid.NewGuid().ToString() };
            s.Rows.Add(replacement);
            s.History.Add(replacement);
            RunJob(s).Should().Be(JobState.Succeeded);
            s.Writes.Should().Be(2);
        }

        [Test]
        public void rejected_request_remains_pending_in_preview_and_later_runs()
        {
            var s = new LocalizedScenario { Fault = "rejected" };
            s.Options = s.Options with { ConfirmEnabled = true };
            RunJob(s).Should().Be(JobState.Partial);
            var failed = s.Report.Items.Single();
            failed.Localized.Replacement.Should().Be("rejected");
            failed.Sonarr.Should().Be("rejected");
            failed.Failure.StatusCode.Should().Be(400);
            s.Fault = null;
            foreach (var enabled in new[] { false, true })
            {
                s.Options = s.Options with { ConfirmEnabled = enabled };
                RunJob(s).Should().Be(JobState.Partial);
                s.Report.Items.Single().Reason.Should().Be("pending");
                s.Report.Attempted.Should().Be(0);
                s.Writes.Should().Be(1);
            }
        }

        [TestCase("credentials")]
        [TestCase("selection")]
        [TestCase("sharedOutput")]
        public void changed_settings_and_unsafe_output_veto_actions(string fault)
        {
            var s = new LocalizedScenario();
            s.Options = s.Options with { ConfirmEnabled = true };
            if (fault == "sharedOutput")
            {
                s.Rows.Add(s.Rows[0] with { DownloadId = "other", Id = 2, TrackedDownloadState = "downloading" });
            }
            else
            {
                s.Before = request =>
                {
                    if (request.Url.Host == "dav")
                    {
                        s.Before = null;
                        if (fault == "selection")
                        {
                            var job = Subject.All().Single();
                            job.CleanupOptions = job.CleanupOptions with { KeepTitleLanguages = [4] };
                            Subject.TrySave(job).Should().BeTrue();
                        }
                        else
                        {
                            Mocker.GetMock<NzbDrone.Core.Applications.IApplicationsRepository>().Setup(a => a.Find(1)).Returns(new NzbDrone.Core.Applications.ApplicationDefinition
                            {
                                Id = 1, Name = "Sonarr", Implementation = "Sonarr", Settings = new NzbDrone.Core.Applications.Sonarr.SonarrSettings { BaseUrl = s.Settings.BaseUrl, ApiKey = "different" }
                            });
                        }
                    }
                };
            }

            RunJob(s).Should().Be(JobState.Succeeded);
            s.Report.Items.Single().Reason.Should().Be(fault == "sharedOutput" ? "unsafeOutput" : "changed");
            s.Writes.Should().Be(0);
        }

        [Test]
        public void incomplete_catalog_fails_the_app()
        {
            var scenario = new LocalizedScenario { Fault = "missingCatalog" };
            RunJob(scenario).Should().Be(JobState.Failed);
            scenario.Report.Unevaluated.Should().Be(1);
            scenario.Writes.Should().Be(0);
        }
    }
}
