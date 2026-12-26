using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Iskalka.Core;
namespace Iskalka;

public sealed class EditorWindow : Window
{
    private readonly CatalogStore store;
    private readonly Component item;
    private readonly TextBox name, marking, quantity, location, description, notes;
    private readonly ComboBox category;
    private sealed record CategoryChoice(long? Id,string Path){public override string ToString()=>Path;}
    private readonly List<PendingAttachment> pending = new();
    private readonly HashSet<long> remove = new();
    private bool processingDrop;
    private readonly StackPanel attachmentRows = new() { Spacing = 6 };
    private readonly TextBlock error = Ui.Text("");
    public long? SavedId { get; private set; }
    public EditorWindow(CatalogStore store, Component item)
    {
        this.store = store; this.item = item;
        Title = item.Id == 0 ? "Новый предмет" : "Редактирование предмета";
        Width = 650; Height = 760; MinWidth = 480; MinHeight = 400; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowChrome.Configure(this,true);
        name = Input(item.Name); marking = Input(item.Marking); var tree=new CategoryTree(store.Categories());
        var choices=new[]{new CategoryChoice(null,"Без категории")}.Concat(tree.Ordered().Select(c=>new CategoryChoice(c.Id,tree.Path(c.Id)))).ToArray();
        category=new ComboBox{ItemsSource=choices,SelectedItem=choices.FirstOrDefault(c=>c.Id==item.CategoryId)??choices[0],HorizontalAlignment=HorizontalAlignment.Stretch,CornerRadius=GraphiteTheme.Radius}; quantity = Input(item.Quantity.ToString()); location = Input(item.Location);
        description = Input(item.Description, true); notes = Input(item.Notes, true);
        var row = new Grid {ColumnDefinitions=new ColumnDefinitions("135,*")};
        row.Children.Add(Field("Количество",quantity));var locationField=Field("Место хранения",location);locationField.Margin=new Thickness(GraphiteTheme.Gap,0,0,0);Grid.SetColumn(locationField,1);row.Children.Add(locationField);
        var form = Ui.Stack(Field("Название *", name), Field("Маркировка", marking), Field("Категория", category), row,
            Field("Описание", description), Field("Примечания", notes), Ui.Text("Вложения", 18, true),
            Ui.Row(Ui.AsyncButton("+ Фото", () => Pick(true)), Ui.AsyncButton("+ Документ", () => Pick(false))),
            Ui.Text("Или перетащи файлы на форму", 13), attachmentRows);
        form.Margin = new Thickness(GraphiteTheme.Gap);
        var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        root.Children.Add(new ScrollViewer { Content = form });
        error.Foreground=GraphiteTheme.Error;
        var actions=Ui.Row(Ui.Button("Отмена", () => Close()),Ui.Primary("Сохранить",Save));actions.HorizontalAlignment=HorizontalAlignment.Right;
        var footer = new Border{Background=GraphiteTheme.Surface,BorderBrush=GraphiteTheme.Border,BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(GraphiteTheme.Gap),Child=Ui.Stack(error,actions)};
        Grid.SetRow(footer, 1); root.Children.Add(footer); Content = root; RenderAttachments();
        DragDrop.SetAllowDrop(this,true);
        AddHandler(DragDrop.DragOverEvent,OnDragOver,handledEventsToo:true);
        AddHandler(DragDrop.DropEvent,OnDrop,handledEventsToo:true);
    }
    private static TextBox Input(string text, bool multiline = false) => new() { Text = text, AcceptsReturn = multiline,
        TextWrapping = multiline ? Avalonia.Media.TextWrapping.Wrap : Avalonia.Media.TextWrapping.NoWrap, MinHeight = multiline ? 80 : 32, MaxHeight = multiline ? 180 : double.PositiveInfinity };
    private static Control Field(string title, Control input) => Ui.Stack(Ui.Text(title, 13, true), input);
    private async Task Pick(bool photos)
    {
        try
        {
            var options = new FilePickerOpenOptions { Title = photos ? "Выбрать фотографии" : "Выбрать документы", AllowMultiple = true };
            if (photos) options.FileTypeFilter = new[] { new FilePickerFileType("Изображения") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp", "*.gif" } } };
            else options.FileTypeFilter = new[] { new FilePickerFileType("Документы") { Patterns = new[] { "*.pdf", "*.txt", "*.md", "*.docx", "*.xlsx", "*.odt", "*.ods", "*.html", "*.htm", "*.csv", "*.svg", "*.sch", "*.kicad_sch", "*.brd", "*.kicad_pcb", "*.zip" } } };
            foreach (var file in await StorageProvider.OpenFilePickerAsync(options))
            {
                var path = file.TryGetLocalPath();
                if (path == null) throw new InvalidOperationException("Выбери файл с локального диска.");
                pending.Add(new(path, file.Name, photos));
            }
            RenderAttachments();
        }
        catch (Exception e) { await Ui.Error(this, e); }
    }
    private void OnDragOver(object? sender,DragEventArgs e)
    {
        e.DragEffects=!processingDrop&&e.Data.Contains(DataFormats.Files)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
    }
    private async void OnDrop(object? sender,DragEventArgs e)
    {
        e.Handled=true;if(processingDrop)return;processingDrop=true;
        try
        {
            var files=e.Data.GetFiles()?.OfType<IStorageFile>().Select(f=>(Path:f.TryGetLocalPath(),Name:f.Name)).ToArray();
            if(files==null)return;
            foreach(var file in files)
            {
                if(file.Path==null||!File.Exists(file.Path)){await Ui.Confirm(this,"Вложение","Нужен файл с локального диска.",false);continue;}
                var ext=Path.GetExtension(file.Name).ToLowerInvariant();
                int type=await Ui.AttachmentType(this,file.Name,ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp" or ".gif" or ".tiff");
                if(type==1||type==2)pending.Add(new(file.Path,file.Name,type==1));
            }
            RenderAttachments();
        }
        catch(Exception ex){await Ui.Error(this,ex);}finally{processingDrop=false;}
    }
    private void RenderAttachments()
    {
        attachmentRows.Children.Clear();
        foreach (var a in item.Attachments.Where(x => !remove.Contains(x.Id)))
            attachmentRows.Children.Add(AttachmentRow((a.IsPhoto ? "Фото: " : "Документ: ") + a.OriginalName,
                () => { remove.Add(a.Id); RenderAttachments(); }));
        foreach (var a in pending.ToArray()) attachmentRows.Children.Add(AttachmentRow("+ " + a.OriginalName,
            () => { pending.Remove(a); RenderAttachments(); }));
    }
    private static Control AttachmentRow(string label, Action delete)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        g.Children.Add(Ui.Text(label)); var b = Ui.Button("Убрать", delete); b.Margin = new Thickness(8, 0, 0, 0); Grid.SetColumn(b, 1); g.Children.Add(b); return g;
    }
    private void Save()
    {
        try
        {
            if (!int.TryParse(quantity.Text, out int count) || count < 0) throw new ArgumentException("Количество должно быть целым неотрицательным числом.");
            var updated = item with { Name = name.Text ?? "", Marking = marking.Text ?? "", Category = "", CategoryId = (category.SelectedItem as CategoryChoice)?.Id, Quantity = count,
                Location = location.Text ?? "", Description = description.Text ?? "", Notes = notes.Text ?? "" };
            SavedId = store.Save(updated, pending, remove); Close();
        }
        catch (Exception e) { error.Text = e.Message; }
    }
}
