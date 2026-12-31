using System.Linq;

namespace NzbDrone.Core.Jobs
{
    internal static class SonarrTitleLanguages
    {
        // Sonarr's concrete language IDs, excluding Unknown and Original.
        public static readonly TitleLanguage[] All = (
            "English|French|Spanish|German|Italian|Danish|Dutch|Japanese|Icelandic|Chinese|Russian|Polish|Vietnamese|Swedish|" +
            "Norwegian|Finnish|Turkish|Portuguese|Flemish|Greek|Korean|Hungarian|Hebrew|Lithuanian|Czech|Arabic|Hindi|" +
            "Bulgarian|Malayalam|Ukrainian|Slovak|Thai|Portuguese (Brazil)|Spanish (Latino)|Romanian|Latvian|Persian|" +
            "Catalan|Croatian|Serbian|Bosnian|Estonian|Tamil|Indonesian|Macedonian|Slovenian|Azerbaijani|Uzbek|Malay|Urdu|" +
            "Romansh|Georgian|Irish").Split('|').Select((name, index) => new TitleLanguage(index + 1, name)).ToArray();

        public static bool Known(int id) => id > 0 && id <= All.Length;

        public static int Family(int id) => id switch
        {
            34 => 3,
            33 => 18,
            _ => id
        };
    }
}
