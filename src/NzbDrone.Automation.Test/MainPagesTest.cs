using System;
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
        private const string ScanName = "Find imports with hashed filenames";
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
            _page.Find(By.Name("name")).GetDomProperty("value").Should().Be(ScanName);
            _page.Find(By.CssSelector("#editJob a")).GetDomProperty("href").Should().EndWith("/settings/applications");
            _page.Find(By.CssSelector("button[form='editJob']")).Enabled.Should().BeFalse();
            Click("Cancel");
        }

        private void Click(string label) => _page.Find(By.XPath($"//button[normalize-space()='{label}' or @aria-label='{label}']")).Click();

        private void WaitForJob(string text)
        {
            new WebDriverWait(driver, TimeSpan.FromSeconds(10)).Until(d => d.FindElement(By.CssSelector("tbody tr")).Text.Contains(text));
        }

        private void CheckReport(string expected, int count)
        {
            _page.Find(By.CssSelector("tbody a[aria-label='History']")).Click();
            var wait = new WebDriverWait(driver, TimeSpan.FromSeconds(15));
            wait.Until(d => d.FindElements(By.CssSelector("tbody tr[data-result]")).Count == count);
            Click("History Details");
            wait.Until(d => d.FindElement(By.CssSelector("[role='dialog']")).Text.Contains(expected));
            if (expected != NoMatches)
            {
                _page.Find(By.CssSelector("[role='dialog']")).Text.Should().NotContain(NoMatches);
            }

            Click("Close");
            _page.Find(By.CssSelector("tbody tr[data-result]"));
            driver.Url.Should().Contain("jobId=").And.NotContain("resultId=");
            _page.JobsNavIcon.Click();
            WaitForJob("Manual only");
        }

        private void ConfigureSearch()
        {
            var original = driver.Manage().Window.Size;
            try
            {
                Click("Add Job");
                var type = new SelectElement(_page.Find(By.Name("jobType")));
                type.SelectedOption.Text.Should().Be(ScanName);
                type.SelectByValue("searchMissing");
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
                WaitForJob("Find both");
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
            app.MapGet("/api/v3/system/status", () => Results.Ok(new { version = "9.1.0" }));
            var mode = "empty";
            app.MapGet("/api/v3/queue", () => mode switch
            {
                "empty" => Results.Ok(new { page = 1, pageSize = 100, totalRecords = 0, records = Array.Empty<object>() }),
                "failed" => Results.Unauthorized(),
                _ => Results.Ok(new { page = 1, pageSize = 100, totalRecords = 1, records = new[] { new { id = 1, status = "completed", trackedDownloadState = "importBlocked", downloadId = "pack" } } })
            });
            app.MapGet("/api/v3/manualimport", () => Results.Ok(Array.Empty<object>()));
            var searches = new System.Collections.Concurrent.ConcurrentQueue<string>();
            app.MapGet("/api/v3/wanted/missing", () => Results.Ok(new
            {
                page = 1, pageSize = 100, totalRecords = 1,
                records = new[] { new { id = 42, tmdbId = 12, title = "Movie", monitored = true, isAvailable = true } }
            }));
            app.MapGet("/api/v3/series", () => Results.Ok(new[]
            {
                new
                {
                    id = 81, tvdbId = 99, title = "Show", monitored = true,
                    seasons = new[] { new { seasonNumber = 0, monitored = true, statistics = new { episodeCount = 1, episodeFileCount = 0 } } }
                }
            }));
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            app.MapPost("/api/v3/command", async (HttpContext context) =>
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
                var response = await client.PostAsJsonAsync("applications", new
                {
                    name = "Test " + provider,
                    implementation = provider,
                    configContract = provider + "Settings",
                    fields = new[] { new { name = "baseUrl", value = app.Urls.Single() }, new { name = "apiKey", value = "dummy" } }
                });
                response.EnsureSuccessStatusCode();
                return (int)(await response.Content.ReadFromJsonAsync<JsonNode>())["id"];
            }

            var id = await Connect("Sonarr");
            var otherId = await Connect("Radarr");
            try
            {
                driver.Navigate().Refresh();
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
                    WaitForJob("Find both edited");
                }
                finally
                {
                    release.TrySetResult();
                }

                _page.Find(By.CssSelector("tbody [aria-label='Ready']"));
                CheckReport("Search submitted", 2);
                searches.Should().BeEquivalentTo("MoviesSearch", "SeasonSearch");
                Click("Edit Job");
                Click("Delete");
                _page.Find(By.XPath("//button[normalize-space()='Cancel']/following-sibling::button[normalize-space()='Delete']")).Click();
                _page.Find(By.XPath("//*[text()='No jobs yet.']"));
                Click("Add Job");
                var selector = _page.Find(By.Name("jobType"));
                new SelectElement(selector).SelectedOption.Text.Should().Be(ScanName);
                var editor = _page.Find(By.CssSelector("[role='dialog']"));
                var preview = _page.Find(By.CssSelector("#editJob aside"));
                preview.Text.Should().Contain("32, 40 or 64 hex digits").And.Contain("Sonarr").And.Contain("Radarr");
                preview.Location.X.Should().BeGreaterThan(selector.Location.X + selector.Size.Width);
                editor.Size.Width.Should().BeLessThanOrEqualTo(820);
                editor.Size.Height.Should().BeLessThanOrEqualTo(420);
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
                WaitForJob("Every 15 min");
                _page.Find(By.CssSelector("tbody tr")).Size.Height.Should().BeInRange(34, 42);
                _page.Find(By.CssSelector("tr [aria-label='Ready']"));
                Click("Edit Job");
                _page.Find(By.CssSelector("#editJob aside h3")).Text.Should().Be(ScanName);
                driver.FindElements(By.CssSelector("#editJob input:checked")).Count.Should().Be(2);
                _page.Find(By.Name("intervalMinutes")).SendKeys(Keys.Control + "a" + Keys.Null + Keys.Backspace);
                Click("Save");
                WaitForJob("Manual only");
                Click("Run Now");
                CheckReport(NoMatches, 2);
                mode = "partial";
                Click("Run Now");
                CheckReport("No media files were available to preview.", 4);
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
