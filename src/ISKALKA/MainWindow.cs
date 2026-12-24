using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Iskalka.Core;
namespace Iskalka;

public sealed class MainWindow : Window
{
    private readonly CatalogStore store;
    private readonly TextBox search = new() { Watermark = "Поиск по всем полям…" };
    private readonly ListBox results = new();
    private readonly StackPanel details = new() { Spacing = 12, Margin = new Thickness(16) };
    private readonly TextBlock status = Ui.Text("");
    private readonly List<Bitmap> listImages = new(), detailImages = new();
    private IReadOnlyList<Component> items = Array.Empty<Component>();
    private bool refreshing;
    public MainWindow(CatalogStore store)
    {
        this.store = store;
        Title = "ISKALKA 0.1.0"; Width = 1120; Height = 730; MinWidth = 780; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(16, 16, 16, 12) };
        header.Children.Add(Ui.Text("ISKALKA", 26, true)); search.Margin = new Thickness(12, 0); Grid.SetColumn(search, 1); header.Children.Add(search);
        var add = Ui.AsyncButton("+ Добавить", () => Edit(Component.Empty)); Grid.SetColumn(add, 2); header.Children.Add(add);
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,Auto,3*") };
        body.Children.Add(results);
        var divider = new Border { Width = 1, Background = Brushes.Gray, Opacity = 0.35 }; Grid.SetColumn(divider, 1); body.Children.Add(divider);
        var scroll = new ScrollViewer { Content = details, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto }; Grid.SetColumn(scroll, 2); body.Children.Add(scroll);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        root.Children.Add(header); Grid.SetRow(body, 1); root.Children.Add(body); status.Margin = new Thickness(16, 8); Grid.SetRow(status, 2); root.Children.Add(status); Content = root;
        results.SelectionChanged += (_, _) => { if (!refreshing) ShowDetails(); };
        search.TextChanged += (_, _) => RenderResults();
        Closed += (_, _) => { DisposeImages(listImages); DisposeImages(detailImages); };
        Reload();
    }
    private Component? Selected => (results.SelectedItem as ListBoxItem)?.Tag as Component;
    private static void DisposeImages(List<Bitmap> images) { foreach (var i in images) i.Dispose(); images.Clear(); }
    private void Reload(long? selected = null) { items = store.List(); RenderResults(selected); }
    private void RenderResults(long? selected = null)
    {
        selected ??= Selected?.Id;
        refreshing = true;
        results.Items.Clear(); DisposeImages(listImages);
        var hits = SearchEngine.Search(items, search.Text ?? "");
        foreach (var hit in hits)
        {
            var c = hit.Item;
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("72,*,Auto"), Margin = new Thickness(4) };
            var frame = new Border { Width = 64, Height = 56, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.FromArgb(25,128,128,128)) };
            var photo = c.Attachments.FirstOrDefault(a => a.IsPhoto);
            if (photo != null && Ui.LoadThumbnail(store.Resolve(photo), 128) is { } bmp) { listImages.Add(bmp); frame.Child = new Image { Source = bmp, Stretch = Stretch.Uniform }; }
            else frame.Child = new TextBlock { Text = "—", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            grid.Children.Add(frame);
            var labels = Ui.Stack(Ui.Text(c.Name, 16, true), Ui.Text(string.Join(" · ", new[] { c.Marking, c.Category, c.Location }.Where(s => !string.IsNullOrWhiteSpace(s)))));
            labels.Margin = new Thickness(12, 0); Grid.SetColumn(labels, 1); grid.Children.Add(labels);
            var qty = Ui.Text(c.Quantity + " шт.", 14, true); qty.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(qty, 2); grid.Children.Add(qty);
            var row = new ListBoxItem { Content = grid, Tag = c, HorizontalContentAlignment = HorizontalAlignment.Stretch }; results.Items.Add(row);
            if (c.Id == selected) results.SelectedItem = row;
        }
        if (results.SelectedItem == null && results.Items.Count > 0) results.SelectedIndex = 0;
        status.Text = $"Найдено: {hits.Count}  ·  Всего: {items.Count}";
        refreshing = false; ShowDetails();
    }
    private void ShowDetails()
    {
        details.Children.Clear(); DisposeImages(detailImages);
        var c = Selected;
        if (c == null) { details.Children.Add(Ui.Text(items.Count == 0 ? "Каталог пуст. Добавь первый компонент." : "Нет совпадений. Измени запрос.", 17)); return; }
        details.Children.Add(Ui.Text(c.Name, 25, true));
        if (c.Marking.Length > 0) details.Children.Add(Ui.Text(c.Marking, 18, true));
        details.Children.Add(Ui.Row(Ui.AsyncButton("Редактировать", () => Edit(c)), Ui.AsyncButton("Дублировать", async () =>
        { try { var id = store.Duplicate(c.Id); search.Text = ""; Reload(id); } catch (Exception e) { await Ui.Error(this, e); } }),
        Ui.AsyncButton("Удалить", async () => { if (!await Ui.Confirm(this, "Удаление", $"Удалить «{c.Name}» и его вложения?")) return;
            try { store.Delete(c.Id); Reload(); } catch (Exception e) { await Ui.Error(this, e); } })));
        AddField("Количество", c.Quantity + " шт."); AddField("Категория", c.Category); AddField("Место хранения", c.Location);
        AddField("Описание", c.Description); AddField("Примечания", c.Notes);
        if (c.Attachments.Any(a => a.IsPhoto)) details.Children.Add(Ui.Text("Фотографии", 18, true));
        foreach (var photo in c.Attachments.Where(a => a.IsPhoto))
        {
            var path = store.Resolve(photo);
            if (Ui.LoadThumbnail(path, 440) is { } bmp) { detailImages.Add(bmp); details.Children.Add(new Image { Source = bmp, MaxHeight = 280, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform }); }
            details.Children.Add(Ui.AsyncButton(photo.OriginalName, () => Ui.Open(this, path)));
        }
        if (c.Attachments.Any(a => !a.IsPhoto)) details.Children.Add(Ui.Text("Документы", 18, true));
        foreach(var a in c.Attachments.Where(a => !a.IsPhoto)) details.Children.Add(Ui.AsyncButton(a.OriginalName, () => Ui.Open(this, store.Resolve(a))));
    }
    private void AddField(string label, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        details.Children.Add(Ui.Stack(Ui.Text(label, 12, true), Ui.Text(value, 16)));
    }
    private async Task Edit(Component c)
    {
        var window = new EditorWindow(store, c);
        await window.ShowDialog(this);
        if (window.SavedId is long id) { search.Text = ""; Reload(id); }
    }
}
