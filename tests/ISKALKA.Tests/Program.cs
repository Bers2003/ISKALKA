using Iskalka.Core;
var passed = 0;
void Check(bool ok, string test) { if (!ok) throw new Exception("FAILED: " + test); Console.WriteLine("PASS: " + test); passed++; }
var component = Component.Empty with { Id = 1, Name = "Модуль АЦП", Marking = "ADS1115", Category = "Модули", Quantity = 5, Location = "Шкаф 2", Description = "I2C, 16 бит", Notes = "запас" };
var second = Component.Empty with { Id = 2, Name = "Другой модуль", Marking = "ADS1115B", Description = "ADS1115 I2C" };
var data = new[] { second, component };
Check(SearchEngine.Search(data, "ADS1115").First().Item.Id == 1, "exact marking rank");
Check(SearchEngine.Search(data, "ads111").Count == 2, "case insensitive partial");
Check(SearchEngine.Search(data, "модуль ш2с").Count == 2, "mixed layout I2C");
Check(SearchEngine.Search(data, "vjlkm").Count == 0, "no false substring");
Check(SearchEngine.Search(data, "модуль несуществующее").Count == 0, "all terms required");
Check(SearchEngine.Search(data, "vjlekm").Count == 2, "Latin typed Russian");
Check(SearchEngine.Search(data, "запас шкаф").Single().Item.Id == 1, "cross field search");
Check(SearchEngine.Search(data, "5").Any(x => x.Item.Id == 1), "quantity search");
Check(SearchEngine.Search(data, " ").Count == 2, "empty query");
Check(SearchEngine.Search(data, "несуществующее").Count == 0, "no hits");
var root = Path.Combine(Path.GetTempPath(), "ISKALKA-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var source = Path.Combine(root, "datasheet.pdf"); File.WriteAllText(source, "test document");
    var dbdir = Path.Combine(root, "data");
    long id;
    using (var store = new CatalogStore(dbdir))
    {
        id = store.Save(component with { Id = 0 }, new[] { new PendingAttachment(source, "Datasheet.pdf", false) }, Array.Empty<long>());
        var original = store.List().Single();
        Check(original.Id == id && original.Quantity == 5, "save/read");
        Check(File.ReadAllText(store.Resolve(original.Attachments.Single())) == "test document", "managed attachment copy");
        Check(SearchEngine.Search(store.List(), "datasheet").Count == 1, "attachment filename search");
        File.Delete(source);
        Check(File.Exists(store.Resolve(original.Attachments.Single())), "source independence");
        var copyId = store.Duplicate(id); var duplicate = store.List().Single(c => c.Id == copyId);
        Check(duplicate.Attachments.Single().StoredName != original.Attachments.Single().StoredName, "duplicate independent attachment");
        store.Delete(copyId);
        Check(File.Exists(store.Resolve(original.Attachments.Single())), "delete duplicate not original");
        Check(!File.Exists(store.Resolve(duplicate.Attachments.Single())), "delete cleans managed file");
        var failed = false;
        try { store.Save(original with { Quantity = 9 }, new[] { new PendingAttachment(store.Resolve(original.Attachments.Single()), "valid.pdf", false), new PendingAttachment(source, "missing.pdf", false) }, Array.Empty<long>()); } catch (IOException) { failed = true; }
        Check(failed && store.List().Single().Quantity == 5 && Directory.GetFiles(store.AttachmentsDirectory).Length == 1, "failed copy rolls back and cleans staged attachments");
        store.Save(original with { Quantity = 7 }, Array.Empty<PendingAttachment>(), Array.Empty<long>());
        Check(store.List().Single().Quantity == 7, "update");
        var rejected = false; try { store.Save(original with { Quantity = -1 }, Array.Empty<PendingAttachment>(), Array.Empty<long>()); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "negative quantity validation");
    }
    var moved = Path.Combine(root, "moved"); Directory.Move(dbdir, moved);
    using (var store = new CatalogStore(moved))
    {
        var saved = store.List().Single(); Check(saved.Id == id && saved.Quantity == 7, "portable database reopen");
        var a = saved.Attachments.Single(); Check(File.Exists(store.Resolve(a)), "portable attachment");
        store.Save(saved, Array.Empty<PendingAttachment>(), new[] { a.Id });
        Check(store.List().Single().Attachments.Count == 0 && !File.Exists(store.Resolve(a)), "remove attachment");
        store.Delete(id); Check(store.List().Count == 0, "delete component");
    }
}
finally { Directory.Delete(root, true); }
Console.WriteLine($"{passed} tests passed.");
