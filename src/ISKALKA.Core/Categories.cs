using Microsoft.Data.Sqlite;
namespace Iskalka.Core;

public sealed partial class CatalogStore
{
    private void MigrateCategories(int schema)
    {
        if(schema==1)
        {
            // SQLite online backup, before changing the schema. Never overwrite another backup.
            var path=Path.Combine(DataDirectory,"catalog.pre-0.2.0-"+Guid.NewGuid().ToString("N")+".db");
            using var backup=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Pooling=false}.ToString());
            backup.Open();db.BackupDatabase(backup);
        }
        using var tx=db.BeginTransaction();
        using(var cmd=db.CreateCommand())
        {
            cmd.Transaction=tx;
            cmd.CommandText="""
              CREATE TABLE categories(id INTEGER PRIMARY KEY, name TEXT NOT NULL, parent_id INTEGER REFERENCES categories(id) ON DELETE CASCADE);
              CREATE UNIQUE INDEX category_sibling_name ON categories(COALESCE(parent_id,0),name COLLATE NOCASE);
              ALTER TABLE components ADD COLUMN category_id INTEGER REFERENCES categories(id) ON DELETE SET NULL;
              CREATE INDEX component_category ON components(category_id);
              """;
            cmd.ExecuteNonQuery();
        }
        var legacy=new List<(long Id,string Name)>();
        using(var cmd=db.CreateCommand())
        {
            cmd.Transaction=tx;cmd.CommandText="SELECT id,category FROM components";
            using var rd=cmd.ExecuteReader();while(rd.Read())legacy.Add((rd.GetInt64(0),rd.GetString(1).Trim()));
        }
        var map=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in legacy.Where(x=>x.Name.Length>0))
        {
            if(!map.TryGetValue(item.Name,out var cat)){cat=FindOrCreateLegacy(item.Name,tx);map[item.Name]=cat;}
            Execute(tx,"UPDATE components SET category_id=$cat WHERE id=$id",("$cat",cat),("$id",item.Id));
        }
        Execute(tx,"PRAGMA user_version=2");tx.Commit();
    }
    private int Execute(SqliteTransaction tx,string sql,params (string Name,object? Value)[] parameters)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText=sql;
        foreach(var p in parameters)cmd.Parameters.AddWithValue(p.Name,p.Value??DBNull.Value);
        return cmd.ExecuteNonQuery();
    }
    private IReadOnlyList<Category> Categories(SqliteTransaction? tx)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="SELECT id,name,parent_id FROM categories ORDER BY id";using var rd=cmd.ExecuteReader();
        var result=new List<Category>();while(rd.Read())result.Add(new(rd.GetInt64(0),rd.GetString(1),rd.IsDBNull(2)?null:rd.GetInt64(2)));return result;
    }
    public IReadOnlyList<Category> Categories()=>Categories(null);
    private long InsertCategory(string name,long? parent,SqliteTransaction tx)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO categories(name,parent_id) VALUES($name,$parent) RETURNING id";
        cmd.Parameters.AddWithValue("$name",name);cmd.Parameters.AddWithValue("$parent",(object?)parent??DBNull.Value);
        return Convert.ToInt64(cmd.ExecuteScalar());
    }
    private long FindOrCreateLegacy(string name,SqliteTransaction tx)
    {
        var existing=Categories(tx).FirstOrDefault(c=>c.ParentId==null&&string.Equals(c.Name,name,StringComparison.OrdinalIgnoreCase));
        return existing?.Id??InsertCategory(name,null,tx);
    }
    private static void ValidateCategory(CategoryTree tree,string name,long? parent,long? current=null)
    {
        if(string.IsNullOrWhiteSpace(name))throw new ArgumentException("Укажи название категории.");
        if(parent is long p&&tree.Get(p)==null)throw new ArgumentException("Родительская категория не найдена.");
        if(current is long id&&parent is long dest&&tree.Descendants(id).Contains(dest))throw new ArgumentException("Нельзя переместить категорию в саму себя или её подкатегорию.");
        if(tree.Children(parent).Any(c=>c.Id!=current&&string.Equals(c.Name,name,StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Категория с таким названием уже существует на этом уровне.");
    }
    public long AddCategory(string name,long? parent=null)
    {
        name=name.Trim();using var tx=db.BeginTransaction();ValidateCategory(new(Categories(tx)),name,parent);
        var id=InsertCategory(name,parent,tx);tx.Commit();return id;
    }
    public void RenameCategory(long id,string name)
    {
        name=name.Trim();using var tx=db.BeginTransaction();var tree=new CategoryTree(Categories(tx));var current=tree.Get(id)??throw new ArgumentException("Категория не найдена.");
        ValidateCategory(tree,name,current.ParentId,id);Execute(tx,"UPDATE categories SET name=$name WHERE id=$id",("$name",name),("$id",id));tx.Commit();
    }
    public void MoveCategory(long id,long? parent)=>MoveCategories(new[]{id},parent);
    public void MoveCategories(IEnumerable<long> ids,long? parent)
    {
        using var tx=db.BeginTransaction();var tree=new CategoryTree(Categories(tx));
        var selected=ids.Distinct().ToHashSet();
        if(selected.Any(id=>tree.Get(id)==null)||parent is long p&&tree.Get(p)==null)throw new ArgumentException("Категория не найдена.");
        var roots=tree.TopLevelSelection(selected);
        if(parent is long dest&&roots.Any(id=>tree.Descendants(id).Contains(dest)))
            throw new ArgumentException("Нельзя переместить категорию в саму себя или её подкатегорию.");
        var names=new HashSet<string>(tree.Children(parent).Where(c=>!roots.Contains(c.Id)).Select(c=>c.Name),StringComparer.OrdinalIgnoreCase);
        foreach(var id in roots)
            if(!names.Add(tree.Get(id)!.Name))throw new ArgumentException("На целевом уровне есть одноимённая категория.");
        foreach(var id in roots)Execute(tx,"UPDATE categories SET parent_id=$parent WHERE id=$id",("$parent",parent),("$id",id));
        tx.Commit();
    }
    public void MoveItems(IEnumerable<long> ids,long? category)
    {
        using var tx=db.BeginTransaction();
        if(category is long c&&!Categories(tx).Any(x=>x.Id==c))throw new ArgumentException("Категория не найдена.");
        foreach(var id in ids.Distinct())
            if(Execute(tx,"UPDATE components SET category_id=$cat,category='' WHERE id=$id",("$cat",category),("$id",id))!=1)throw new ArgumentException("Предмет не найден.");
        tx.Commit();
    }
    public void ChangeQuantity(IEnumerable<long> ids,int delta)
    {
        using var tx=db.BeginTransaction();
        foreach(var id in ids.Distinct())
            if(Execute(tx,"UPDATE components SET quantity=quantity+$delta WHERE id=$id AND quantity+$delta BETWEEN 0 AND 2147483647",("$delta",delta),("$id",id))!=1)
                throw new ArgumentException("Нельзя изменить количество: предмет отсутствует или количество выйдет за допустимый диапазон.");
        tx.Commit();
    }
    public void DeleteItems(IEnumerable<long> ids)
    {
        var selected=ids.Distinct().ToHashSet();var toDelete=List().Where(c=>selected.Contains(c.Id)).ToArray();
        using var tx=db.BeginTransaction();
        foreach(var item in toDelete)Execute(tx,"DELETE FROM components WHERE id=$id",("$id",item.Id));
        tx.Commit();foreach(var a in toDelete.SelectMany(c=>c.Attachments))TryDelete(Resolve(a));
    }
    public void DeleteCategory(long id,bool withContents)=>DeleteCategories(new[]{id},withContents);
    public void DeleteCategories(IEnumerable<long> ids,bool withContents)
    {
        var all=Categories();var tree=new CategoryTree(all);var selected=ids.Distinct().ToHashSet();
        if(selected.Any(id=>tree.Get(id)==null))throw new ArgumentException("Категория не найдена.");
        if(selected.Count==0)return;
        var roots=tree.TopLevelSelection(selected);
        var branch=roots.SelectMany(tree.Descendants).ToHashSet();
        var items=withContents?List().Where(c=>c.CategoryId is long cat&&branch.Contains(cat)).ToArray():Array.Empty<Component>();
        using var tx=db.BeginTransaction();
        if(withContents)
            foreach(var item in items)Execute(tx,"DELETE FROM components WHERE id=$id",("$id",item.Id));
        else
        {
            long? SurvivingParent(long? parent)
            {
                while(parent is long id&&selected.Contains(id))parent=tree.Get(id)!.ParentId;
                return parent;
            }
            var survivors=all.Where(c=>!selected.Contains(c.Id)).Select(c=>(Category:c,Parent:SurvivingParent(c.ParentId))).ToArray();
            foreach(var group in survivors.GroupBy(c=>c.Parent))
                if(group.Select(c=>c.Category.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=group.Count())
                    throw new ArgumentException("На верхнем уровне уже есть одноимённая подкатегория. Переименуй или перемести её перед удалением.");
            // Free names held by deleted nodes before promoting any survivors.
            foreach(var id in selected)Execute(tx,"UPDATE categories SET name=$name WHERE id=$id",("$name",Guid.NewGuid().ToString("N")),("$id",id));
            foreach(var id in selected)
                Execute(tx,"UPDATE components SET category_id=$parent,category='' WHERE category_id=$id",("$parent",SurvivingParent(tree.Get(id)!.ParentId)),("$id",id));
            foreach(var c in survivors.Where(c=>c.Parent!=c.Category.ParentId))
                Execute(tx,"UPDATE categories SET parent_id=$parent WHERE id=$id",("$parent",c.Parent),("$id",c.Category.Id));
        }
        // In preserve mode selected nodes separated by surviving ancestors are no longer
        // descendants of the selected root, so explicitly remove every selected node.
        foreach(var id in withContents?roots:selected)Execute(tx,"DELETE FROM categories WHERE id=$id",("$id",id));
        tx.Commit();foreach(var a in items.SelectMany(c=>c.Attachments))TryDelete(Resolve(a));
    }
}
