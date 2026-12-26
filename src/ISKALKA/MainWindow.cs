using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Iskalka.Core;
namespace Iskalka;

public sealed class MainWindow : Window
{
    private readonly CatalogStore store;
    private readonly TextBox search = new() { Watermark = "Поиск по всем полям…" };
    private readonly ListBox results = new();
    private readonly Grid host = new();
    private readonly Grid catalog = new() { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
    private PhotoOverlay? photoOverlay;
    private readonly StackPanel details = new() { Spacing = 12, Margin = new Thickness(GraphiteTheme.Gap) };
    private readonly TextBlock status = Ui.Text("");
    private readonly DispatcherTimer searchTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly ThumbnailCache thumbs = new();
    private IReadOnlyList<Component> items = Array.Empty<Component>();
    private SearchIndex index = new(Array.Empty<Component>());
    private Component? displayed;
    private bool refreshing;
    public MainWindow(CatalogStore store)
    {
        this.store = store;
        Title = "ISKALKA 0.1.3"; Width = 1120; Height = 730; MinWidth = 780; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowChrome.Configure(this);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(GraphiteTheme.Gap) };
        var logo=new Image{Source=GraphiteTheme.Logo,Width=32,Height=32,Stretch=Stretch.Uniform};
        var brand=Ui.Row(logo,Ui.Text("ISKALKA",24,true));brand.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(brand);
        search.Margin = new Thickness(GraphiteTheme.Gap, 0); Grid.SetColumn(search, 1); header.Children.Add(search);
        var add = Ui.PrimaryAsync("+ Добавить", () => Edit(Component.Empty)); Grid.SetColumn(add, 2); header.Children.Add(add);
        // ListBox virtualizes its data template; only visible rows decode thumbnails.
        results.ItemTemplate = new FuncDataTemplate<Component>((c,_)=>c is null?new Border():BuildRow(c), supportsRecycling:false);
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,Auto,3*"),Margin=new Thickness(GraphiteTheme.Gap,0,GraphiteTheme.Gap,0) };
        var resultFrame=new Border{BorderBrush=GraphiteTheme.Border,BorderThickness=new Thickness(1),CornerRadius=GraphiteTheme.Radius,Background=GraphiteTheme.Input,ClipToBounds=true,Child=results};
        results.BorderThickness=new Thickness(0);results.Background=Brushes.Transparent;body.Children.Add(resultFrame);
        var divider = new Border { Width = GraphiteTheme.Gap }; Grid.SetColumn(divider, 1); body.Children.Add(divider);
        var scroll = new ScrollViewer { Content = details, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        var detailFrame=new Border{Background=GraphiteTheme.Surface,BorderBrush=GraphiteTheme.Border,BorderThickness=new Thickness(1),CornerRadius=GraphiteTheme.Radius,ClipToBounds=true,Child=scroll};Grid.SetColumn(detailFrame,2);body.Children.Add(detailFrame);
        catalog.Children.Add(header); Grid.SetRow(body, 1); catalog.Children.Add(body); status.Margin = new Thickness(GraphiteTheme.Gap); status.Foreground=GraphiteTheme.Muted; Grid.SetRow(status, 2); catalog.Children.Add(status); host.Children.Add(catalog); Content = host;
        results.SelectionChanged += (_, _) => { if (!refreshing) ShowDetails(); };
        search.TextChanged += (_, _) => { searchTimer.Stop(); searchTimer.Start(); };
        searchTimer.Tick += (_,_)=>{searchTimer.Stop(); RenderResults();};
        Closed += (_,_)=> searchTimer.Stop();
        Reload();
    }
    private Component? Selected => results.SelectedItem as Component;
    private void Reload(long? selected = null)
    {
        searchTimer.Stop(); items = store.List(); index = new SearchIndex(items); displayed = null;
        RenderResults(selected);
    }
    private void RenderResults(long? selected = null)
    {
        selected ??= Selected?.Id;
        try
        {
            var hits = index.Search(search.Text ?? "");
            var visible = hits.Select(h=>h.Item).ToArray();
            refreshing = true;
            results.ItemsSource=visible;
            results.SelectedItem=visible.FirstOrDefault(c=>c.Id==selected)??visible.FirstOrDefault();
            status.Text = $"Найдено: {hits.Count}  ·  Всего: {items.Count}";
        }
        catch(Exception e) { CrashLog.Write(e); status.Text="Ошибка поиска: "+e.Message; }
        finally { refreshing=false; }
        ShowDetails();
    }
    private Control BuildRow(Component c)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("72,*,Auto"), Margin = new Thickness(4) };
        var frame = new Border { Width = 64, Height = 56, CornerRadius = GraphiteTheme.Radius, ClipToBounds = true, Background = GraphiteTheme.Surface };
        var photo = c.Attachments.FirstOrDefault(a => a.IsPhoto);
        if (photo != null && thumbs.Get(store.Resolve(photo), 128) is { } bmp)
        {
            var button=Ui.AsyncButton("",()=>ShowPhoto(store.Resolve(photo),photo.OriginalName));
            button.Content=new Image { Source=bmp,Stretch=Stretch.Uniform }; button.Padding=new Thickness(0); button.Background=Brushes.Transparent;
            button.HorizontalAlignment=HorizontalAlignment.Stretch; button.VerticalAlignment=VerticalAlignment.Stretch; frame.Child=button;
        }
        else frame.Child = new TextBlock { Text = "—", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(frame);
        var subtitle=Ui.Text(string.Join(" · ",new[]{c.Marking,c.Category,c.Location}.Where(s=>!string.IsNullOrWhiteSpace(s))),12);subtitle.Foreground=GraphiteTheme.Muted;
        var labels = Ui.Stack(Ui.Text(c.Name, 15, true), subtitle);labels.Spacing=3;labels.VerticalAlignment=VerticalAlignment.Center;
        labels.Margin = new Thickness(GraphiteTheme.Gap, 0); Grid.SetColumn(labels, 1); grid.Children.Add(labels);
        var qty = Ui.Text(c.Quantity + " шт.", 13, true);qty.Foreground=GraphiteTheme.Accent; qty.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(qty, 2); grid.Children.Add(qty);
        return grid;
    }
    private void ShowDetails()
    {
        var c=Selected;
        if(c!=null&&ReferenceEquals(c,displayed))return;
        displayed=c; details.Children.Clear();
        if(c==null){details.Children.Add(Ui.Text(items.Count==0?"Каталог пуст. Добавь первый компонент.":"Нет совпадений. Измени запрос.",17));return;}
        details.Children.Add(Ui.Text(c.Name,25,true));
        if(c.Marking.Length>0){var marking=Ui.Text(c.Marking,16,true);marking.Foreground=GraphiteTheme.Accent;details.Children.Add(marking);}
        var photos=c.Attachments.Where(x=>x.IsPhoto).ToArray();
        var summary=new Grid{ColumnDefinitions=new ColumnDefinitions(photos.Length>0?"180,*":"*")};
        var info=new StackPanel{Spacing=8};
        AddInfo(info,"Количество",c.Quantity+" шт."); AddInfo(info,"Категория",c.Category);AddInfo(info,"Место хранения",c.Location);
        if(photos.Length>0){var first=PhotoButton(photos[0],320,168);first.Margin=new Thickness(0,0,GraphiteTheme.Gap,0);summary.Children.Add(first);Grid.SetColumn(info,1);}
        summary.Children.Add(info);details.Children.Add(summary);
        details.Children.Add(Ui.Row(Ui.PrimaryAsync("Редактировать",()=>Edit(c)),Ui.AsyncButton("Дублировать",async()=>
        {try{var id=store.Duplicate(c.Id); search.Text="";Reload(id);}catch(Exception e){await Ui.Error(this,e);}}),
        Ui.AsyncButton("Удалить",async()=>{if(!await Ui.Confirm(this,"Удаление",$"Удалить «{c.Name}» и его вложения?"))return;
            try{store.Delete(c.Id);Reload();}catch(Exception e){await Ui.Error(this,e);}})));
        AddInfo(details,"Описание",c.Description);AddInfo(details,"Примечания",c.Notes);
        if(photos.Length>0)
        {
            details.Children.Add(Ui.Text($"Фотографии ({photos.Length})",17,true));
            var gallery=new WrapPanel{Orientation=Orientation.Horizontal};
            foreach(var photo in photos)
            {
                var path=store.Resolve(photo);var card=new StackPanel{Width=134,Spacing=4,Margin=new Thickness(0,0,8,7)};
                card.Children.Add(PhotoButton(photo,128,84));
                // A separate filename action opens the exact same full-resolution image.
                var filename=Ui.AsyncButton(photo.OriginalName,()=>ShowPhoto(path,photo.OriginalName));filename.Padding=new Thickness(4);filename.HorizontalAlignment=HorizontalAlignment.Stretch;
                filename.Content=new TextBlock{Text=photo.OriginalName,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=12,MaxWidth=124};
                ToolTip.SetTip(filename,photo.OriginalName);card.Children.Add(filename);gallery.Children.Add(card);
            }
            details.Children.Add(gallery);
        }
        if(c.Attachments.Any(a=>!a.IsPhoto))details.Children.Add(Ui.Text("Документы",17,true));
        foreach(var a in c.Attachments.Where(a=>!a.IsPhoto))details.Children.Add(Ui.AsyncButton(a.OriginalName,()=>Ui.Open(this,store.Resolve(a))));
    }
    private Button PhotoButton(Attachment photo,int decodeWidth,double height)
    {
        var path=store.Resolve(photo);var b=Ui.AsyncButton("Открыть фото",()=>ShowPhoto(path,photo.OriginalName));
        b.HorizontalAlignment=HorizontalAlignment.Stretch;b.Height=height;b.Padding=new Thickness(4);b.Background=GraphiteTheme.Input;
        if(thumbs.Get(path,decodeWidth) is {} bmp)b.Content=new Image{Source=bmp,Stretch=Stretch.Uniform};
        ToolTip.SetTip(b,photo.OriginalName);return b;
    }
    private static void AddInfo(StackPanel panel,string label,string value)
    {
        if(string.IsNullOrWhiteSpace(value))return;
        var text=Ui.Text(label,12,true);text.Foreground=GraphiteTheme.Muted;
        var field=Ui.Stack(text,Ui.Text(value,14));field.Spacing=3;panel.Children.Add(field);
    }
    private async Task ShowPhoto(string path,string name)
    {
        if(photoOverlay!=null)return;
        try
        {
            if(!File.Exists(path))throw new FileNotFoundException("Фото не найдено: "+path);
            var overlay=new PhotoOverlay(this,path,name,ClosePhoto);
            photoOverlay=overlay;catalog.IsEnabled=false;host.Children.Add(overlay);overlay.Focus();
        }
        catch(Exception e){ClosePhoto();await Ui.Error(this,e);}
    }
    private void ClosePhoto()
    {
        if(photoOverlay!=null){host.Children.Remove(photoOverlay);photoOverlay=null;}
        catalog.IsEnabled=true;search.Focus();
    }
    private async Task Edit(Component c){var w=new EditorWindow(store,c); await w.ShowDialog(this);if(w.SavedId is long id){search.Text="";Reload(id);}}
}
