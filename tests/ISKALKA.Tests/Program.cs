using Iskalka.Core;
using Microsoft.Data.Sqlite;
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
var catalog=new[] {
    Component.Empty with {Id=11,Name="Плата Arduino Mega ADK",Marking="ATmega2560"},
    Component.Empty with {Id=12,Name="Графический дисплей Nokia 5110",Description="Контроллер PCD8544; 84×48 SPI"},
    Component.Empty with {Id=13,Name="Контроллер PWM",Description="I²C"},
    Component.Empty with {Id=14,Name="Arduino Nano",Marking="JY-MCU"}
};
var index=new SearchIndex(catalog);
foreach(var query in new[]{"а","ар","ард","арду","ардуи","ардуин","ардуино"})
    Check(index.Search(query).Any(h=>h.Item.Id==11),"Russian Arduino prefix: "+query);
Check(index.Search("PCD8544").Single().Item.Id==12,"description PCD8544");
Check(index.Search("i2c").Single().Item.Id==13,"normalized superscript I²C");
Check(index.Search("ш2с").Single().Item.Id==13,"layout correction + normalized I²C");
Check(index.Search("ардуино").Select(h=>h.Item.Id).Order().SequenceEqual(new long[]{11,14}),"Arduino transliteration");
// v0.4.1.1: conservative synonyms and edit-distance correction, with literal results ranked first.
var workshopIndex=new SearchIndex(new[]{
    Component.Empty with{Id=20,Name="Шуруповёрт",Marking="DDF485",Description="Аккумуляторный",Location="Ящик"},
    Component.Empty with{Id=21,Name="Шурик",Location="Полка"},
    Component.Empty with{Id=22,Name="Дрель",Marking="DDF486"},
    Component.Empty with{Id=23,Name="Мультиметр"},
    Component.Empty with{Id=24,Name="Мултиметр"},
    Component.Empty with{Id=25,Name="Конденсатор",Description="Электролитический"},
    Component.Empty with{Id=26,Name="Болгарка",Location="Ящик"},
    Component.Empty with{Id=27,Name="Arduino Mega",Marking="ADS1115"},
    Component.Empty with{Id=28,Name="Дисплей",Marking="ADS1116"},
    Component.Empty with{Id=29,Name="Запасной инструмент",Notes="шурик"}
});
Check(workshopIndex.Search("шурик").Select(h=>h.Item.Id).SequenceEqual(new long[]{21,29,20}),"literal name and note outrank synonym");
Check(workshopIndex.Search("шуруповерт").Any(h=>h.Item.Id==21),"aliases bidirectional and normalized yo");
Check(workshopIndex.Search("шурик ящик").Single().Item.Id==20,"synonym with second field");
Check(workshopIndex.Search("дрель").Single().Item.Id==22,"do not conflate distinct tools");
Check(workshopIndex.Search("ушм").Single().Item.Id==26,"short exact alias");
Check(workshopIndex.Search("кондёр").Single().Item.Id==25,"electronics colloquial synonym");
Check(workshopIndex.Search("мультиметр").First().Item.Id==23,"literal word above fuzzy");
Check(workshopIndex.Search("мултмиетр").Any(h=>h.Item.Id==23),"two edits for longer word");
Check(workshopIndex.Search("ардунИо").Any(h=>h.Item.Id==27),"Cyrillic typo with transliteration");
Check(workshopIndex.Search("ardunio").Single().Item.Id==27,"adjacent transposition");
Check(workshopIndex.Search("arduno").Single().Item.Id==27,"missing letter");
Check(workshopIndex.Search("arduiino").Single().Item.Id==27,"extra letter");
Check(workshopIndex.Search("ardvino").Single().Item.Id==27,"substituted letter");
Check(workshopIndex.Search("ADS1115").Single().Item.Id==27&&workshopIndex.Search("ADS1116").Single().Item.Id==28&&workshopIndex.Search("ADS1117").Count==0,"part markings never fuzzy");
Check(workshopIndex.Search("шурик несуществующее").Count==0,"all terms still required");
Check(workshopIndex.Search("ardx").Count==0,"short terms remain strict");
var large=Enumerable.Range(1,10000).Select(i=>catalog[i%catalog.Length] with {Id=i}).ToArray();
var largeIndex=new SearchIndex(large);
var sw=System.Diagnostics.Stopwatch.StartNew();
foreach(var query in new[]{"а","ар","ард","арду","ардуино","PCD8544","I2C","ш2с","", "Nokia", "ardunio", "ардунио"})
    _=largeIndex.Search(query);
