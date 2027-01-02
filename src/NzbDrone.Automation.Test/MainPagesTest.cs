using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;
using NzbDrone.Automation.Test.PageModel;
using OpenQA.Selenium;
using OpenQA.Selenium.Support.UI;

namespace NzbDrone.Automation.Test
{
    [TestFixture]
    public class MainPagesTest : AutomationTest
    {
        private const string HashFilenameJobName = "Queue - remove downloads with hash filenames";
        private const string WrongSeriesJobName = "Queue - remove downloads from the wrong series";
        private const string SearchMissingContentJobName = "Search - missing content";
        private const string NoMatches = "No downloads matched the filename rule.";

        private PageBase _page;

        [SetUp]
        public void Setup()
        {
            _page = new PageBase(driver);
        }

        [Test]
        public void jobs_page()
        {
            _page.JobsNavIcon.Click();
            _page.WaitForNoSpinner();

            var imageName = MethodBase.GetCurrentMethod().Name;
            TakeScreenshot(imageName);

            _page.Find(By.TagName("h1")).Text.Should().Be("Jobs");
            _page.Find(By.LinkText("Settings → Apps")).GetDomProperty("href").Should().EndWith("/settings/applications");
            Click("Add Job");
            _page.Find(By.Name("name")).GetDomProperty("value").Should().Be(HashFilenameJobName);
            _page.Find(By.CssSelector("#editJob a")).GetDomProperty("href").Should().EndWith("/settings/applications");
            _page.Find(By.CssSelector("button[form='editJob']")).Enabled.Should().BeFalse();
            Click("Cancel");
        }

        private void Click(string label) => _page.Find(By.XPath($"//button[normalize-space()='{label}' or @aria-label='{label}']")).Click();

        [Test]
        public void media_management()
        {
            var temp = Directory.CreateTempSubdirectory();
            var root = temp.CreateSubdirectory("Runarr media");
            var wait = new WebDriverWait(driver, TimeSpan.FromSeconds(10));
            try
            {
                _page.SettingNavIcon.Click();
                var links = By.CssSelector("a[href$='/settings/mediamanagement']");
                wait.Until(d => d.FindElements(links).Count >= 2);
                driver.FindElements(links).Last().Click();
                _page.Find(By.TagName("legend")).Text.Should().Be("Root Folders");
                Click("Add Root Folder");
                var input = _page.Find(By.Name("rootFolderPath"));
                input.SendKeys(root.FullName);
                input.SendKeys(Keys.Tab);
                wait.Until(d => !d.SwitchTo().ActiveElement().Equals(input));
                Click("Cancel");
                driver.FindElements(By.CssSelector("tbody tr")).Should().BeEmpty();

                Click("Add Root Folder");
                _page.Find(By.Name("rootFolderPath")).SendKeys(root.FullName);
                Click("Ok");
                wait.Until(d => d.FindElements(By.CssSelector("tbody tr, [role=alert]")).Any());
                _page.Find(By.TagName("fieldset")).Text.Should().Contain(root.FullName);
                Click("Add Root Folder");
                input = _page.Find(By.Name("rootFolderPath"));
                input.SendKeys(root.Parent.FullName + Path.DirectorySeparatorChar + Keys.Tab);
                _page.Find(By.XPath($"//td[normalize-space()='{root.Name}']")).Click();
                wait.Until(_ => Path.TrimEndingDirectorySeparator(input.GetDomProperty("value")) == root.FullName);
                Click("Ok");
                wait.Until(d => d.FindElement(By.CssSelector("[role=alert]")).Text.Contains("already configured"));
                driver.Navigate().Refresh();
                WaitForFirstRow(root.FullName);
                driver.FindElements(By.CssSelector("tbody tr")).Should().HaveCount(1);
                _page.Find(links).Click();
                var offline = root.FullName + "-offline";
                Directory.Move(root.FullName, offline);
                try
                {
                    driver.Navigate().Refresh();
                    WaitForFirstRow("Unavailable");
                    Click("Remove root folder " + root.FullName);
                    wait.Until(d => d.PageSource.Contains("Files and folders will stay on disk."));
                    _page.Find(By.XPath("//span[contains(.,'Files and folders will stay on disk.')]")).Text.Should().Contain("last root folder");
                    Click("Cancel");
                    WaitForFirstRow("Unavailable");
                    _page.Find(By.CssSelector("tbody td:nth-child(2)")).Text.Should().Be("-");
                }
                finally
                {
                    Directory.Move(offline, root.FullName);
                }

                driver.Navigate().Refresh();
                WaitForFirstRow(root.FullName);
                _page.Find(By.CssSelector("tbody tr")).Text.Should().NotContain("Unavailable");
                _page.Find(By.CssSelector("tbody td:nth-child(2)")).Text.Should().Contain("B");
                Click("Remove root folder " + root.FullName);
                var confirm = _page.Find(By.XPath("//button[normalize-space()='Remove']"));
                confirm.SendKeys(Keys.Enter + Keys.Enter);
                wait.Until(d => !d.FindElements(By.CssSelector("tbody tr")).Any());
                wait.Until(d => d.SwitchTo().ActiveElement().Text == "Add Root Folder");
                driver.ExecuteScript("return performance.getEntriesByType('resource').filter(r => new URL(r.name).pathname.includes('/rootfolder/')).length").Should().Be(1L);
                driver.Navigate().Refresh();
                _page.Find(By.TagName("legend")).Text.Should().Be("Root Folders");
                _page.WaitForNoSpinner();
                driver.FindElements(By.CssSelector("tbody tr")).Should().BeEmpty();
                Directory.Exists(root.FullName).Should().BeTrue();
            }
            finally
            {
                root.Delete();
                temp.Delete();
                driver.Navigate().GoToUrl($"http://localhost:{_runner.Port}/");
            }
        }

