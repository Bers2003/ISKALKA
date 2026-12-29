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
    private readonly Dictionary<int,string[]> vocabulary;
    private readonly record struct Field(string Text, int Weight, string[] Words);
    // Deliberately conservative aliases: a drill isn't necessarily a drill-driver,
    // and similar part numbers must not be interpreted as interchangeable parts.
    private static readonly Dictionary<string,string[]> Aliases=BuildAliases();
    private const int MinimumFuzzyLength=5,MaximumFuzzyLength=40;
    private sealed record QueryTerm(Variant[] Direct,HashSet<string> Synonyms,Dictionary<string,int> Fuzzy);
    private sealed record Entry(Component Item, Field[] Fields);
    private readonly record struct Variant(string Text, int Penalty);
    public SearchIndex(IEnumerable<Component> source)
    {
        entries = source.Select(c => new Entry(c, new[] {
            MakeField(c.Marking,100), MakeField(c.Name,70), MakeField(c.Category,40),
            MakeField(c.Location,30), MakeField(c.Description,20), MakeField(c.Notes,20),
            MakeField(c.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),10),MakeField(c.Unit,10)
        }.Concat(c.Attachments.Select(a=>MakeField(a.OriginalName,15))).Concat(c.Attributes.Select(a=>MakeField(a.Name+" "+a.Value+" "+a.Unit,30))).Where(f=>f.Text.Length>0).ToArray()))
        .OrderBy(x=>x.Item.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Item.Marking,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Item.Id).ToArray();
        // Compare an approximate query to each distinct dictionary word only once, not every item and field.
        vocabulary=entries.SelectMany(e=>e.Fields).Where(f=>f.Weight!=100).SelectMany(f=>f.Words)
            .Where(IsFuzzyWord).Distinct(StringComparer.Ordinal).GroupBy(w=>w.Length).ToDictionary(g=>g.Key,g=>g.ToArray());
    }
    private static Field MakeField(string raw,int weight)
    {
        var text=Normalize(raw);return new(text,weight,Words(text).Distinct(StringComparer.Ordinal).ToArray());
    }
    private static IEnumerable<string> Words(string text)
    {
        int start=-1;
        for(int i=0;i<text.Length;i++)
        {
            if(char.IsLetterOrDigit(text[i])){if(start<0)start=i;}
            else if(start>=0){yield return text[start..i];start=-1;}
        }
        if(start>=0)yield return text[start..];
    }
    private static bool IsFuzzyWord(string text)=>text.Length>=MinimumFuzzyLength&&text.Length<=MaximumFuzzyLength&&text.All(char.IsLetter);
    private static Dictionary<string,string[]> BuildAliases()
    {
        string[][] groups={
            new[]{"шуруповерт","шуруповёрт","шурик","шуруповерты","шуруповёрты","шурики"},
            new[]{"перфоратор","перф","перфораторы"},
            new[]{"болгарка","ушм","болгарки"},
            new[]{"конденсатор","кондер","кондёр","конденсаторы","кондеры","кондёры"},
            new[]{"резистор","резисторы","резюк","резюки"},
            new[]{"паяльник","паяльники"},
            new[]{"пинцет","пинцеты"},
            new[]{"аккумулятор","аккум","аккумуляторы","аккумы","акб"},
            new[]{"редуктор","редукторы"},
            new[]{"подшипник","подшипники"},
            new[]{"светодиод","светодиоды"}
        };
        var map=new Dictionary<string,string[]>(StringComparer.Ordinal);
        foreach(var group in groups)
        {
            var words=group.Select(Normalize).Distinct(StringComparer.Ordinal).ToArray();
            foreach(var word in words)map[word]=words.Where(w=>w!=word).ToArray();
        }
        return map;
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
    // Optimal string alignment distance: insertion, deletion, substitution, adjacent transposition.
    // The maximum word length makes the stack buffers bounded.
    private static int Distance(string a,string b)
    {
        Span<int> older=stackalloc int[b.Length+1];Span<int> previous=stackalloc int[b.Length+1];Span<int> current=stackalloc int[b.Length+1];
        for(int j=0;j<=b.Length;j++)previous[j]=j;
        for(int i=1;i<=a.Length;i++)
        {
            current[0]=i;
            for(int j=1;j<=b.Length;j++)
            {
                current[j]=Math.Min(Math.Min(previous[j]+1,current[j-1]+1),previous[j-1]+(a[i-1]==b[j-1]?0:1));
                if(i>1&&j>1&&a[i-1]==b[j-2]&&a[i-2]==b[j-1])current[j]=Math.Min(current[j],older[j-2]+1);
            }
            var buffer=older;older=previous;previous=current;current=buffer;
        }
        return previous[b.Length];
    }
    private QueryTerm PrepareTerm(string raw)
    {
        var direct=Variants(raw);
        var synonyms=new HashSet<string>(StringComparer.Ordinal);
        foreach(var v in direct)if(Aliases.TryGetValue(v.Text,out var matches))synonyms.UnionWith(matches);
        synonyms.ExceptWith(direct.Select(v=>v.Text));
        var fuzzy=new Dictionary<string,int>(StringComparer.Ordinal);
        // Fuzzy matching is intentionally not combined with a keyboard-layout guess.
        // Transliteration of a Cyrillic word is supported; numeric and mixed part codes are strict.
        foreach(var q in new[]{Normalize(raw),Normalize(Transliterate(raw))}.Distinct(StringComparer.Ordinal).Where(IsFuzzyWord))
        {
            int limit=q.Length>=8?2:1;
            for(int length=Math.Max(MinimumFuzzyLength,q.Length-limit);length<=Math.Min(MaximumFuzzyLength,q.Length+limit);length++)
            {
                if(!vocabulary.TryGetValue(length,out var words))continue;
                foreach(var word in words)
                {
                    if(direct.Any(v=>v.Text==word)||synonyms.Contains(word))continue;
                    var distance=Distance(q,word);
                    if(distance>0&&distance<=limit&&(!fuzzy.TryGetValue(word,out var old)||old>distance))fuzzy[word]=distance;
                }
            }
        }
        return new(direct,synonyms,fuzzy);
    }
    public IReadOnlyList<SearchHit> Search(string query)
    {
        var terms=query.ToLowerInvariant().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal).Select(PrepareTerm).Where(v=>v.Direct.Length>0).ToArray();
        var result=new List<SearchHit>(entries.Length);
        foreach(var entry in entries)
        {
            int score=0; bool missing=false;
            foreach(var term in terms)
            {
                int best=0;
                foreach(var field in entry.Fields)
                foreach(var v in term.Direct)
                {
                    var match=ScoreField(field.Text,v.Text,field.Weight);
                    if(match>0)best=Math.Max(best,10000+match*10-v.Penalty);
                }
                // Never let an inferred synonym or approximate word outrank a literal hit for this query term.
                if(best==0&&(term.Synonyms.Count>0||term.Fuzzy.Count>0))
                    foreach(var field in entry.Fields.Where(f=>f.Weight!=100))
                    foreach(var word in field.Words)
                    {
                        if(term.Synonyms.Contains(word))best=Math.Max(best,4000+field.Weight*10);
                        else if(term.Fuzzy.TryGetValue(word,out int distance))best=Math.Max(best,1000+field.Weight*10+(3-distance)*10);
                    }
                if(best==0){missing=true;break;}score+=best;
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
