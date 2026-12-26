using Microsoft.Data.Sqlite;
using System.Globalization;
namespace Iskalka.Core;

public sealed partial class CatalogStore
{
    public static readonly string[] Units={"шт.","м","см","мм","кг","г","л","мл","м²","м³","компл.","упак.","пара"};
    private const long Scale=1_000_000;
    private static decimal FromMicro(long micro)=>micro/(decimal)Scale;
    private static long ToMicro(decimal quantity,string unit)
    {
        if(!Units.Contains(unit))throw new ArgumentException("Выбери единицу измерения.");
        if(quantity<0||quantity>int.MaxValue||decimal.Round(quantity,6)!=quantity)throw new ArgumentException("Количество: от 0 до 2147483647, не более 6 знаков после запятой.");
        if((unit is "шт." or "компл." or "упак." or "пара")&&decimal.Truncate(quantity)!=quantity)throw new ArgumentException("Для этой единицы количество должно быть целым.");
        return (long)(quantity*Scale);
    }
    private void MigrateInventory(int originalSchema)
    {
        if(originalSchema!=0)
        {
            var path=Path.Combine(DataDirectory,"catalog.pre-0.3.0-"+Guid.NewGuid().ToString("N")+".db");
            using var backup=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Pooling=false}.ToString());
            backup.Open();db.BackupDatabase(backup);
        }
        using var tx=db.BeginTransaction();
        Execute(tx,"""
            CREATE TABLE locations(id INTEGER PRIMARY KEY,name TEXT NOT NULL,parent_id INTEGER REFERENCES locations(id) ON DELETE CASCADE);
            CREATE UNIQUE INDEX location_sibling_name ON locations(COALESCE(parent_id,0),name COLLATE NOCASE);
            ALTER TABLE components ADD COLUMN location_id INTEGER REFERENCES locations(id) ON DELETE SET NULL;
            CREATE INDEX component_location ON components(location_id);
            ALTER TABLE components ADD COLUMN quantity_micro INTEGER NOT NULL DEFAULT 0 CHECK(quantity_micro>=0);
            ALTER TABLE components ADD COLUMN unit TEXT NOT NULL DEFAULT 'шт.';
            UPDATE components SET quantity_micro=quantity*1000000;
            CREATE TABLE quantity_history(id INTEGER PRIMARY KEY,component_id INTEGER NOT NULL REFERENCES components(id) ON DELETE CASCADE,
                at TEXT NOT NULL,before_micro INTEGER,before_unit TEXT,after_micro INTEGER NOT NULL,after_unit TEXT NOT NULL,reason TEXT NOT NULL);
            CREATE INDEX quantity_history_owner ON quantity_history(component_id,id);
            CREATE TABLE attribute_definitions(id INTEGER PRIMARY KEY,category_id INTEGER REFERENCES categories(id) ON DELETE SET NULL,
                name TEXT NOT NULL,kind TEXT NOT NULL CHECK(kind IN('text','number','bool')),unit TEXT NOT NULL,archived INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE attribute_values(component_id INTEGER NOT NULL REFERENCES components(id) ON DELETE CASCADE,
                definition_id INTEGER NOT NULL REFERENCES attribute_definitions(id),value TEXT NOT NULL,PRIMARY KEY(component_id,definition_id));
            """);
        var legacy=new List<(long Id,string Location,long Micro,string Unit)>();
        using(var cmd=db.CreateCommand())
        {
            cmd.Transaction=tx;cmd.CommandText="SELECT id,location,quantity_micro,unit FROM components";
            using var rd=cmd.ExecuteReader();while(rd.Read())legacy.Add((rd.GetInt64(0),rd.GetString(1).Trim(),rd.GetInt64(2),rd.GetString(3)));
        }
        var map=new Dictionary<string,long>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in legacy)
        {
            if(item.Location.Length>0)
            {
                if(!map.TryGetValue(item.Location,out var id)){id=FindOrCreateLocation(item.Location,tx);map[item.Location]=id;}
                Execute(tx,"UPDATE components SET location_id=$loc WHERE id=$id",("$loc",id),("$id",item.Id));
            }
            RecordQuantity(item.Id,null,item.Micro,item.Unit,"Перенос старой базы",tx);
        }
        Execute(tx,"PRAGMA user_version=3");tx.Commit();
    }
    private IReadOnlyList<Category> Locations(SqliteTransaction? tx)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="SELECT id,name,parent_id FROM locations ORDER BY id";using var rd=cmd.ExecuteReader();
        var result=new List<Category>();while(rd.Read())result.Add(new(rd.GetInt64(0),rd.GetString(1),rd.IsDBNull(2)?null:rd.GetInt64(2)));return result;
    }
    public IReadOnlyList<Category> Locations()=>Locations(null);
    private long InsertLocation(string name,long? parent,SqliteTransaction tx)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO locations(name,parent_id) VALUES($name,$parent) RETURNING id";
        cmd.Parameters.AddWithValue("$name",name);cmd.Parameters.AddWithValue("$parent",(object?)parent??DBNull.Value);return Convert.ToInt64(cmd.ExecuteScalar());
    }
    private long FindOrCreateLocation(string name,SqliteTransaction tx)=>Locations(tx).FirstOrDefault(c=>c.ParentId==null&&string.Equals(c.Name,name,StringComparison.OrdinalIgnoreCase))?.Id??InsertLocation(name,null,tx);
    public long AddLocation(string name,long? parent=null)
    {
        name=name.Trim();using var tx=db.BeginTransaction();ValidateCategory(new(Locations(tx)),name,parent);
        var id=InsertLocation(name,parent,tx);tx.Commit();return id;
    }
    public void RenameLocation(long id,string name)
    {
        name=name.Trim();using var tx=db.BeginTransaction();var tree=new CategoryTree(Locations(tx));var current=tree.Get(id)??throw new ArgumentException("Место не найдено.");
        ValidateCategory(tree,name,current.ParentId,id);Execute(tx,"UPDATE locations SET name=$name WHERE id=$id",("$name",name),("$id",id));tx.Commit();
    }
    public void MoveLocations(IEnumerable<long> ids,long? parent)
    {
        using var tx=db.BeginTransaction();var tree=new CategoryTree(Locations(tx));var selected=ids.Distinct().ToHashSet();
        if(selected.Any(id=>tree.Get(id)==null)||parent is long p&&tree.Get(p)==null)throw new ArgumentException("Место не найдено.");
        var roots=tree.TopLevelSelection(selected);
        if(parent is long dest&&roots.Any(id=>tree.Descendants(id).Contains(dest)))throw new ArgumentException("Нельзя перемещать место внутрь себя.");
        var names=new HashSet<string>(tree.Children(parent).Where(c=>!roots.Contains(c.Id)).Select(c=>c.Name),StringComparer.OrdinalIgnoreCase);
        foreach(var id in roots)if(!names.Add(tree.Get(id)!.Name))throw new ArgumentException("На целевом уровне есть одноимённое место.");
        foreach(var id in roots)Execute(tx,"UPDATE locations SET parent_id=$parent WHERE id=$id",("$parent",parent),("$id",id));tx.Commit();
    }
    public void MoveItemsToLocation(IEnumerable<long> ids,long? location)
    {
        using var tx=db.BeginTransaction();if(location is long l&&!Locations(tx).Any(x=>x.Id==l))throw new ArgumentException("Место не найдено.");
        foreach(var id in ids.Distinct())if(Execute(tx,"UPDATE components SET location_id=$loc,location='' WHERE id=$id",("$loc",location),("$id",id))!=1)throw new ArgumentException("Предмет не найден.");
        tx.Commit();
    }
    public void DeleteLocations(IEnumerable<long> ids)
    {
        using var tx=db.BeginTransaction();var all=Locations(tx);var tree=new CategoryTree(all);var selected=ids.Distinct().ToHashSet();
        if(selected.Any(id=>tree.Get(id)==null))throw new ArgumentException("Место не найдено.");
        long? Parent(long? p){while(p is long id&&selected.Contains(id))p=tree.Get(id)!.ParentId;return p;}
        var survivors=all.Where(c=>!selected.Contains(c.Id)).Select(c=>(Node:c,Parent:Parent(c.ParentId))).ToArray();
        foreach(var group in survivors.GroupBy(c=>c.Parent))
            if(group.Select(c=>c.Node.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=group.Count())throw new ArgumentException("Конфликт имён мест хранения. Переименуй их перед удалением.");
        foreach(var id in selected)Execute(tx,"UPDATE locations SET name=$name WHERE id=$id",("$name",Guid.NewGuid().ToString("N")),("$id",id));
        foreach(var id in selected)Execute(tx,"UPDATE components SET location_id=$p,location='' WHERE location_id=$id",("$p",Parent(tree.Get(id)!.ParentId)),("$id",id));
        foreach(var c in survivors.Where(c=>c.Node.ParentId!=c.Parent))Execute(tx,"UPDATE locations SET parent_id=$p WHERE id=$id",("$p",c.Parent),("$id",c.Node.Id));
        foreach(var id in selected)Execute(tx,"DELETE FROM locations WHERE id=$id",("$id",id));tx.Commit();
    }
    private (long Micro,string Unit)? ReadQuantity(long id,SqliteTransaction tx)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="SELECT quantity_micro,unit FROM components WHERE id=$id";cmd.Parameters.AddWithValue("$id",id);
        using var rd=cmd.ExecuteReader();return rd.Read()?(rd.GetInt64(0),rd.GetString(1)):null;
    }
    private void RecordQuantity(long id,(long Micro,string Unit)? before,long micro,string unit,string reason,SqliteTransaction tx)=>
        Execute(tx,"INSERT INTO quantity_history(component_id,at,before_micro,before_unit,after_micro,after_unit,reason) VALUES($id,$at,$before,$bu,$after,$au,$reason)",
            ("$id",id),("$at",DateTimeOffset.UtcNow.ToString("O",CultureInfo.InvariantCulture)),("$before",before?.Micro),("$bu",before?.Unit),("$after",micro),("$au",unit),("$reason",reason));
    public void ChangeQuantity(IEnumerable<long> ids,decimal delta)
    {
        using var tx=db.BeginTransaction();
        foreach(var id in ids.Distinct())
        {
            var before=ReadQuantity(id,tx)??throw new ArgumentException("Предмет не найден.");
            var value=FromMicro(before.Micro)+delta;var micro=ToMicro(value,before.Unit);
            if(micro==before.Micro)continue;
            Execute(tx,"UPDATE components SET quantity_micro=$q,quantity=$legacy WHERE id=$id",("$q",micro),("$legacy",(long)decimal.Truncate(value)),("$id",id));
            RecordQuantity(id,before,micro,before.Unit,delta>0?"Приход":"Расход",tx);
        }
        tx.Commit();
    }
    public IReadOnlyList<QuantityChange> QuantityHistory(long id)
    {
        using var cmd=db.CreateCommand();cmd.CommandText="SELECT at,before_micro,before_unit,after_micro,after_unit,reason FROM quantity_history WHERE component_id=$id ORDER BY id DESC";cmd.Parameters.AddWithValue("$id",id);
        using var rd=cmd.ExecuteReader();var list=new List<QuantityChange>();
        while(rd.Read())list.Add(new(DateTimeOffset.Parse(rd.GetString(0),CultureInfo.InvariantCulture),rd.IsDBNull(1)?null:FromMicro(rd.GetInt64(1)),rd.IsDBNull(2)?null:rd.GetString(2),FromMicro(rd.GetInt64(3)),rd.GetString(4),rd.GetString(5)));
        return list;
    }
}
