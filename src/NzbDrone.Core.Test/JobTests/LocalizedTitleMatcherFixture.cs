using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    public class LocalizedTitleMatcherFixture
    {
        [TestCase("La.Vída.2.S02E01.I.Have.No.Son", "matched")]
        [TestCase("La_VÍDA_2_S01E03.Uno.-.Dos", "matched")]
        [TestCase("La.Vida.2.S02E01.Title", "outsideScope")]
        [TestCase("La.Vída.20.S01E01.Title", "outsideScope")]
        [TestCase("La.Vída.2.2023.S01E01.Title", "outsideScope")]
        [TestCase("La.Vída.2.S01E01.S02E01", "outsideScope")]
        [TestCase("La.Vída.2.S02E01-E02", "outsideScope")]
        [TestCase("La.Vída.2.S02E01-02", "outsideScope")]
        [TestCase("La.Vída.2.S02E01.E02.Title", "outsideScope")]
        [TestCase("Life.2.S01E01.La.Vída.2", "outsideScope")]
        [TestCase("Alias.S01E01.Title", "outsideScope")]
        public void require_a_unique_translation(string release, string match)
        {
            var show = new CleanupSeries(1, 11, "Life 2", "/tv/life", [new("Alias")], "Life 2", new(1), [new("La Vída 2", new(3))], 7);
            new LocalizedTitleMatcher([show]).Match(release, show, [1]).Match.Should().Be(match);
        }

        [TestCase(3, "wantedTitle")]
        [TestCase(34, "matched")]
        [TestCase(0, "ambiguousLanguage")]
        [TestCase(9999, "ambiguousLanguage")]
        public void keep_exact_title_language_and_fail_closed_for_unknown_ids(int id, string expected)
        {
            var show = new CleanupSeries(1, 11, "Life", "/tv/life", [], "Life", new(1), [new("Vida", new(id))], 7);
            new LocalizedTitleMatcher([show]).Match("Vida.S01E01", show, [3]).Match.Should().Be(expected);
        }

        [Test]
        public void protect_shared_names_languages_and_originals()
        {
            var show = new CleanupSeries(1, 11, "Life", "/tv/life", [], "Life", new(1), [new("Vida", new(3))], 7);
            var other = show with { Id = 2, Title = "Vida (2023)", Translations = [] };
            const string release = "Vida.S01E01.Title";
            new LocalizedTitleMatcher([show, other]).Match(release, show, [1]).Match.Should().Be("sharedTitle");
            foreach (var variant in new[]
            {
                show with { OriginalLanguage = new(34) },
                show with { Translations = [new("Vida", new(3)), new("Vida", new(18))] },
                show with { OriginalTitle = "Vida" },
                show with { OriginalLanguage = null }
            })
            {
                new LocalizedTitleMatcher([variant]).Match(release, variant, [1]).Match.Should().NotBe("matched");
            }
        }
    }
}
