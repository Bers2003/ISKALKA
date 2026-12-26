namespace Iskalka.Core;

public sealed class CategoryTree
{
    private readonly Dictionary<long,Category> byId;
    private readonly ILookup<long?,Category> children;
    public CategoryTree(IEnumerable<Category> categories)
    {
        byId=categories.ToDictionary(c=>c.Id);
        children=byId.Values.OrderBy(c=>c.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(c=>c.Id).ToLookup(c=>c.ParentId);
    }
    public Category? Get(long id)=>byId.GetValueOrDefault(id);
    public IEnumerable<Category> Children(long? parent)=>children[parent];
    public string Path(long? id)
    {
        var names=new Stack<string>();var seen=new HashSet<long>();
        while(id is long value&&byId.TryGetValue(value,out var c)&&seen.Add(value)){names.Push(c.Name);id=c.ParentId;}
        return string.Join(" / ",names);
    }
    public HashSet<long> Descendants(long id)
    {
        var result=new HashSet<long>();var pending=new Stack<long>();pending.Push(id);
        while(pending.TryPop(out var next))if(result.Add(next))foreach(var child in Children(next))pending.Push(child.Id);
        return result;
    }
    public HashSet<long> TopLevelSelection(IEnumerable<long> ids)
    {
        var selected=ids.ToHashSet();var result=new HashSet<long>();
        foreach(var id in selected)
        {
            if(Get(id)==null)continue;bool nested=false;
            for(var parent=Get(id)?.ParentId;parent is long p;parent=Get(p)?.ParentId)
                if(selected.Contains(p)){nested=true;break;}
            if(!nested)result.Add(id);
        }
        return result;
    }
    public IEnumerable<Category> Ordered()
    {
        var pending=new Stack<Category>(Children(null).Reverse());var seen=new HashSet<long>();
        while(pending.TryPop(out var c))if(seen.Add(c.Id)){yield return c;foreach(var child in Children(c.Id).Reverse())pending.Push(child);}
    }
}
