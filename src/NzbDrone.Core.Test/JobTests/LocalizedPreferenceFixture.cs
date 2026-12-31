using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Jobs;

namespace NzbDrone.Core.Test.JobTests
{
    [TestFixture]
    public class LocalizedPreferenceFixture
    {
        internal static LanguageRule Rule(int id, bool negate = false, bool except = false) =>
            new("LanguageSpecification", negate, true, [new("value", JsonSerializer.SerializeToElement(id)), new("exceptLanguage", JsonSerializer.SerializeToElement(except))]);

        [TestCase(false, false, 1)]
        [TestCase(true, false, -1)]
        [TestCase(false, true, -1)]
        [TestCase(true, true, 1)]
        public void signs_and_related_languages(bool negate, bool except, int sign)
        {
            var rule = Rule(34, negate, except);
            rule.Protects(sign, 3, 1).Should().BeTrue();
            rule.Protects(-sign, 3, 1).Should().BeFalse();
            Rule(18).Protects(1, 33, 1).Should().BeTrue();
            Rule(-2, true).Protects(-999999, 3, 1).Should().BeFalse();
            Rule(-2, true).Protects(-999999, 3, 34).Should().BeTrue();
        }

        [Test]
        public void a_single_matching_family_protects_even_when_another_rule_opposes_it()
        {
            var show = new CleanupSeries(1, 2, "Series", "/tv", [], OriginalLanguage: new(8), QualityProfileId: 5);
            QualityProfile[] profiles = [new(5, "Default", [new(4, 0), new(3, 1), new(2, -1), new(1, -1)])];
            ScoredFormat[] formats = [new(1, "Penalty", [Rule(8)]), new(2, "Original", [Rule(-2, except: true)]), new(3, "Regional", [Rule(34)]), new(4, "Ignored", [Rule(1)])];
            var result = SonarrLanguagePreference.Check(show, [3, 8, 1], profiles, formats);
            result.ProtectingLanguage.Should().Be("Japanese");
            result.ProtectingFormat.Should().Be("Original");
            SonarrLanguagePreference.Check(show, [1, 3], profiles, formats).ProtectingLanguage.Should().Be("Spanish");
            SonarrLanguagePreference.Check(show, [1], profiles, formats).ProtectingFormat.Should().BeNull();
            formats[2] = formats[2] with { Specifications = [Rule(0)] };
            Assert.Throws<ScanException>(() => SonarrLanguagePreference.Check(show, [8], profiles, formats));
        }

        [Test]
        public void reject_unknown_or_missing_language_fields()
        {
            foreach (var rule in new[] { Rule(-3), Rule(1000), Rule(3) with { Required = null }, Rule(3) with { Fields = [] } })
            {
                Assert.Throws<ScanException>(() => rule.Protects(1, 3, 1));
            }
        }
    }
}