        private void WaitForFirstRow(string text)
        {
            new WebDriverWait(driver, TimeSpan.FromSeconds(10)).Until(d => d.FindElement(By.CssSelector("tbody tr")).Text.Contains(text));
        }

        private void CheckReport(string expected, int count, params string[] alsoExpected)
        {
            _page.Find(By.CssSelector("tbody a[aria-label='History']")).Click();
            var wait = new WebDriverWait(driver, TimeSpan.FromSeconds(15));
            wait.Until(d => d.FindElements(By.CssSelector("tbody tr[data-result]")).Count == count);
            Click("History Details");
            wait.Until(d => d.FindElement(By.CssSelector("[role='dialog']")).Text.Contains(expected));
            foreach (var text in alsoExpected)
            {
                _page.Find(By.CssSelector("[role='dialog']")).Text.Should().Contain(text);
            }

            if (expected != NoMatches)
            {
                _page.Find(By.CssSelector("[role='dialog']")).Text.Should().NotContain(NoMatches);
            }

            Click("Close");
            _page.Find(By.CssSelector("tbody tr[data-result]"));
            driver.Url.Should().Contain("jobId=").And.NotContain("resultId=");
            _page.JobsNavIcon.Click();
            WaitForFirstRow("Manual only");
        }

        private void ConfigureCleanup(Action denyRootFolders)
        {
            Click("Add Job");
            var type = new SelectElement(_page.Find(By.Name("jobType")));
            type.SelectByValue("searchMissing");
            type.SelectByValue("removeWrongSeriesDownloads");
            type.SelectedOption.Text.Should().Be(WrongSeriesJobName);
            _page.Find(By.Name("name")).GetDomProperty("value").Should().Be(WrongSeriesJobName);
            _page.Find(By.Name("name")).SendKeys(Keys.Control + "a" + Keys.Null + "Review series matches");
            driver.FindElements(By.Name("searchScope")).Should().BeEmpty();
            _page.Find(By.Name("confirmEnabled")).Selected.Should().BeFalse();
            var removal = new SelectElement(_page.Find(By.Name("removalMethod")));
            var blocklist = new SelectElement(_page.Find(By.Name("blocklistMethod")));
            removal.SelectedOption.Text.Should().Be("Remove from Download Client");
            blocklist.SelectedOption.Text.Should().Be("Do not Blocklist");
            removal.SelectByValue("ignore");
            blocklist.SelectByValue("blocklistOnly");
            _page.Find(By.Id("jobDescription")).Text.Should().Contain("delete downloaded files").And.Contain("TVmaze").And.Contain("NZBdav");
            _page.Find(By.Id("appSummary")).SendKeys(Keys.Space);
            _page.Find(By.XPath("//label[contains(.,'Test Sonarr')]")).Click();
            driver.FindElements(By.XPath("//label[contains(.,'Test Radarr')]")).Should().BeEmpty();
            Click("Save");
            WaitForFirstRow("Preview only");
            Click("Run Now");
            CheckReport("1 kept", 1, "Review series matches", WrongSeriesJobName);
            _page.Find(By.CssSelector("tbody a[aria-label='History']")).Click();
            Click("History Details");
            var summary = _page.Find(By.CssSelector("[role='dialog'] summary"));
            summary.SendKeys(Keys.Space);
            _page.Find(By.CssSelector("[role='dialog']")).Text.Should().Contain("Preview only").And.Contain("Ignore Download").And.Contain("Blocklist Only");
            var original = driver.Manage().Window.Size;
            try
            {
                driver.Manage().Window.Size = new System.Drawing.Size(375, 850);
                _page.Find(By.CssSelector("[role='dialog']")).Text.Should().Contain("Downloader — Not attempted");
                driver.ExecuteScript("const d = document.querySelector('[role=dialog]'); return d.scrollWidth <= d.clientWidth").Should().Be(true);
            }
            finally
            {
                driver.Manage().Window.Size = original;
            }

            Click("Close");
            _page.JobsNavIcon.Click();
            WaitForFirstRow("Manual only");
            denyRootFolders();
            Click("Run Now");
            CheckReport("HTTP 403", 2, "Sonarr GET /api/v3/rootfolder", "0 of 1 transfers evaluated", "No cleanup actions were attempted", "Not evaluated");
            Click("Edit Job");
            new SelectElement(_page.Find(By.Name("removalMethod"))).SelectedOption.Text.Should().Be("Ignore Download");
            new SelectElement(_page.Find(By.Name("blocklistMethod"))).SelectedOption.Text.Should().Be("Blocklist Only");
            _page.Find(By.Name("confirmEnabled")).SendKeys(Keys.Space);
            Click("Save");
            _page.Find(By.XPath($"//tr[not(contains(.,'Preview only')) and contains(.,'{WrongSeriesJobName}')]"));
            Click("Edit Job");
            _page.Find(By.Name("confirmEnabled")).Selected.Should().BeTrue();
            Click("Delete");
            _page.Find(By.XPath("//button[normalize-space()='Cancel']/following-sibling::button[normalize-space()='Delete']")).Click();
            _page.Find(By.XPath("//*[text()='No jobs yet.']"));
        }

