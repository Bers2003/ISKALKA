using Microsoft.Data.Sqlite;
namespace Iskalka.Core;

public sealed partial class CatalogStore : IDisposable
{
    private readonly SqliteConnection db;
    private readonly FileStream instanceLock;
    public string DataDirectory { get; }
    public string AttachmentsDirectory { get; }
    public CatalogStore(string dataDirectory)
    {
        DataDirectory = Path.GetFullPath(dataDirectory);
        Directory.CreateDirectory(DataDirectory);
        AttachmentsDirectory = Path.Combine(DataDirectory, "attachments");
        Directory.CreateDirectory(AttachmentsDirectory);
        instanceLock = new FileStream(Path.Combine(DataDirectory, "catalog.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(DataDirectory, "catalog.db"), ForeignKeys = true, Pooling = false }.ToString());
        try
        {
            db.Open();
            using var version = db.CreateCommand(); version.CommandText = "PRAGMA user_version";
            var schema = Convert.ToInt32(version.ExecuteScalar());
            if (schema > 3) throw new InvalidOperationException("База создана более новой версией ISKALKA.");
            using var init = db.CreateCommand();
            init.CommandText = """
                CREATE TABLE IF NOT EXISTS components (id INTEGER PRIMARY KEY, name TEXT NOT NULL, marking TEXT NOT NULL,
                  category TEXT NOT NULL, quantity INTEGER NOT NULL CHECK(quantity >= 0), location TEXT NOT NULL,
                  description TEXT NOT NULL, notes TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS attachments (id INTEGER PRIMARY KEY, component_id INTEGER NOT NULL REFERENCES components(id) ON DELETE CASCADE,
                  original_name TEXT NOT NULL, stored_name TEXT NOT NULL UNIQUE, is_photo INTEGER NOT NULL CHECK(is_photo IN (0,1)));
                """;
            init.ExecuteNonQuery();
            if(schema<2) MigrateCategories(schema);
            if(schema<3) MigrateInventory(schema);
        }
        catch { db.Dispose(); instanceLock.Dispose(); throw; }
    }
    public IReadOnlyList<Component> List()
    {
        var attachments = new Dictionary<long, List<Attachment>>();
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT id, component_id, original_name, stored_name, is_photo FROM attachments ORDER BY id";
            using var rd = cmd.ExecuteReader();
            while (rd.Read())
            {
                var owner = rd.GetInt64(1);
                if (!attachments.TryGetValue(owner, out var list)) attachments[owner] = list = new();
                list.Add(new(rd.GetInt64(0), rd.GetString(2), rd.GetString(3), rd.GetInt64(4) != 0));
            }
        }
        var items = new List<Component>();
        var tree = new CategoryTree(Categories());
        var locations=new CategoryTree(Locations());var values=ReadAttributeValues();
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "SELECT id,name,marking,category,quantity,location,description,notes,category_id,location_id,quantity_micro,unit FROM components ORDER BY id";
            using var rd = cmd.ExecuteReader();
            while (rd.Read())
            {
                var id = rd.GetInt64(0);
                var categoryId=rd.IsDBNull(8)?(long?)null:rd.GetInt64(8);var locationId=rd.IsDBNull(9)?(long?)null:rd.GetInt64(9);
                items.Add(new Component(id, rd.GetString(1), rd.GetString(2), tree.Path(categoryId), FromMicro(rd.GetInt64(10)), locations.Path(locationId), rd.GetString(6), rd.GetString(7),
                    attachments.TryGetValue(id, out var list) ? list : Array.Empty<Attachment>()){CategoryId=categoryId,LocationId=locationId,Unit=rd.GetString(11),Attributes=values.TryGetValue(id,out var attrs)?attrs:Array.Empty<AttributeValue>()});
            }
        }
        return items;
    }
    public string Resolve(Attachment item)
    {
        if (string.IsNullOrWhiteSpace(item.StoredName) || item.StoredName != Path.GetFileName(item.StoredName) || item.StoredName is "." or ".." || item.StoredName.Contains('\\') || item.StoredName.Contains(':'))
            throw new InvalidDataException("Некорректное имя вложения.");
        return Path.Combine(AttachmentsDirectory, item.StoredName);
    }
    private static void TryDelete(string path) { try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    public long Save(Component item, IReadOnlyList<PendingAttachment> pending, IReadOnlyCollection<long> remove)
    {
        if (string.IsNullOrWhiteSpace(item.Name)) throw new ArgumentException("Укажи название компонента.");
        var micro=ToMicro(item.Quantity,item.Unit);
        var staged = new List<Attachment>();
        var obsolete = new List<Attachment>();
        var committed = false;
        long id = item.Id;
        try
        {
            foreach (var file in pending)
            {
                var ext = Path.GetExtension(file.OriginalName);
                if (ext.Length > 12 || ext.Any(c => !char.IsLetterOrDigit(c) && c != '.')) ext = "";
                var attachment = new Attachment(0, Path.GetFileName(file.OriginalName), Guid.NewGuid().ToString("N") + ext, file.IsPhoto);
                staged.Add(attachment);
                File.Copy(file.SourcePath, Resolve(attachment), false);
            }
            using var tx = db.BeginTransaction();
            var categoryId=item.CategoryId;
            if(categoryId==null&&!string.IsNullOrWhiteSpace(item.Category))categoryId=FindOrCreateLegacy(item.Category.Trim(),tx);
            var locationId=item.LocationId;
            if(locationId==null&&!string.IsNullOrWhiteSpace(item.Location))locationId=FindOrCreateLocation(item.Location.Trim(),tx);
            var before=id==0?null:ReadQuantity(id,tx);
            using (var cmd = db.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = id == 0 ? "INSERT INTO components(name,marking,category,quantity,location,description,notes,category_id,location_id,quantity_micro,unit) VALUES($n,$m,$c,$q,$l,$d,$o,$cat,$loc,$micro,$unit) RETURNING id" :
                    "UPDATE components SET name=$n,marking=$m,category=$c,category_id=$cat,quantity=$q,quantity_micro=$micro,unit=$unit,location_id=$loc,location=$l,description=$d,notes=$o WHERE id=$id RETURNING id";
                if (id != 0) cmd.Parameters.AddWithValue("$id", id);
                cmd.Parameters.AddWithValue("$n", item.Name.Trim()); cmd.Parameters.AddWithValue("$m", item.Marking.Trim());
                cmd.Parameters.AddWithValue("$c", item.Category.Trim()); cmd.Parameters.AddWithValue("$cat",(object?)categoryId??DBNull.Value); cmd.Parameters.AddWithValue("$q", (long)decimal.Truncate(item.Quantity));cmd.Parameters.AddWithValue("$micro",micro);cmd.Parameters.AddWithValue("$unit",item.Unit);cmd.Parameters.AddWithValue("$loc",(object?)locationId??DBNull.Value);
                cmd.Parameters.AddWithValue("$l", item.Location.Trim()); cmd.Parameters.AddWithValue("$d", item.Description.Trim()); cmd.Parameters.AddWithValue("$o", item.Notes.Trim());
                id = Convert.ToInt64(cmd.ExecuteScalar() ?? throw new InvalidOperationException("Карточка не найдена."));
            }
            SaveAttributeValues(id,item.Attributes,tx);
            if(before==null||before.Value.Micro!=micro||before.Value.Unit!=item.Unit)RecordQuantity(id,before,micro,item.Unit,before==null?"Создание":"Редактирование",tx);
            foreach (var aid in remove.Distinct())
            {
                using var cmd = db.CreateCommand(); cmd.Transaction = tx;
                cmd.CommandText = "DELETE FROM attachments WHERE component_id=$id AND id=$a RETURNING id,original_name,stored_name,is_photo";
                cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$a", aid);
                using var rd = cmd.ExecuteReader();
                if (rd.Read()) obsolete.Add(new(rd.GetInt64(0), rd.GetString(1), rd.GetString(2), rd.GetInt64(3) != 0));
            }
            foreach (var file in staged)
            {
                using var cmd = db.CreateCommand(); cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO attachments(component_id,original_name,stored_name,is_photo) VALUES($id,$n,$s,$p)";
                cmd.Parameters.AddWithValue("$id", id); cmd.Parameters.AddWithValue("$n", file.OriginalName);
                cmd.Parameters.AddWithValue("$s", file.StoredName); cmd.Parameters.AddWithValue("$p", file.IsPhoto ? 1 : 0); cmd.ExecuteNonQuery();
            }
            tx.Commit(); committed = true;
        }
        finally { if (!committed) foreach (var file in staged) TryDelete(Resolve(file)); }
        foreach (var file in obsolete) TryDelete(Resolve(file));
        return id;
    }
    public long Duplicate(long id)
    {
        var source = List().Single(c => c.Id == id);
        return Save(source with { Id = 0, Attachments = Array.Empty<Attachment>() },
            source.Attachments.Select(a => new PendingAttachment(Resolve(a), a.OriginalName, a.IsPhoto)).ToArray(), Array.Empty<long>());
    }
    public void Delete(long id)
    {
        var item = List().SingleOrDefault(c => c.Id == id);
        if (item == null) return;
        using var cmd = db.CreateCommand(); cmd.CommandText = "DELETE FROM components WHERE id=$id"; cmd.Parameters.AddWithValue("$id", id); cmd.ExecuteNonQuery();
        foreach (var a in item.Attachments) TryDelete(Resolve(a));
    }
    public void Dispose() { db.Dispose(); instanceLock.Dispose(); }
}
