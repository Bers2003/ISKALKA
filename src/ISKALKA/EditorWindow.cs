using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Iskalka.Core;
namespace Iskalka;

public sealed class EditorWindow : Window
{
    private readonly CatalogStore store;
    private readonly Component item;
    private readonly TextBox name, marking, category, quantity, location, description, notes;
    private readonly List<PendingAttachment> pending = new();
    private readonly HashSet<long> remove = new();
    private readonly StackPanel attachmentRows = new() { Spacing = 6 };
    private readonly TextBlock error = Ui.Text("");
    public long? SavedId { get; private set; }
    public EditorWindow(CatalogStore store, Component item)
    {
        this.store = store; this.item = item;
        Title = item.Id == 0 ? "Новый компонент" : "Редактирование компонента";
        Width = 650; Height = 760; MinWidth = 480; MinHeight = 400; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        name = Input(item.Name); marking = Input(item.Marking); category = Input(item.Category); quantity = Input(item.Quantity.ToString()); location = Input(item.Location);
        description = Input(item.Description, true); notes = Input(item.Notes, true);
        var form = Ui.Stack(Field("Название *", name), Field("Маркировка", marking), Field("Категория", category), Field("Количество", quantity),
            Field("Место хранения", location), Field("Описание", description), Field("Примечания", notes), Ui.Text("Вложения", 18, true),
            Ui.Row(Ui.AsyncButton("+ Фото", () => Pick(true)), Ui.AsyncButton("+ Документ", () => Pick(false))), attachmentRows);
        form.Margin = new Thickness(16);
        var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        root.Children.Add(new ScrollViewer { Content = form });
        var footer = Ui.Stack(error, Ui.Row(Ui.Button("Сохранить", Save), Ui.Button("Отмена", () => Close()))); footer.Margin = new Thickness(16);
        Grid.SetRow(footer, 1); root.Children.Add(footer); Content = root; RenderAttachments();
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
            var updated = item with { Name = name.Text ?? "", Marking = marking.Text ?? "", Category = category.Text ?? "", Quantity = count,
                Location = location.Text ?? "", Description = description.Text ?? "", Notes = notes.Text ?? "" };
            SavedId = store.Save(updated, pending, remove); Close();
        }
        catch (Exception e) { error.Text = e.Message; }
    }
}
