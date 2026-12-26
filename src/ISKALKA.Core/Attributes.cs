using Microsoft.Data.Sqlite;
using System.Globalization;
namespace Iskalka.Core;
public sealed partial class CatalogStore
{
    public IReadOnlyList<AttributeDefinition> AttributeDefinitions()=>AttributeDefinitions(null);
    private IReadOnlyList<AttributeDefinition> AttributeDefinitions(SqliteTransaction? tx)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="SELECT id,category_id,name,kind,unit,archived FROM attribute_definitions ORDER BY id";using var rd=cmd.ExecuteReader();
        var list=new List<AttributeDefinition>();while(rd.Read())list.Add(new(rd.GetInt64(0),rd.IsDBNull(1)?null:rd.GetInt64(1),rd.GetString(2),rd.GetString(3),rd.GetString(4),rd.GetInt64(5)!=0));return list;
    }
    public IReadOnlyList<AttributeDefinition> InheritedAttributes(long? category)
    {
        var tree=new CategoryTree(Categories());var ancestors=new HashSet<long>();
        while(category is long id&&ancestors.Add(id))category=tree.Get(id)?.ParentId;
        return AttributeDefinitions().Where(a=>!a.Archived&&a.CategoryId is long c&&ancestors.Contains(c)).ToArray();
    }
    public long AddAttribute(long category,string name,string kind,string unit)
    {
        name=name.Trim();unit=unit.Trim();
        if(name.Length==0||kind is not ("text" or "number" or "bool"))throw new ArgumentException("Название и тип характеристики обязательны.");
        using var tx=db.BeginTransaction();
        if(!Categories(tx).Any(c=>c.Id==category))throw new ArgumentException("Категория не найдена.");
        if(AttributeDefinitions(tx).Any(a=>a.CategoryId==category&&!a.Archived&&string.Equals(a.Name,name,StringComparison.OrdinalIgnoreCase)))throw new ArgumentException("Такая характеристика уже есть.");
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO attribute_definitions(category_id,name,kind,unit) VALUES($c,$n,$k,$u) RETURNING id";
        cmd.Parameters.AddWithValue("$c",category);cmd.Parameters.AddWithValue("$n",name);cmd.Parameters.AddWithValue("$k",kind);cmd.Parameters.AddWithValue("$u",kind=="bool"?"":unit);var id=Convert.ToInt64(cmd.ExecuteScalar());tx.Commit();return id;
    }
    public void ArchiveAttribute(long id)
    {
        using var tx=db.BeginTransaction();Execute(tx,"UPDATE attribute_definitions SET archived=1 WHERE id=$id",("$id",id));tx.Commit();
    }
    private Dictionary<long,List<AttributeValue>> ReadAttributeValues()
    {
        using var cmd=db.CreateCommand();cmd.CommandText="SELECT v.component_id,d.id,d.name,d.kind,d.unit,v.value FROM attribute_values v JOIN attribute_definitions d ON d.id=v.definition_id ORDER BY d.id";using var rd=cmd.ExecuteReader();
        var result=new Dictionary<long,List<AttributeValue>>();while(rd.Read())
        {long id=rd.GetInt64(0);if(!result.TryGetValue(id,out var list))result[id]=list=new();list.Add(new(rd.GetInt64(1),rd.GetString(2),rd.GetString(3),rd.GetString(4),rd.GetString(5)));}return result;
    }
    private void SaveAttributeValues(long id,IReadOnlyList<AttributeValue> values,SqliteTransaction tx)
    {
        var defs=AttributeDefinitions(tx).ToDictionary(a=>a.Id);
        Execute(tx,"DELETE FROM attribute_values WHERE component_id=$id",("$id",id));
        foreach(var v in values.Where(v=>!string.IsNullOrWhiteSpace(v.Value)))
        {
            if(!defs.TryGetValue(v.DefinitionId,out var def))throw new ArgumentException("Характеристика не найдена.");
            var value=v.Value.Trim();
            if(def.Kind=="number")
            {
                if(!decimal.TryParse(value.Replace(',','.'),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var number))
                    throw new ArgumentException("Характеристика «"+def.Name+"» должна быть числом.");
                value=number.ToString(CultureInfo.InvariantCulture);
            }
            if(def.Kind=="bool"&&value is not ("Да" or "Нет"))throw new ArgumentException("Выбери Да или Нет.");
            Execute(tx,"INSERT INTO attribute_values(component_id,definition_id,value) VALUES($id,$def,$v)",("$id",id),("$def",def.Id),("$v",value));
        }
    }
}