sw.Stop();Console.WriteLine($"Search benchmark: 12 queries / 10,000 rows: {sw.Elapsed.TotalMilliseconds:F1} ms");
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
    // Category changes and migration are tested on isolated databases, never on a user's inventory.
    var legacyDir=Path.Combine(root,"legacy");Directory.CreateDirectory(legacyDir);Directory.CreateDirectory(Path.Combine(legacyDir,"attachments"));
    File.WriteAllText(Path.Combine(legacyDir,"attachments","existing.pdf"),"legacy attachment");
    using(var old=new SqliteConnection("Data Source="+Path.Combine(legacyDir,"catalog.db")+";Pooling=False"))
    {
        old.Open();using var cmd=old.CreateCommand();cmd.CommandText="""
            CREATE TABLE components(id INTEGER PRIMARY KEY,name TEXT NOT NULL,marking TEXT NOT NULL,category TEXT NOT NULL,quantity INTEGER NOT NULL CHECK(quantity>=0),location TEXT NOT NULL,description TEXT NOT NULL,notes TEXT NOT NULL);
            CREATE TABLE attachments(id INTEGER PRIMARY KEY,component_id INTEGER NOT NULL REFERENCES components(id) ON DELETE CASCADE,original_name TEXT NOT NULL,stored_name TEXT NOT NULL UNIQUE,is_photo INTEGER NOT NULL);
            INSERT INTO components VALUES(1,'Модуль','A','Электроника',3,'Шкаф','I2C','заметка'),(2,'Инструмент','','электроника',1,'','',''),(3,'Без категории','','',2,'','','');
            INSERT INTO attachments VALUES(1,1,'original.pdf','existing.pdf',0);
            PRAGMA user_version=1;
            """;cmd.ExecuteNonQuery();
    }
    using(var migrated=new CatalogStore(legacyDir))
    {
        var original=migrated.List().Single(x=>x.Id==1);var electronics=original.CategoryId!.Value;
        Check(migrated.Categories().Count==1&&migrated.List().Single(x=>x.Id==2).CategoryId==electronics&&migrated.List().Single(x=>x.Id==3).CategoryId==null,"legacy categorization case-insensitive, uncategorized preserved");
        Check(original.LocationId!=null&&original.Location=="Шкаф"&&original.Unit=="шт."&&migrated.QuantityHistory(1).Single().Reason=="Перенос старой базы","legacy location, quantity and history migration");
        Check(original.Quantity==3&&original.Notes=="заметка"&&File.ReadAllText(migrated.Resolve(original.Attachments.Single()))=="legacy attachment","legacy fields and attachments preserved");
        var backup=Directory.GetFiles(legacyDir,"catalog.pre-0.2.0-*.db").Single();
        using(var old=new SqliteConnection("Data Source="+backup+";Mode=ReadOnly;Pooling=False"))
        {old.Open();using var cmd=old.CreateCommand();cmd.CommandText="PRAGMA user_version";Check(Convert.ToInt32(cmd.ExecuteScalar())==1,"pre-migration SQLite backup");}
        var sensors=migrated.AddCategory("Датчики",electronics);var tools=migrated.AddCategory("Инструменты");
        migrated.MoveItems(new long[]{1,2},sensors);
        Check(migrated.List().Count(x=>x.CategoryId==sensors)==2&&migrated.List().Single(x=>x.Id==1).Category=="Электроника / Датчики","atomic multi-item move and path");
        Check(SearchEngine.Search(migrated.List(),"Датчики").Count==2,"category path searchable");
        migrated.RenameCategory(sensors,"Модули");migrated.MoveCategory(sensors,tools);
        Check(migrated.List().Single(x=>x.Id==1).Category=="Инструменты / Модули","rename and move subtree");
        bool cycle=false;try{migrated.MoveCategory(tools,sensors);}catch(ArgumentException){cycle=true;}
        Check(cycle&&new CategoryTree(migrated.Categories()).Descendants(tools).Contains(sensors),"reject category cycle");
        bool duplicateName=false;try{migrated.AddCategory("модули",tools);}catch(ArgumentException){duplicateName=true;}
        Check(duplicateName,"reject duplicate sibling name ignoring case");
        bool failedMove=false;try{migrated.MoveItems(new long[]{1,999},electronics);}catch(ArgumentException){failedMove=true;}
        Check(failedMove&&migrated.List().Single(x=>x.Id==1).CategoryId==sensors,"multi-item move rollback");
        migrated.ChangeQuantity(new long[]{1,2},1);
        Check(migrated.List().Single(x=>x.Id==1).Quantity==4&&migrated.List().Single(x=>x.Id==2).Quantity==2,"multi-item quantity");
        migrated.DeleteCategory(tools,false);
        Check(migrated.Categories().Single(x=>x.Id==sensors).ParentId==null&&migrated.List().Single(x=>x.Id==1).CategoryId==sensors,"delete category only promotes children");
        var nested=migrated.AddCategory("Вложенная",sensors);migrated.MoveItems(new long[]{2},nested);
        migrated.DeleteCategory(sensors,false);
        Check(migrated.List().Single(x=>x.Id==1).CategoryId==null&&migrated.List().Single(x=>x.Id==2).CategoryId==nested&&File.Exists(migrated.Resolve(original.Attachments.Single())),"delete category only preserves direct items and files");
        migrated.MoveItems(new long[]{1},nested);var child=migrated.AddCategory("Подветка",nested);migrated.MoveItems(new long[]{2},child);
        migrated.DeleteCategory(nested,true);
        Check(migrated.List().Count==1&&migrated.List().Single().Id==3&&!File.Exists(migrated.Resolve(original.Attachments.Single()))&&migrated.Categories().All(x=>x.Id!=nested&&x.Id!=child),"delete category tree and attachments only in branch");
    }
    using(var reopened=new CatalogStore(legacyDir))Check(reopened.List().Count==1&&Directory.GetFiles(legacyDir,"catalog.pre-0.2.0-*.db").Length==1,"schema 3 reopen without second migration");
    using(var bulk=new CatalogStore(Path.Combine(root,"bulk")))
    {
        var a=bulk.AddCategory("A");var child=bulk.AddCategory("Child",a);var b=bulk.AddCategory("B");var dest=bulk.AddCategory("Target");
        bulk.MoveCategories(new[]{a,child,b},dest);
        Check(bulk.Categories().Single(c=>c.Id==a).ParentId==dest&&bulk.Categories().Single(c=>c.Id==b).ParentId==dest&&bulk.Categories().Single(c=>c.Id==child).ParentId==a,"multi-category move reduces nested selections");
        var fail=false;try{bulk.MoveCategories(new[]{a,b},child);}catch(ArgumentException){fail=true;}
        Check(fail&&bulk.Categories().Single(c=>c.Id==b).ParentId==dest,"multi-category invalid target rolls back");
        var same=bulk.AddCategory("A");fail=false;try{bulk.MoveCategories(new[]{a,b},null);}catch(ArgumentException){fail=true;}
        Check(fail&&bulk.Categories().Single(c=>c.Id==b).ParentId==dest,"multi-category name collision rolls back");
        bulk.DeleteCategory(same,false);
        var leaf=bulk.AddCategory("Leaf",child);var bulkId=bulk.Save(Component.Empty with{Name="Test",CategoryId=child,Quantity=1},Array.Empty<PendingAttachment>(),Array.Empty<long>());
        bulk.DeleteCategories(new[]{a,child},false);
        Check(bulk.Categories().Single(c=>c.Id==leaf).ParentId==dest&&bulk.List().Single(c=>c.Id==bulkId).CategoryId==dest&&bulk.Categories().All(c=>c.Id!=a&&c.Id!=child),"multi-category delete only promotes to nearest survivor");
        bulk.MoveItems(new[]{bulkId},leaf);bulk.DeleteCategories(new[]{leaf,b},true);
        Check(bulk.List().Count==0&&bulk.Categories().Count==1&&bulk.Categories().Single().Id==dest,"multi-category delete branches");
    }
    using(var v3=new CatalogStore(Path.Combine(root,"v3")))
    {
        var workshop=v3.AddLocation("Мастерская");var garage=v3.AddLocation("Гараж");var rack=v3.AddLocation("Стеллаж",workshop);var drawer=v3.AddLocation("Ящик",rack);
        var electronics=v3.AddCategory("Электроника");var wire=v3.AddCategory("Провода",electronics);var tools=v3.AddCategory("Инструменты");
        var voltage=v3.AddAttribute(electronics,"Напряжение","number","В");var type=v3.AddAttribute(wire,"Тип","text","");var shield=v3.AddAttribute(electronics,"Экранирование","bool","");
        Check(v3.InheritedAttributes(wire).Select(x=>x.Id).ToHashSet().SetEquals(new[]{voltage,type,shield}),"inherited attribute definitions");
        var id3=v3.Save(Component.Empty with{Name="Кабель",CategoryId=wire,LocationId=drawer,Quantity=1.25m,Unit="м",Attributes=new[]{new AttributeValue(voltage,"Напряжение","number","В","12,5"),new AttributeValue(type,"Тип","text","","медный"),new AttributeValue(shield,"Экранирование","bool","","Да")}},Array.Empty<PendingAttachment>(),Array.Empty<long>());
        var cable=v3.List().Single();Check(cable.Quantity==1.25m&&cable.Unit=="м"&&cable.Location=="Мастерская / Стеллаж / Ящик"&&cable.Attributes.Count==3,"fractional quantities, location path and typed values");
        Check(cable.Attributes.Single(x=>x.DefinitionId==voltage).Value=="12.5"&&SearchEngine.Search(v3.List(),"медный").Count==1,"normalized numeric attributes and text search");
        v3.ChangeQuantity(new[]{id3},0.125m);Check(v3.List().Single().Quantity==1.375m&&v3.QuantityHistory(id3).Count==2&&v3.QuantityHistory(id3)[0].Before==1.25m,"exact stock movement and history");
        var rejected=false;try{v3.Save(cable with{Unit="шт."},Array.Empty<PendingAttachment>(),Array.Empty<long>());}catch(ArgumentException){rejected=true;}
        Check(rejected&&v3.List().Single().Quantity==1.375m&&v3.QuantityHistory(id3).Count==2,"fractional piece rejection is atomic");
        rejected=false;try{v3.ChangeQuantity(new[]{id3,999},1);}catch(ArgumentException){rejected=true;}
        Check(rejected&&v3.List().Single().Quantity==1.375m&&v3.QuantityHistory(id3).Count==2,"bulk quantity rollback includes history");
        v3.MoveLocations(new[]{rack,drawer},garage);
        Check(v3.List().Single().Location=="Гараж / Стеллаж / Ящик"&&v3.List().Single().CategoryId==wire,"moving container updates paths without changing category");
        v3.MoveItems(new[]{id3},tools);Check(v3.List().Single().Attributes.Count==3&&v3.List().Single().LocationId==drawer,"category moves retain attributes and physical location");
        v3.ArchiveAttribute(voltage);Check(!v3.InheritedAttributes(wire).Any(a=>a.Id==voltage)&&v3.List().Single().Attributes.Count==3,"archive definition preserves values");
        v3.DeleteCategory(electronics,true);Check(v3.List().Single().Attributes.Count==3,"deleting former category preserves saved attribute values");
        v3.DeleteLocations(new[]{rack,drawer});Check(v3.List().Single().LocationId==garage&&v3.List().Single().Quantity==1.375m,"deleting locations promotes items without deleting inventory");
        var copy=v3.Duplicate(id3);Check(v3.List().Single(c=>c.Id==copy).Attributes.Count==3&&v3.QuantityHistory(copy).Count==1,"duplicate retains attributes, starts new history");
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