        private void ConfigureLocalized()
        {
            Click("Add Job");
            var type = new SelectElement(_page.Find(By.Name("jobType")));
            type.SelectByValue("removeLocalizedReleases");
            type.SelectedOption.Text.Should().Be("Remove releases in non-preferred languages");
            _page.Find(By.Name("name")).GetDomProperty("value").Should().Be(type.SelectedOption.Text);
            _page.Find(By.Id("languageSummary")).Text.Should().Be("Select languages");
            new SelectElement(_page.Find(By.Name("matchMethod"))).Options.Select(o => o.Text).Should().Equal("Title only", "Audio only");
            _page.Find(By.CssSelector("option[value='audioOnly']")).Enabled.Should().BeFalse();
            _page.Find(By.CssSelector("#editJob a[href$='/settings/mediamanagement']"));
            _page.Find(By.Id("jobDescription")).Text.Should().Contain("audio").And.Contain("delete").And.Contain("NZBdav");
            _page.Find(By.Name("confirmEnabled")).Selected.Should().BeFalse();
            _page.Find(By.Name("confirmEnabled")).Enabled.Should().BeFalse();
            _page.Find(By.CssSelector("#editJob [role='status']")).Text.Should().Contain("Save and reopen").And.Contain("Run Now");
            new SelectElement(_page.Find(By.Name("blocklistMethod"))).SelectedOption.Text.Should().Be("Blocklist and Search");
            _page.Find(By.Id("appSummary")).SendKeys(Keys.Space);
            _page.Find(By.XPath("//label[contains(.,'Test Sonarr')]")).Click();
            _page.Find(By.Id("appSummary")).SendKeys(Keys.Space);
            _page.Find(By.CssSelector("button[form='editJob']")).Enabled.Should().BeFalse();
            _page.Find(By.Id("languageSummary")).SendKeys(Keys.Space);
            _page.Find(By.Id("languageLabel")).Text.Should().Be("Keep title languages");
            _page.Find(By.XPath("//label[normalize-space()='English']//input")).SendKeys(Keys.Space);
            _page.Find(By.Id("languageSummary")).SendKeys(Keys.Space);
            Click("Save");
            WaitForFirstRow("Preview only");
            Click("Run Now");
            CheckReport("Title matches · 1", 1, "0 eligible", "No cleanup actions were attempted", "Keep title languages · English", "Title only");
            _page.Find(By.CssSelector("tbody a[aria-label='History']")).Click();
            Click("History Details");
            _page.Find(By.CssSelector("[role='dialog'] summary"));
            driver.Url.Should().Contain("resultId=");
            driver.Navigate().Refresh();
            _page.Find(By.CssSelector("[role='dialog'] summary")).SendKeys(Keys.Space);
            var original = driver.Manage().Window.Size;
            try
            {
                driver.Manage().Window.Size = new System.Drawing.Size(375, 850);
                var dialog = _page.Find(By.CssSelector("[role='dialog']"));
                dialog.Text.Should().Contain("Spanish").And.Contain("La Vida Moderna de Rocko").And.Contain("Balanced").And.Contain("Spanish · Prefer Spanish")
                    .And.Contain("S2E1").And.Contain("No replacement requested").And.Contain("Downloader — Not attempted");
                driver.ExecuteScript("const d = document.querySelector('[role=dialog]'); return d.scrollWidth <= d.clientWidth").Should().Be(true);
            }
            finally
            {
                driver.Manage().Window.Size = original;
            }

            Click("Close");
            _page.JobsNavIcon.Click();
            WaitForFirstRow("Preview only");
            Click("Edit Job");
            _page.Find(By.Id("languageSummary")).Text.Should().Be("English");
            driver.FindElements(By.CssSelector("#editJob [role='status']")).Should().BeEmpty();
            _page.Find(By.Name("confirmEnabled")).SendKeys(Keys.Space);
            _page.Find(By.Id("languageSummary")).SendKeys(Keys.Space);
            _page.Find(By.XPath("//label[normalize-space()='Spanish']//input")).SendKeys(Keys.Space);
            _page.Find(By.Name("confirmEnabled")).Selected.Should().BeFalse();
            _page.Find(By.Name("confirmEnabled")).Enabled.Should().BeFalse();
            _page.Find(By.XPath("//details[@open]//button[normalize-space()='Select all']")).SendKeys(Keys.Space);
            _page.Find(By.XPath("//details[@open]//button[normalize-space()='Clear']")).SendKeys(Keys.Space);
            _page.Find(By.CssSelector("button[form='editJob']")).Enabled.Should().BeFalse();
            _page.Find(By.XPath("//label[normalize-space()='Spanish']//input")).SendKeys(Keys.Space);
            _page.Find(By.Id("languageSummary")).SendKeys(Keys.Space);
            Click("Save");
            WaitForFirstRow("Preview only");
            Click("Edit Job");
            _page.Find(By.Id("languageSummary")).Text.Should().Be("Spanish");
            _page.Find(By.Name("confirmEnabled")).SendKeys(Keys.Space);
            type = new SelectElement(_page.Find(By.Name("jobType")));
            type.SelectByValue("removeWrongSeriesDownloads");
            _page.Find(By.Name("confirmEnabled")).Selected.Should().BeFalse();
            type.SelectByValue("removeLocalizedReleases");
            _page.Find(By.Id("languageSummary")).Text.Should().Be("Select languages");
            Click("Delete");
            _page.Find(By.XPath("//button[normalize-space()='Cancel']/following-sibling::button[normalize-space()='Delete']")).Click();
            _page.Find(By.XPath("//*[text()='No jobs yet.']"));
        }

