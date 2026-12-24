using System.Text.RegularExpressions;
namespace Iskalka.Core;

public static class SearchEngine
{
    private const string English = "`qwertyuiop[]asdfghjkl;'zxcvbnm,./";
    private const string Russian = "ёйцукенгшщзхъфывапролджэячсмитьбю.";
    private static string Swap(string term, string from, string to) => new(term.Select(c =>
    { var i = from.IndexOf(c); return i < 0 ? c : to[i]; }).ToArray());
    private static string Normalize(string s) => s.Trim().ToLowerInvariant().Replace('ё', 'е');
    private static IEnumerable<string> Variants(string word) => new[] { word, Swap(word, Russian, English), Swap(word, English, Russian) }.Select(Normalize).Distinct();
    private static int ScoreField(string field, string term, int weight)
    {
        var text = Normalize(field);
        if (text == term) return weight * 5;
        if (Regex.IsMatch(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(term) + @"(?![\p{L}\p{N}])")) return weight * 3;
        return text.Contains(term, StringComparison.Ordinal) ? weight : 0;
    }
    public static IReadOnlyList<SearchHit> Search(IEnumerable<Component> source, string query)
    {
        var terms = Regex.Split(query.Trim().ToLowerInvariant(), @"\s+").Where(s => s.Length > 0).Distinct().ToArray();
        var result = new List<SearchHit>();
        foreach (var item in source)
        {
            var fields = new List<(string text, int weight)> { (item.Marking, 100), (item.Name, 70), (item.Category, 40),
                (item.Location, 30), (item.Description, 20), (item.Notes, 20), (item.Quantity.ToString(), 10) };
            fields.AddRange(item.Attachments.Select(a => (a.OriginalName, 15)));
            var score = 0;
            var missed = false;
            foreach (var term in terms)
            {
                var best = Variants(term).SelectMany(v => fields.Select(f => ScoreField(f.text, v, f.weight))).Max();
                if (best == 0) { missed = true; break; }
                score += best;
            }
            if (!missed) result.Add(new(item, score));
        }
        return result.OrderByDescending(h => h.Score).ThenBy(h => h.Item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(h => h.Item.Marking, StringComparer.CurrentCultureIgnoreCase).ThenBy(h => h.Item.Id).ToArray();
    }
}
