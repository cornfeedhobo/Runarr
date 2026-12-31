using System.Linq;
using System.Text.Json;

namespace NzbDrone.Core.Jobs
{
    internal record LanguageField(string Name, JsonElement Value);
    internal record LanguageRule(string Implementation, bool? Negate, bool? Required, LanguageField[] Fields)
    {
        public bool Protects(int score, int selected, int original)
        {
            if (Negate == null || Required == null || Fields == null || Fields.Any(f => string.IsNullOrWhiteSpace(f?.Name)) ||
                Fields.Count(f => f.Name == "value") != 1 || Fields.Count(f => f.Name == "exceptLanguage") != 1)
            {
                throw new ScanException("invalidResponse", SonarrLanguagePreference.Formats);
            }

            var value = Fields.Single(f => f.Name == "value").Value;
            var except = Fields.Single(f => f.Name == "exceptLanguage").Value;
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var id) ||
                except.ValueKind is not (JsonValueKind.True or JsonValueKind.False) || (id != -2 && !SonarrTitleLanguages.Known(id)))
            {
                throw new ScanException("invalidResponse", SonarrLanguagePreference.Formats);
            }

            return SonarrTitleLanguages.Family(id == -2 ? original : id) == SonarrTitleLanguages.Family(selected) &&
                ((score > 0) ^ Negate.Value ^ except.GetBoolean());
        }
    }

    internal record FormatItem(int Format, int? Score);
    internal record QualityProfile(int Id, string Name, FormatItem[] FormatItems);
    internal record ScoredFormat(int Id, string Name, LanguageRule[] Specifications);

    internal record SonarrLanguagePreference(string Profile, string ProtectingFormat, string ProtectingLanguage, string Snapshot)
    {
        public const string Profiles = "Sonarr GET /api/v3/qualityprofile";
        public const string Formats = "Sonarr GET /api/v3/customformat";

        public static SonarrLanguagePreference Check(CleanupSeries show, int[] languages, QualityProfile[] profiles, ScoredFormat[] formats)
        {
            var targets = profiles.Where(p => p?.Id == show.QualityProfileId).ToArray();
            if (!SonarrTitleLanguages.Known(show.OriginalLanguage?.Id ?? 0) || show.QualityProfileId <= 0 || targets.Length != 1 || string.IsNullOrWhiteSpace(targets[0].Name) ||
                targets[0].FormatItems is not { } items || items.Any(i => i?.Score == null || i.Format <= 0) ||
                items.DistinctBy(i => i.Format).Count() != items.Length)
            {
                throw new ScanException("invalidResponse", Profiles);
            }

            string protection = null;
            string protectedLanguage = null;
            var rules = new System.Collections.Generic.List<LanguageRule>();
            foreach (var item in items.Where(i => i.Score != 0).OrderBy(i => i.Format))
            {
                var found = formats.Where(f => f?.Id == item.Format).ToArray();
                if (found.Length != 1 || string.IsNullOrWhiteSpace(found[0].Name) || found[0].Specifications is not { Length: > 0 } specs ||
                    specs.Any(s => string.IsNullOrWhiteSpace(s?.Implementation)))
                {
                    throw new ScanException("invalidResponse", Formats);
                }

                foreach (var rule in specs.Where(s => s.Implementation == "LanguageSpecification"))
                {
                    var match = languages.FirstOrDefault(id => rule.Protects(item.Score.Value, id, show.OriginalLanguage.Id));
                    if (match != 0 && protection == null)
                    {
                        protection = found[0].Name;
                        protectedLanguage = SonarrTitleLanguages.All[match - 1].Name;
                    }

                    rules.Add(rule);
                }
            }

            var snapshot = JsonSerializer.Serialize(new { show.QualityProfileId, Items = items.OrderBy(i => i.Format), rules });
            return new(targets[0].Name, protection, protectedLanguage, snapshot);
        }
    }
}