        private void ConfigureSearch()
        {
            var original = driver.Manage().Window.Size;
            try
            {
                Click("Add Job");
                var type = new SelectElement(_page.Find(By.Name("jobType")));
                type.SelectedOption.Text.Should().Be(HashFilenameJobName);
                type.SelectByValue("searchMissing");
                type.SelectedOption.Text.Should().Be(SearchMissingContentJobName);
                _page.Find(By.Name("name")).GetDomProperty("value").Should().Be(SearchMissingContentJobName);
                new SelectElement(_page.Find(By.Name("searchScope"))).SelectedOption.Text.Should().Be("One per provider");
                _page.Find(By.Name("concurrentSearches")).Selected.Should().BeFalse();
                _page.Find(By.Name("name")).SendKeys(Keys.Control + "a" + Keys.Null + "Find both");
                type.SelectByValue("hashedFilenames");
                driver.FindElements(By.Name("searchScope")).Should().BeEmpty();
                type.SelectByValue("searchMissing");
                _page.Find(By.Name("name")).GetDomProperty("value").Should().Be("Find both");
                new SelectElement(_page.Find(By.Name("searchScope"))).SelectByValue("combined");
                _page.Find(By.Name("concurrentSearches")).SendKeys(Keys.Space);
                driver.Navigate().Refresh();
                _page.Find(By.Name("concurrentSearches")).Selected.Should().BeTrue();
                new SelectElement(_page.Find(By.Name("searchScope"))).SelectedOption.GetDomProperty("value").Should().Be("combined");
                driver.Manage().Window.Size = new System.Drawing.Size(375, 850);
                driver.ExecuteScript("return document.querySelector('#editJob').scrollWidth <= document.querySelector('#editJob').clientWidth").Should().Be(true);
                driver.Manage().Window.Size = original;
                _page.Find(By.Name("concurrentSearches")).SendKeys(Keys.Space);
                new SelectElement(_page.Find(By.Name("searchScope"))).SelectByValue("onePerProvider");
                _page.Find(By.CssSelector("#editJob summary")).Click();
                Click("Select all");
                Click("Save");
                WaitForFirstRow("Find both");
                Click("Edit Job");
                _page.Find(By.Name("concurrentSearches")).Selected.Should().BeFalse();
                Click("Cancel");
            }
            finally
            {
                driver.Manage().Window.Size = original;
            }
        }

