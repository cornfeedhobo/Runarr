using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    [TestFixture]
    public class WrongSeriesMatcherFixture
    {
        [TestCase("Star Trek S02E11 Fridays Child 1080p AMZN WEB-DL DDP5 1 H 264-Kitsune.mkv.strm", "Star Trek", 2, 11, "Friday's Child")]
        [TestCase("Total.Drama.Island.S01E03.Drown.Town.Abbey.1080p.AUBC.WEB-DL.mkv.strm", "Total Drama Island", 1, 3, "Drown Town Abbey")]
        public void recognize_release(string leaf, string show, int season, int number, string title)
        {
            var parsed = WrongSeriesMatcher.Parse(leaf);
            parsed.Show.Should().Be(show);
            parsed.Season.Should().Be(season);
            parsed.Number.Should().Be(number);
            WrongSeriesMatcher.Key(parsed.Title).Should().Be(WrongSeriesMatcher.Key(title));
        }

        [Test]
        public void ambiguous_or_mixed_results_never_qualify()
        {
            var first = new ReleasePart("Example", 1, 1, "First");
            var second = new ReleasePart("Example", 1, 2, "Second");
            var show = new ListedShow(new CleanupShow("Example", 2), [first, second]);
            var other = new ListedShow(new CleanupShow("Example", 3), [first]);
            WrongSeriesMatcher.Alternative([show], 1, [first, second]).Should().Be(show.Show);
            WrongSeriesMatcher.Alternative([show, other], 1, [first, second]).Should().BeNull();
            WrongSeriesMatcher.Alternative([show], 2, [first]).Should().BeNull();
            WrongSeriesMatcher.Alternative([show, other with { Show = new CleanupShow("Example", 0) }], 1, [second]).Should().BeNull();
            WrongSeriesMatcher.FitsIntended("First - Another", [new SonarrEpisode(1, 3, 1, 9, "First")]).Should().BeTrue();
            WrongSeriesMatcher.Alternative([other], 1, [first, second]).Should().BeNull();
            WrongSeriesMatcher.FitsIntended("First", [new SonarrEpisode(1, 3, 1, 12, "First / Another")]).Should().BeTrue();
        }

        [TestCase("no title")]
        [TestCase("Show.1080p.WEB.S01E02.Title.720p")]
        [TestCase("Show.S01E02.Title.720p.S01E03.More")]
        [TestCase("Show.S01E02.TBA.720p")]
        [TestCase("Show.S01E01.1080p.WEB.mkv")]
        [TestCase("https://private/path.S01E02.Title.720p")]
        [TestCase("Show.S01E01E02.Title.1080p")]
        public void unproven_release(string title)
        {
            WrongSeriesMatcher.Parse(title).Should().BeNull();
        }
    }
}
