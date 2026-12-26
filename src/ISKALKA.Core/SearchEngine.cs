using System.Text;
namespace Iskalka.Core;

// Search corpus is normalized once, when the catalog changes, not for each keystroke.
public sealed class SearchIndex
{
    private const string English = "`qwertyuiop[]asdfghjkl;'zxcvbnm,./";
    private const string Russian = "ёйцукенгшщзхъфывапролджэячсмитьбю.";
    private const string Cyrillic = "абвгдежзийклмнопрстуфхцчшщъыьэюяё";
    private static readonly string[] Latin = { "a","b","v","g","d","e","zh","z","i","y","k","l","m","n","o","p","r","s","t","u","f","kh","ts","ch","sh","shch","","y","","e","yu","ya","yo" };
    private readonly Entry[] entries;
    private readonly record struct Field(string Text, int Weight);
    private sealed record Entry(Component Item, Field[] Fields);
    private readonly record struct Variant(string Text, int Penalty);
    public SearchIndex(IEnumerable<Component> source)
    {
        entries = source.Select(c => new Entry(c, new[] {
            new Field(Normalize(c.Marking),100), new Field(Normalize(c.Name),70), new Field(Normalize(c.Category),40),
            new Field(Normalize(c.Location),30), new Field(Normalize(c.Description),20), new Field(Normalize(c.Notes),20),
            new Field(c.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),10),new Field(Normalize(c.Unit),10)
        }.Concat(c.Attachments.Select(a=>new Field(Normalize(a.OriginalName),15))).Concat(c.Attributes.Select(a=>new Field(Normalize(a.Name+" "+a.Value+" "+a.Unit),30))).Where(f=>f.Text.Length>0).ToArray()))
        .OrderBy(x=>x.Item.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Item.Marking,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Item.Id).ToArray();
    }
    private static string Normalize(string s) => s.Trim().Normalize(NormalizationForm.FormKC).ToLowerInvariant().Replace('ё','е');
    private static string Swap(string term,string from,string to) => new(term.Select(c=>{var i=from.IndexOf(c);return i<0?c:to[i];}).ToArray());
    private static string Transliterate(string text)
    {
        var b=new StringBuilder(); foreach(var c in text) {var i=Cyrillic.IndexOf(c); if(i<0)b.Append(c);else b.Append(Latin[i]);} return b.ToString();
    }
    private static Variant[] Variants(string raw)
    {
        // Convert layout BEFORE normalization to preserve the physical ё key.
        var candidates=new[] { new Variant(Normalize(raw),0),new Variant(Normalize(Swap(raw,Russian,English)),1),
            new Variant(Normalize(Swap(raw,English,Russian)),1),new Variant(Normalize(Transliterate(raw)),2) };
        return candidates.Where(x=>x.Text.Length>0).GroupBy(x=>x.Text,StringComparer.Ordinal).Select(g=>g.OrderBy(x=>x.Penalty).First()).ToArray();
    }
    private static int ScoreField(string field,string term,int weight)
    {
        if(field==term) return weight*5;
        int pos=field.IndexOf(term,StringComparison.Ordinal);
        if(pos<0)return 0;
        int best=weight;
        while(pos>=0)
        {
            int end=pos+term.Length;
            if((pos==0||!char.IsLetterOrDigit(field[pos-1]))&&(end==field.Length||!char.IsLetterOrDigit(field[end])))return weight*3;
            if(pos==0||!char.IsLetterOrDigit(field[pos-1]))best=weight*2;
            pos=field.IndexOf(term,pos+1,StringComparison.Ordinal);
        }
        return best;
    }
    public IReadOnlyList<SearchHit> Search(string query)
    {
        var terms=query.ToLowerInvariant().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal).Select(Variants).Where(v=>v.Length>0).ToArray();
        var result=new List<SearchHit>(entries.Length);
        foreach(var entry in entries)
        {
            int score=0; bool missing=false;
            foreach(var variants in terms)
            {
                int best=0;
                foreach(var field in entry.Fields)
                foreach(var v in variants)
                {
                    var match=ScoreField(field.Text,v.Text,field.Weight);
                    if(match>0)best=Math.Max(best,match*10-v.Penalty);
                }
                if(best==0){missing=true;break;} score+=best;
            }
            if(!missing)result.Add(new(entry.Item,score));
        }
        return result.OrderByDescending(x=>x.Score).ToArray(); // stable: ties retain the pre-sorted order
    }
}
public static class SearchEngine
{
    public static IReadOnlyList<SearchHit> Search(IEnumerable<Component> source,string query)=>new SearchIndex(source).Search(query);
}
