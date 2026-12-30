using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Iskalka.Core;
namespace Iskalka;

public sealed partial class MainWindow : Window
{
    private readonly CatalogStore store;
    private readonly TextBox search = new() { Watermark = "Поиск по всему каталогу…" };
    private readonly Border searchFrame = new(){Background=GraphiteTheme.Input,BorderBrush=GraphiteTheme.Border,BorderThickness=new Thickness(1),CornerRadius=GraphiteTheme.Radius,ClipToBounds=true};
    private readonly Button clearSearch = new(){Width=26,Height=26,MinWidth=0,MinHeight=0,Padding=new Thickness(0),Background=Brushes.Transparent,BorderThickness=new Thickness(0),Focusable=false,IsEnabled=false,IsHitTestVisible=false,Opacity=0.4,
        HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,3,0)};
    private readonly Avalonia.Controls.Shapes.Path clearIcon=new(){Data=Geometry.Parse("M 0,0 L 10,10 M 10,0 L 0,10"),Stroke=GraphiteTheme.Foreground,StrokeThickness=1.6,StrokeLineCap=PenLineCap.Round,Width=11,Height=11,Stretch=Stretch.Uniform,IsHitTestVisible=false,Opacity=0.4,
        HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10.5,0)};
    private readonly ListBox results = new(){SelectionMode=SelectionMode.Multiple};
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
    private sealed record SearchReturn(bool Storage,NavSnapshot Navigation,NavSnapshot Other,long[] Items,long? Primary);
    private SearchReturn? searchReturn;
    private bool searchRendered;

    private SearchReturn CaptureSearchPosition()=>new(storageMode,Snapshot(),otherNavigation,SelectedItemIds(),Selected?.Id);
    private void CaptureSearchStart()
    {
        if(searchReturn==null&&!string.IsNullOrWhiteSpace(search.Text))
            searchReturn=CaptureSearchPosition();
    }
    // A selected search result is a confirmed navigation destination. Future clearing
    // returns to that destination rather than undoing the user's explicit choice.
    private void CommitSearchPosition()
    {
        if(searchReturn!=null&&searchRendered&&Selected!=null&&!string.IsNullOrWhiteSpace(search.Text))
            searchReturn=CaptureSearchPosition();
    }
    private void DiscardSearchReturn(){searchReturn=null;searchRendered=false;}
    private void RestoreSearchNavigation(SearchReturn state)
    {
        var current=Snapshot();
        bool unchanged=storageMode==state.Storage&&categoryKey==state.Navigation.Key
            &&categoryKeys.SetEquals(state.Navigation.Selected)&&current.Expanded.ToHashSet().SetEquals(state.Navigation.Expanded);
        otherNavigation=state.Other;
        if(unchanged){RevealNavigation();return;}
        storageMode=state.Storage;
        categoryKey=state.Navigation.Key;categoryKeys=state.Navigation.Selected.ToHashSet();
        savedExpanded=state.Navigation.Expanded.ToHashSet();categoryAnchor=null;
        rebuildingTree=true;try{categoryView.Items.Clear();nodes.Clear();}finally{rebuildingTree=false;}
        UpdateTabs();RebuildCategories();RevealNavigation();
    }

    public MainWindow(CatalogStore store)
    {
        this.store = store;
        Title = "ISKALKA 0.4.1.5"; Width = 1280; Height = 760; MinWidth = 940; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowChrome.Configure(this);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(GraphiteTheme.Gap) };
        var logo=new Image{Source=GraphiteTheme.Logo,Width=32,Height=32,Stretch=Stretch.Uniform};
        var brand=Ui.Row(logo,Ui.Text("ISKALKA",24,true));brand.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(brand);
        // Position the icon against the full field, independent of the text baseline or the template's inner-content slot.
        var searchField=new Grid();searchFrame.Margin=new Thickness(GraphiteTheme.Gap,0,0,0);
        search.Classes.Add("catalog-search");search.Background=Brushes.Transparent;search.BorderBrush=Brushes.Transparent;search.BorderThickness=new Thickness(0);
        search.Padding=new Thickness(10,6,36,6);search.VerticalAlignment=VerticalAlignment.Stretch;search.HorizontalAlignment=HorizontalAlignment.Stretch;
        clearSearch.Classes.Add("search-clear");ToolTip.SetTip(clearSearch,"Очистить поиск (Esc)");
        searchField.Children.Add(search);searchField.Children.Add(clearSearch);searchField.Children.Add(clearIcon);searchFrame.Child=searchField;Grid.SetColumn(searchFrame,1);header.Children.Add(searchFrame);
        clearSearch.Click+=(_,_)=>ClearSearch();
        // ListBox virtualizes its data template; only visible rows decode thumbnails.
        results.ItemTemplate = new FuncDataTemplate<Component>((c,_)=>c is null?new Border():BuildRow(c), supportsRecycling:false);
        body = new Grid { ColumnDefinitions = new ColumnDefinitions("220,8,2*,8,3*"),Margin=new Thickness(GraphiteTheme.Gap,0,GraphiteTheme.Gap,0) };
        body.ColumnDefinitions[0].MinWidth=NavigationMinimumWidth;body.ColumnDefinitions[2].MinWidth=230;body.ColumnDefinitions[4].MinWidth=320;
        body.Children.Add(BuildCategoryPanel());
        var categorySplitter=Splitter();Grid.SetColumn(categorySplitter,1);body.Children.Add(categorySplitter);
        var listHeader=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto"),Margin=new Thickness(8)};
        var listTitle=Ui.Text("Предметы",15,true);listTitle.VerticalAlignment=VerticalAlignment.Center;listHeader.Children.Add(listTitle);
        var add=Ui.PanelButton("+",()=>AddItem(SelectedNavigationId));ToolTip.SetTip(add,"Добавить предмет");Grid.SetColumn(add,1);listHeader.Children.Add(add);
        var listPanel=new Grid{RowDefinitions=new RowDefinitions("Auto,*")};listPanel.Children.Add(listHeader);
        results.BorderThickness=new Thickness(0);results.Background=Brushes.Transparent;Grid.SetRow(results,1);listPanel.Children.Add(results);
        results.ContextMenu=new ContextMenu{ItemsSource=new[]{Command("Добавить предмет",()=>AddItem(SelectedNavigationId))}};
        var resultFrame=PanelFrame(listPanel,GraphiteTheme.Input);Grid.SetColumn(resultFrame,2);body.Children.Add(resultFrame);
        var divider=Splitter();Grid.SetColumn(divider,3);body.Children.Add(divider);
        var scroll=new ScrollViewer{Content=details,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
        var detailFrame=PanelFrame(scroll,GraphiteTheme.Surface);Grid.SetColumn(detailFrame,4);body.Children.Add(detailFrame);
        LoadLayout();
        catalog.Children.Add(header); Grid.SetRow(body, 1); catalog.Children.Add(body); status.Margin = new Thickness(GraphiteTheme.Gap); status.Foreground=GraphiteTheme.Muted; Grid.SetRow(status, 2); catalog.Children.Add(status); host.Children.Add(catalog); Content = host;
        results.SelectionChanged += (_, _) => { if (!refreshing) {ShowDetails();FollowSearchSelection();} };
        search.TextChanged += (_, _) => { CaptureSearchStart();UpdateClearSearch();searchTimer.Stop(); if(searchReturn!=null&&string.IsNullOrWhiteSpace(search.Text)&&gesture==null)RenderResults();else searchTimer.Start(); };
        searchTimer.Tick += (_,_)=>{if(gesture!=null)return;searchTimer.Stop(); RenderResults();};
        Closing += (_,_)=> SaveLayout();
        Closed += (_,_)=> searchTimer.Stop();
        UpdateClearSearch();
        InitializeInternalDrag();
        // Do not steal navigation keys or keyboard shortcuts. Only committed printable text is redirected.
        AddHandler(InputElement.TextInputEvent,RedirectSearchText,RoutingStrategies.Tunnel);
        // Esc is global in the catalogue, but photo viewing and drag cancellation keep priority.
        AddHandler(InputElement.KeyDownEvent,(_,e)=>{
            if(e.Key==Key.Escape&&CanUseGlobalSearch(e.Source))
            {ClearSearch();e.Handled=true;}
        },RoutingStrategies.Tunnel);
        Opened+=(_,_)=>search.Focus();
        Reload();
    }
    private void UpdateClearSearch()
    {
        bool active=!string.IsNullOrEmpty(search.Text);
        clearSearch.IsEnabled=active;clearSearch.IsHitTestVisible=active;clearSearch.Opacity=clearIcon.Opacity=active?1:0.4;
    }
    private bool CanUseGlobalSearch(object? source)
    {
        if(photoOverlay!=null||gesture!=null||!catalog.IsEnabled||source is not Visual v||TopLevel.GetTopLevel(v)!=this)return false;
        return !v.GetVisualAncestors().Prepend(v).Any(a=>a is MenuItem or Avalonia.Controls.ContextMenu);
    }
    private void RedirectSearchText(object? sender,TextInputEventArgs e)
    {
        if(!CanUseGlobalSearch(e.Source)||search.IsFocused||string.IsNullOrEmpty(e.Text)||e.Text.Any(char.IsControl))return;
        if(e.Source is Visual v&&v.GetVisualAncestors().Prepend(v).Any(a=>a is TextBox))return;
        // A space on a focused button belongs to button activation, not to the global search.
        if(e.Text==" "&&e.Source is Visual buttonSource&&buttonSource.GetVisualAncestors().Prepend(buttonSource).Any(a=>a is Button))return;
        e.Handled=true;
        search.Focus();search.Text=(search.Text??"")+e.Text;
        search.CaretIndex=search.Text.Length;search.SelectionStart=search.SelectionEnd=search.Text.Length;
    }
    private void ClearSearch()
    {
        if(!string.IsNullOrEmpty(search.Text))
        {search.Text="";UpdateClearSearch();searchTimer.Stop();RenderResults();}
        search.Focus();
    }
    private Component? Selected => results.SelectedItem as Component;
    private void Reload(long? selected = null)
    {
        searchTimer.Stop(); items = store.List(); index = new SearchIndex(items); displayed = null;
        RebuildCategories();
        RenderResults(selected);
    }
    private void RenderResults(long? selected = null)
    {
        try
        {
            var query=search.Text??"";
            bool globalSearch=!string.IsNullOrWhiteSpace(query);
            CaptureSearchStart();
            var primary=selected??Selected?.Id;
            var keep=selected is long explicitId?new[]{explicitId}:SelectedItemIds();
            bool restore=false;
            if(globalSearch&&!searchRendered)
            {
                // Starting a search never selects a result on the user's behalf.
                searchRendered=true;keep=Array.Empty<long>();primary=null;itemAnchor=null;
            }
            else if(!globalSearch&&searchReturn is {} state)
            {
                DiscardSearchReturn();RestoreSearchNavigation(state);
                keep=state.Items;primary=state.Primary;restore=true;itemAnchor=primary;
            }
            var hits = index.Search(query);
            var visible = hits.Select(h=>h.Item).Where(item=>globalSearch||InSelectedCategory(item)).ToArray();
            refreshing = true;
            results.ItemsSource=visible;
            results.SelectedItems!.Clear();
            var retained=keep.ToHashSet();
            foreach(var item in visible.Where(c=>retained.Contains(c.Id)).OrderBy(c=>c.Id==primary?0:1))
                results.SelectedItems.Add(item);
            if(Selected==null)itemAnchor=null;
            if((restore||selected.HasValue)&&Selected is {} reveal)
                Dispatcher.UIThread.Post(()=>{if(Selected?.Id==reveal.Id)results.ScrollIntoView(reveal);},DispatcherPriority.Loaded);
            status.Text = (globalSearch?"Поиск по всему каталогу  ·  ":"")+$"Найдено: {visible.Length}  ·  Всего: {items.Count}";
        }
        catch(Exception e) { CrashLog.Write(e); status.Text="Ошибка поиска: "+e.Message; }
        finally { refreshing=false; }
        ShowDetails();
    }
    private Control BuildRow(Component c)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("72,*,Auto"), Margin = new Thickness(4),Background=Brushes.Transparent,Tag=c };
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
        var qty = Ui.Text(c.Quantity.ToString("0.######")+" "+c.Unit, 13, true);qty.Foreground=GraphiteTheme.Accent; qty.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(qty, 2); grid.Children.Add(qty);
        grid.ContextMenu=ItemMenu(c);
        return grid;
    }
    private void ShowDetails()
    {
        var c=Selected;
        if(c!=null&&ReferenceEquals(c,displayed))return;
        displayed=c; details.Children.Clear();
        if(c==null){details.Children.Add(Ui.Text(items.Count==0?"Каталог пуст. Добавь первый предмет.":results.ItemsSource?.OfType<Component>().Any()!=true?"Нет предметов в выбранной категории или по запросу.":"Выбери предмет",17));return;}
        details.Children.Add(Ui.Text(c.Name,25,true));
        if(c.Marking.Length>0){var marking=Ui.Text(c.Marking,16,true);marking.Foreground=GraphiteTheme.Accent;details.Children.Add(marking);}
        var photos=c.Attachments.Where(x=>x.IsPhoto).ToArray();
        var summary=new Grid{ColumnDefinitions=new ColumnDefinitions(photos.Length>0?"180,*":"*")};
        var info=new StackPanel{Spacing=8};
        AddInfo(info,"Количество",c.Quantity.ToString("0.######")+" "+c.Unit); AddInfo(info,"Категория",c.Category);AddInfo(info,"Место хранения",c.Location);
        if(photos.Length>0){var first=PhotoButton(photos[0],320,168);first.Margin=new Thickness(0,0,GraphiteTheme.Gap,0);summary.Children.Add(first);Grid.SetColumn(info,1);}
        summary.Children.Add(info);details.Children.Add(summary);
        details.Children.Add(Ui.Row(Ui.PrimaryAsync("Редактировать",()=>Edit(c)),Ui.AsyncButton("История",()=>ShowQuantityHistory(c))));
        if(c.Attributes.Count>0){details.Children.Add(Ui.Text("Характеристики",17,true));foreach(var a in c.Attributes)AddInfo(details,a.Name,a.Value+(a.Unit.Length>0?" "+a.Unit:""));}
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
    private async Task Edit(Component c){var w=new EditorWindow(store,c); await w.ShowDialog(this);if(w.SavedId is long id){DiscardSearchReturn();search.Text="";var saved=store.List().FirstOrDefault(x=>x.Id==id);if(saved!=null&&!InSelectedCategory(saved)){categoryKey=ItemNode(saved)??0;categoryKeys=new(){categoryKey};}Reload(id);}}
}