        [Test]
        public async Task configure_and_run_a_job()
        {
            await using var app = WebApplication.CreateBuilder().Build();
            app.Urls.Add("http://127.0.0.1:0");
            app.MapGet("/base/api/v3/system/status", () => Results.Ok(new { version = "9.1.0" }));
            var mode = "empty";
            const string rocko = "La.Vida.Moderna.de.Rocko.S02E01";
            var episode = new { id = 3, seriesId = 81, seasonNumber = 2, episodeNumber = 1, title = "I Have No Son" };
            app.MapGet("/base/api/v3/queue", () => mode switch
            {
                "localized" => Results.Ok(new
                {
                    page = 1, pageSize = 100, totalRecords = 1,
                    records = new[]
                    {
                        new
                        {
                            id = 1, status = "completed", trackedDownloadState = "importBlocked", downloadId = "pack",
                            downloadClient = "client", title = rocko, size = 100, seriesId = 81, episodeId = 3, seasonNumber = 2, episode, outputPath = "/dl/" + rocko
                        }
                    }
                }),
                "empty" => Results.Ok(new { page = 1, pageSize = 100, totalRecords = 0, records = Array.Empty<object>() }),
                "failed" => Results.Unauthorized(),
                "rootDenied" => Results.Ok(new
                {
                    page = 1, pageSize = 100, totalRecords = 1,
                    records = new[]
                    {
                        new
                        {
                            id = 1, status = "completed", trackedDownloadState = "importBlocked", downloadId = "pack",
                            downloadClient = "client", title = "Show", size = 100, seriesId = 81, episodeId = 2, seasonNumber = 1,
                            episode = new { id = 2, seriesId = 81, seasonNumber = 1 }
                        }
                    }
                }),
                _ => Results.Ok(new { page = 1, pageSize = 100, totalRecords = 1, records = new[] { new { id = 1, status = "completed", trackedDownloadState = "importBlocked", downloadId = "pack", outputPath = "/dl/Release" } } })
            });
            app.MapGet("/base/api/v3/rootfolder", () => mode == "localized" ? Results.Ok(new[] { new { path = "/tv" } }) : Results.StatusCode(403));
            app.MapGet("/base/api/v3/filesystem/mediafiles", () => Results.Ok(Array.Empty<object>()));
            app.MapGet("/base/api/v3/manualimport", () => mode == "localized" ? Results.Ok(new[] { new { path = $"/dl/{rocko}/{rocko}.mkv", size = 100 } }) : Results.Ok(Array.Empty<object>()));
            app.MapGet("/base/api/v3/episode", () => Results.Ok(new[] { episode }));
            app.MapGet("/base/api/v3/qualityprofile", () => Results.Ok(new[] { new { id = 1, name = "Balanced", formatItems = new[] { new { format = 1, score = 10 } } } }));
            app.MapGet("/base/api/v3/customformat", () => Results.Ok(new[]
            {
                new
                {
                    id = 1, name = "Prefer Spanish",
                    specifications = new[]
                    {
                        new
                        {
                            implementation = "LanguageSpecification", negate = false, required = false,
                            fields = new object[] { new { name = "value", value = 3 }, new { name = "exceptLanguage", value = false } }
                        }
                    }
                }
            }));
            var searches = new System.Collections.Concurrent.ConcurrentQueue<string>();
            app.MapGet("/base/api/v3/wanted/missing", () => Results.Ok(new
            {
                page = 1, pageSize = 100, totalRecords = 1,
                records = new[] { new { id = 42, tmdbId = 12, title = "Movie", monitored = true, isAvailable = true } }
            }));
            app.MapGet("/base/api/v3/series", () => Results.Ok(new[]
            {
                new
                {
                    id = 81, tvdbId = 99, title = "Show", path = "/tv/Show", monitored = true,
                    qualityProfileId = 1, originalLanguage = new { id = 1 }, alternateTitles = Array.Empty<object>(),
                    translations = new[] { new { title = "La Vida Moderna de Rocko", language = new { id = 3 } } },
                    seasons = new[] { new { seasonNumber = 0, monitored = true, statistics = new { episodeCount = 1, episodeFileCount = 0 } } }
                }
            }));
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            app.MapPost("/base/api/v3/command", async (HttpContext context) =>
            {
                var body = await context.Request.ReadFromJsonAsync<JsonNode>();
                searches.Enqueue((string)body["name"]);
                await release.Task.WaitAsync(TimeSpan.FromSeconds(10));
                return Results.Ok(new { id = 7 });
            });
            await app.StartAsync();

            _page.JobsNavIcon.Click();
            using var client = new HttpClient { BaseAddress = new Uri($"http://localhost:{_runner.Port}/api/v1/") };
            client.DefaultRequestHeaders.Add("X-Api-Key", _runner.ApiKey);
            async Task<int> Connect(string provider)
            {
                var fields = new[] { new { name = "baseUrl", value = app.Urls.Single() + "/base" }, new { name = "apiKey", value = "dummy" } }.ToList();
                if (provider == "Sonarr")
                {
                    fields.Add(new { name = "nzbDavClientName", value = "dav" });
                    fields.Add(new { name = "nzbDavBaseUrl", value = app.Urls.Single() + "/dav" });
                    fields.Add(new { name = "nzbDavApiKey", value = "private-key" });
                }

                var response = await client.PostAsJsonAsync("applications", new
                {
                    name = "Test " + provider,
                    implementation = provider,
                    configContract = provider + "Settings",
                    fields
                });
                response.EnsureSuccessStatusCode();
                return (int)(await response.Content.ReadFromJsonAsync<JsonNode>())["id"];
            }

            var id = await Connect("Sonarr");
            var otherId = await Connect("Radarr");
            try
            {
                driver.Navigate().GoToUrl($"http://localhost:{_runner.Port}/settings/applications");
                _page.Find(By.XPath("//div[text()='Test Sonarr']/ancestor::div[button][1]/button")).Click();
                _page.Find(By.CssSelector("[title='Advanced settings hidden, click to show']")).Click();
                var key = _page.Find(By.Name("nzbDavApiKey"));
                key.GetDomProperty("type").Should().Be("password");
                key.GetDomProperty("value").Should().Be("********");
                Click("Cancel");
                _page.JobsNavIcon.Click();
                mode = "partial";
                ConfigureCleanup(() => mode = "rootDenied");
                mode = "localized";
                ConfigureLocalized();
                var temp = Directory.CreateTempSubdirectory();
                try
                {
                    var root = await client.PostAsJsonAsync("rootfolder", new { path = temp.FullName });
                    root.EnsureSuccessStatusCode();
                    driver.Navigate().GoToUrl($"http://localhost:{_runner.Port}/settings/mediamanagement");
                    Click("Add Remote Path Mapping");
                    new SelectElement(_page.Find(By.Name("applicationId"))).SelectByText("Test Sonarr");
                    _page.Find(By.Name("remotePath")).SendKeys("/downloads");
                    new SelectElement(_page.Find(By.Name("rootFolderId"))).SelectedOption.Text.Should().Be(temp.FullName);
                    Click("Save");
                    _page.Find(By.XPath("//tr[td[normalize-space()='Test Sonarr'] and td[normalize-space()='/downloads']]"));
                    driver.Navigate().Refresh();
                    Click("Edit Remote Path Mapping");
                    _page.Find(By.Name("remotePath")).SendKeys("/tv");
                    Click("Save");
                    _page.Find(By.XPath("//td[normalize-space()='/downloads/tv']"));
                    Click("Remove Remote Path Mapping");
                    Click("Remove");
                    new WebDriverWait(driver, TimeSpan.FromSeconds(10)).Until(d => d.FindElements(By.CssSelector("tbody tr")).Count == 1);
                    _page.JobsNavIcon.Click();
                    _page.Find(By.XPath("//*[text()='No jobs yet.']"));
                    Click("Add Job");
                    new SelectElement(_page.Find(By.Name("jobType"))).SelectByValue("removeLocalizedReleases");
                    var method = new SelectElement(_page.Find(By.Name("matchMethod")));
                    method.SelectedOption.Text.Should().Be("Audio only");
                    method.Options.Select(o => o.Text).Should().Equal("Title only", "Audio only");
                    driver.FindElements(By.Id("languageSummary")).Should().BeEmpty();
                    _page.Find(By.Id("audioSummary")).SendKeys(Keys.Space);
                    _page.Find(By.XPath("//details[summary[@id='audioSummary']]//label[normalize-space()='English']//input")).SendKeys(Keys.Space);
                    _page.Find(By.Id("audioSummary")).SendKeys(Keys.Space);
                    _page.Find(By.Id("audioSummary")).Text.Should().Be("English");
                    _page.Find(By.Name("confirmEnabled")).Enabled.Should().BeFalse();
                    _page.Find(By.Id("appSummary")).SendKeys(Keys.Space);
                    _page.Find(By.XPath("//label[contains(.,'Test Sonarr')]")).Click();
                    _page.Find(By.Id("appSummary")).SendKeys(Keys.Space);
                    Click("Save");
                    WaitForFirstRow("Audio only");
                    Click("Edit Job");
                    _page.Find(By.Name("confirmEnabled")).SendKeys(Keys.Space);
                    method = new SelectElement(_page.Find(By.Name("matchMethod")));
                    method.SelectByText("Title only");
                    _page.Find(By.Name("confirmEnabled")).Selected.Should().BeFalse();
                    driver.FindElements(By.Id("audioSummary")).Should().BeEmpty();
                    _page.Find(By.Id("languageSummary")).SendKeys(Keys.Space);
                    _page.Find(By.XPath("//details[@open]//label[normalize-space()='Spanish']//input")).SendKeys(Keys.Space);
                    _page.Find(By.Id("languageSummary")).SendKeys(Keys.Space);
                    Click("Save");
                    WaitForFirstRow("Title only");
                    Click("Edit Job");
                    method = new SelectElement(_page.Find(By.Name("matchMethod")));
                    method.SelectByText("Audio only");
                    driver.FindElements(By.Id("languageSummary")).Should().BeEmpty();
                    _page.Find(By.Id("audioSummary")).SendKeys(Keys.Space);
                    _page.Find(By.XPath("//details[@open]//label[normalize-space()='English']//input")).SendKeys(Keys.Space);
                    _page.Find(By.Id("audioSummary")).SendKeys(Keys.Space);
                    Click("Save");
                    WaitForFirstRow("Audio only");
                    Click("Run Now");
                    CheckReport("Audio only", 1, "Keep audio languages", "English");
                    _page.Find(By.CssSelector("tbody a[aria-label='History']")).Click();
                    Click("History Details");
                    _page.Find(By.CssSelector("[role='dialog'] summary")).SendKeys(Keys.Space);
                    _page.Find(By.CssSelector("[role='dialog']")).Text.Should().Contain("could not verify file ownership")
                        .And.NotContain("No preferred audio found").And.NotContain("Title matches");
                    Click("Close");
                    _page.JobsNavIcon.Click();
                    WaitForFirstRow("Audio only");
                    driver.Navigate().Refresh();
                    WaitForFirstRow("Preview only");
                    Click("Edit Job");
                    _page.Find(By.Id("audioSummary")).Text.Should().Be("English");
                    driver.FindElements(By.Id("languageSummary")).Should().BeEmpty();
                    _page.Find(By.Name("confirmEnabled")).SendKeys(Keys.Space);
                    Click("Save");
                    new WebDriverWait(driver, TimeSpan.FromSeconds(10)).Until(d => !d.FindElement(By.CssSelector("tbody tr")).Text.Contains("Preview only"));
                    (await client.DeleteAsync(root.Headers.Location)).EnsureSuccessStatusCode();
                    driver.Navigate().Refresh();
                    WaitForFirstRow("Preview only");
                    Click("Edit Job");
                    _page.Find(By.Name("confirmEnabled")).Enabled.Should().BeFalse();
                    _page.Find(By.CssSelector("button[form='editJob']")).Enabled.Should().BeTrue();
                    Click("Save");
                    _page.Find(By.CssSelector("tbody [aria-label='Edit Job']"));
                    var restoredRoot = await client.PostAsJsonAsync("rootfolder", new { path = temp.FullName });
                    restoredRoot.EnsureSuccessStatusCode();
                    driver.Navigate().Refresh();
                    WaitForFirstRow("Preview only");
                    Click("Edit Job");
                    _page.Find(By.Name("confirmEnabled")).Selected.Should().BeFalse();
                    Click("Delete");
                    _page.Find(By.XPath("//button[normalize-space()='Cancel']/following-sibling::button[normalize-space()='Delete']")).Click();
                    _page.Find(By.XPath("//*[text()='No jobs yet.']"));
                    (await client.DeleteAsync(restoredRoot.Headers.Location)).EnsureSuccessStatusCode();
                }
                finally
                {
                    temp.Delete();
                }

                mode = "empty";
                ConfigureSearch();
                searches.Should().BeEmpty();
                Click("Run Now");
                try
                {
                    _page.Find(By.CssSelector("tbody [aria-label='Running']"));
                    Click("Edit Job");
                    _page.Find(By.Name("name")).SendKeys(Keys.End + " edited");
                    driver.FindElements(By.XPath("//button[normalize-space()='Delete']")).Should().BeEmpty();
                    Click("Save");
                    WaitForFirstRow("Find both edited");
                }
                finally
                {
                    release.TrySetResult();
                }

                _page.Find(By.CssSelector("tbody [aria-label='Ready']"));
                CheckReport("Search submitted", 2, SearchMissingContentJobName);
                searches.Should().BeEquivalentTo("MoviesSearch", "SeasonSearch");
                Click("Edit Job");
                Click("Delete");
                _page.Find(By.XPath("//button[normalize-space()='Cancel']/following-sibling::button[normalize-space()='Delete']")).Click();
                _page.Find(By.XPath("//*[text()='No jobs yet.']"));
                Click("Add Job");
                var selector = _page.Find(By.Name("jobType"));
                new SelectElement(selector).SelectedOption.Text.Should().Be(HashFilenameJobName);
                var editor = _page.Find(By.CssSelector("[role='dialog']"));
                var preview = _page.Find(By.CssSelector("#editJob aside"));
                preview.Text.Should().Contain("32, 40 or 64 hex digits").And.Contain("Sonarr").And.Contain("Radarr");
                preview.Location.X.Should().BeGreaterThan(selector.Location.X + selector.Size.Width);
                editor.Size.Width.Should().BeLessThanOrEqualTo(820);
                editor.Size.Height.Should().BeLessThanOrEqualTo(driver.Manage().Window.Size.Height);
                _page.Find(By.Name("confirmEnabled")).Selected.Should().BeFalse();
                new SelectElement(_page.Find(By.Name("removalMethod"))).Options.Should().HaveCount(3);
                new SelectElement(_page.Find(By.Name("blocklistMethod"))).Options.Should().HaveCount(3);
                _page.Find(By.CssSelector("#editJob summary")).Click();
                Click("Select all");
                Click("Clear");
                _page.Find(By.CssSelector("button[form='editJob']")).Enabled.Should().BeFalse();
                _page.Find(By.XPath("//label[contains(.,'Test Sonarr')]")).Click();
                _page.Find(By.XPath("//label[contains(.,'Test Radarr')]")).Click();
                var interval = _page.Find(By.Name("intervalMinutes"));
                interval.SendKeys("0");
                _page.Find(By.CssSelector("button[form='editJob']")).Enabled.Should().BeFalse();
                interval.SendKeys(Keys.Control + "a" + Keys.Null + "15");
                Click("Save");
                WaitForFirstRow("Every 15 min");
                _page.Find(By.CssSelector("tbody tr")).Size.Height.Should().BeInRange(34, 42);
                _page.Find(By.CssSelector("tr [aria-label='Ready']"));
                Click("Edit Job");
                _page.Find(By.CssSelector("#editJob aside h3")).Text.Should().Be(HashFilenameJobName);
                driver.FindElements(By.CssSelector("#editJob input:checked")).Count.Should().Be(2);
                _page.Find(By.Name("name")).SendKeys(Keys.Control + "a" + Keys.Null + "Review stalled downloads");
                _page.Find(By.Name("intervalMinutes")).SendKeys(Keys.Control + "a" + Keys.Null + Keys.Backspace);
                Click("Save");
                WaitForFirstRow("Manual only");
                Click("Run Now");
                CheckReport(NoMatches, 2, "Review stalled downloads", HashFilenameJobName);
                mode = "partial";
                Click("Run Now");
                CheckReport("No media files matched the queue output path.", 4);
                mode = "failed";
                Click("Run Now");
                CheckReport("The app rejected its credentials.", 6);
                _runner.Restart();
                mode = "empty";
                var jobId = (await client.GetFromJsonAsync<JsonArray>("jobs"))[0]["id"];
                (await client.PostAsync($"jobs/{jobId}/run", null)).EnsureSuccessStatusCode();
                driver.Navigate().Refresh();
                CheckReport(NoMatches, 8);
                Click("Edit Job");
                Click("Delete");
                _page.Find(By.XPath("//button[normalize-space()='Cancel']/following-sibling::button[normalize-space()='Delete']")).Click();
                _page.Find(By.XPath("//*[text()='No jobs yet.']"));
                _page.HistoryNavIcon.Click();
                _page.Find(By.CssSelector("tbody tr[data-result]")).Text.Should().Contain("Removed");
                _page.JobsNavIcon.Click();
            }
            finally
            {
                foreach (var job in (await client.GetFromJsonAsync<JsonArray>("jobs")).Where(j => j["applicationIds"].AsArray().Any(a => (int)a == id)))
                {
                    await client.DeleteAsync($"jobs/{job["id"]}");
                }

                await client.DeleteAsync($"applications/{id}");
                await client.DeleteAsync($"applications/{otherId}");
                driver.Navigate().Refresh();
            }
        }

        [Test]
        public void system_page()
        {
            _page.SystemNavIcon.Click();
            _page.WaitForNoSpinner();

            var imageName = MethodBase.GetCurrentMethod().Name;
            TakeScreenshot(imageName);

            _page.Find(By.CssSelector("div[class*='Health']")).Should().NotBeNull();
        }
    }
}
