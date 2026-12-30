using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Iskalka.Core;
using System.Text.Json;

namespace Iskalka;

public sealed partial class MainWindow
{
    private readonly TreeView categoryView=new(){Background=Brushes.Transparent,SelectionMode=SelectionMode.Multiple};
    private HashSet<long> categoryKeys=new(){-1};
    private long? categoryAnchor;
    private readonly Dictionary<long,TreeViewItem> nodes=new();
    private CategoryTree categoryTree=new(Array.Empty<Category>());
    private HashSet<long>? selectedBranch;
    private HashSet<long> savedExpanded=new();
    private bool rebuildingTree;
    private long categoryKey=-1; // -1 all, 0 uncategorized, positive category ID
    private Grid body=null!;
    private const double NavigationTabWidth=116, NavigationTabHeight=32, NavigationTabGap=4;
    private const double NavigationMinimumWidth=NavigationTabWidth*2+NavigationTabGap+2*GraphiteTheme.Gap+2; // panel borders
    private double categoryWidth=NavigationMinimumWidth;
    private bool storageMode;
    private Button categoryTab=null!,storageTab=null!;
    private sealed record NavSnapshot(long Key,long[] Selected,long[] Expanded);
    private NavSnapshot otherNavigation=new(-1,new[]{-1L},Array.Empty<long>());
    private long? SelectedNavigationId=>categoryKey>0?categoryKey:null;
    private string NodeKind=>storageMode?"место хранения":"категорию";
    private long? ItemNode(Component item)=>storageMode?item.LocationId:item.CategoryId;
    private string Unassigned=>storageMode?"Без места хранения":"Без категории";
    private CategoryTree ActiveTree()=>new(storageMode?store.Locations():store.Categories());
    private NavSnapshot Snapshot()=>new(categoryKey,categoryKeys.ToArray(),nodes.Where(x=>x.Key>0&&x.Value.IsExpanded).Select(x=>x.Key).ToArray());
    private void SwitchMode(bool storage)
    {
        if(storageMode==storage)return;CancelGesture();
        var selected=Selected;var current=Snapshot();storageMode=storage;categoryKey=otherNavigation.Key;categoryKeys=otherNavigation.Selected.ToHashSet();savedExpanded=otherNavigation.Expanded.ToHashSet();
        otherNavigation=current;categoryAnchor=null;
        if(selected!=null){categoryKey=ItemNode(selected)??0;categoryKeys=new(){categoryKey};}
        rebuildingTree=true;try{categoryView.Items.Clear();nodes.Clear();}finally{rebuildingTree=false;}
        UpdateTabs();RebuildCategories();RevealNavigation();RenderResults(selected?.Id);CommitSearchPosition();
    }
    private void FollowSearchSelection()
    {
        // Only a user selection during the global search moves the visible tree.
        // Do not re-render the result list: navigation is informational until search is cleared.
        if(refreshing||!searchRendered||string.IsNullOrWhiteSpace(search.Text)||Selected is not {} item)return;
        long key=ItemNode(item)??0;
        if(!nodes.ContainsKey(key))return;
        for(var parent=categoryTree.Get(key)?.ParentId;parent is long p;parent=categoryTree.Get(p)?.ParentId)
            if(nodes.TryGetValue(p,out var ancestor))ancestor.IsExpanded=true;
        if(categoryKeys.Count!=1||categoryKey!=key)SelectCategories(new[]{key},key,false);
        categoryAnchor=key;
        RevealNavigation();CommitSearchPosition();
    }
    private void RevealNavigation()
    {
        // Recreated tree containers are laid out asynchronously; reveal the actual selected node.
        if(nodes.TryGetValue(categoryKey,out var node))
            Avalonia.Threading.Dispatcher.UIThread.Post(()=>{
                if(nodes.TryGetValue(categoryKey,out var current)&&ReferenceEquals(current,node))node.BringIntoView();
            },Avalonia.Threading.DispatcherPriority.Loaded);
    }
    private void UpdateTabs()
    {
        categoryTab.Classes.Remove("primary");storageTab.Classes.Remove("primary");(storageMode?storageTab:categoryTab).Classes.Add("primary");
        categoryView.ContextMenu=new ContextMenu{ItemsSource=new[]{Command("Добавить "+NodeKind,()=>AddCategory(null)),Command("Добавить предмет",()=>AddItem(SelectedNavigationId))}};
    }
    private string LayoutPath=>Path.Combine(store.DataDirectory,"layout.json");
    private sealed record LayoutState(double CategoryWidth,double ListRatio,bool Collapsed,long CategoryKey,long[] Expanded,long[]? Selected=null,bool StorageMode=false,NavSnapshot? Other=null);
    private void LoadLayout()
    {
        try
        {
            if(File.Exists(LayoutPath)&&JsonSerializer.Deserialize<LayoutState>(File.ReadAllText(LayoutPath)) is {} layout)
            {
                categoryWidth=Math.Clamp(layout.CategoryWidth,NavigationMinimumWidth,500);categoryKey=layout.CategoryKey;categoryKeys=(layout.Selected??new[]{categoryKey}).ToHashSet();
                savedExpanded=(layout.Expanded??Array.Empty<long>()).ToHashSet();
                var ratio=Math.Clamp(layout.ListRatio,0.28,0.65);
                body.ColumnDefinitions[2].Width=new GridLength(ratio,GridUnitType.Star);
                body.ColumnDefinitions[4].Width=new GridLength(1-ratio,GridUnitType.Star);
                storageMode=layout.StorageMode;otherNavigation=layout.Other??otherNavigation;
            }
        }
        catch(Exception e){CrashLog.Write(e);}
        body.ColumnDefinitions[0].Width=new GridLength(categoryWidth);UpdateTabs();
    }
    private void SaveLayout()
    {
        try
        {
            if(body.ColumnDefinitions[0].ActualWidth>=NavigationMinimumWidth)categoryWidth=body.ColumnDefinitions[0].ActualWidth;
            var a=body.ColumnDefinitions[2].ActualWidth;var b=body.ColumnDefinitions[4].ActualWidth;
            var expanded=nodes.Where(x=>x.Key>0&&x.Value.IsExpanded).Select(x=>x.Key).ToArray();
            var value=new LayoutState(categoryWidth,a+b>0?a/(a+b):0.4,false,categoryKey,expanded,categoryKeys.ToArray(),storageMode,otherNavigation);
            var temp=LayoutPath+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(value));File.Move(temp,LayoutPath,true);
        }
        catch(Exception e){CrashLog.Write(e);}
    }
    private static GridSplitter Splitter()=>new(){Width=GraphiteTheme.Gap,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,Background=Brushes.Transparent,ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext};
    private static Border PanelFrame(Control content,IBrush brush)=>new(){Child=content,Background=brush,BorderBrush=GraphiteTheme.Border,BorderThickness=new Thickness(1),CornerRadius=GraphiteTheme.Radius,ClipToBounds=true};
    private Border BuildCategoryPanel()
    {
        var heading=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto,Auto"),Margin=new Thickness(8)};
        var caption=Ui.Text("Навигация",15,true);caption.VerticalAlignment=VerticalAlignment.Center;heading.Children.Add(caption);
        var add=Ui.PanelButton("+",()=>AddCategory(null));ToolTip.SetTip(add,"Добавить узел дерева");Grid.SetColumn(add,1);heading.Children.Add(add);
        var more=Ui.PanelButton("⋯",()=>Task.CompletedTask);more.Margin=new Thickness(4,0,0,0);
        ToolTip.SetTip(more,"Действия с выбранным узлом");
        more.Click+=(_,_)=>{more.ContextMenu=CategoryMenu(categoryKey);more.ContextMenu.Open(more);};Grid.SetColumn(more,2);heading.Children.Add(more);
        var tabs=new Grid{HorizontalAlignment=HorizontalAlignment.Center,Width=NavigationTabWidth*2+NavigationTabGap,
            ColumnDefinitions=new ColumnDefinitions{new ColumnDefinition{Width=new GridLength(NavigationTabWidth)},new ColumnDefinition{Width=new GridLength(NavigationTabGap)},new ColumnDefinition{Width=new GridLength(NavigationTabWidth)}},
            Margin=new Thickness(GraphiteTheme.Gap,0,GraphiteTheme.Gap,GraphiteTheme.Gap)};
        categoryTab=Ui.Button("Категории",()=>SwitchMode(false));storageTab=Ui.Button("Места хранения",()=>SwitchMode(true));
        foreach(var b in new[]{categoryTab,storageTab})
        {
            b.Width=NavigationTabWidth;b.Height=NavigationTabHeight;b.MinWidth=NavigationTabWidth;b.MinHeight=NavigationTabHeight;
            b.Padding=new Thickness(4,0);b.HorizontalAlignment=HorizontalAlignment.Center;b.VerticalAlignment=VerticalAlignment.Center;
            b.HorizontalContentAlignment=HorizontalAlignment.Center;b.VerticalContentAlignment=VerticalAlignment.Center;b.FontSize=12;
            b.Content=new TextBlock{Text=b.Content?.ToString(),TextWrapping=TextWrapping.NoWrap,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        }
        tabs.Children.Add(categoryTab);Grid.SetColumn(storageTab,2);tabs.Children.Add(storageTab);
        var panel=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,*")};panel.Children.Add(heading);Grid.SetRow(tabs,1);panel.Children.Add(tabs);Grid.SetRow(categoryView,2);panel.Children.Add(categoryView);
        categoryView.SelectionChanged+=(_,_)=>{
            if(rebuildingTree)return;
            categoryKeys=categoryView.SelectedItems?.OfType<TreeViewItem>().Select(n=>(long)n.Tag!).ToHashSet()??new();
            categoryKey=categoryView.SelectedItem is TreeViewItem node&&node.Tag is long key?key:categoryKeys.FirstOrDefault(-1);
            if(categoryKeys.Count==0)categoryKeys.Add(-1);UpdateSelectedBranch();RenderResults();
        };
        UpdateTabs();
        return PanelFrame(panel,GraphiteTheme.Surface);
    }
    private void UpdateSelectedBranch()=>selectedBranch=categoryKeys.Where(k=>k>0).SelectMany(categoryTree.Descendants).ToHashSet();
    private bool InSelectedCategory(Component item)=>categoryKeys.Contains(-1)||(ItemNode(item) is long id?selectedBranch?.Contains(id)==true:categoryKeys.Contains(0));
    private void SelectCategories(IEnumerable<long> keys,long primary,bool render=true)
    {
        var kept=keys.Where(nodes.ContainsKey).Distinct().ToArray();if(kept.Length==0)kept=new[]{-1L};
        categoryKey=kept.Contains(primary)?primary:kept[0];categoryKeys=kept.ToHashSet();
        var previous=rebuildingTree;rebuildingTree=true;
        try
        {
            categoryView.SelectedItems!.Clear();
            foreach(var key in kept.OrderBy(k=>k==categoryKey?0:1))categoryView.SelectedItems.Add(nodes[key]);
        }
        finally{rebuildingTree=previous;}
        UpdateSelectedBranch();if(render)RenderResults();
    }
    private long[] CategoryTargets(long key)
    {
        if(key<=0)return Array.Empty<long>();
        return categoryKeys.Contains(key)?categoryKeys.Where(k=>k>0).ToArray():new[]{key};
    }
    private void RebuildCategories()
    {
        var expanded=nodes.Count==0?savedExpanded:nodes.Where(x=>x.Key>0&&x.Value.IsExpanded).Select(x=>x.Key).ToHashSet();
        categoryTree=ActiveTree();
        if(categoryKey>0&&categoryTree.Get(categoryKey)==null)categoryKey=-1;
        var restore=categoryKeys.Contains(categoryKey)?categoryKeys.Where(k=>k<=0||categoryTree.Get(k)!=null).ToArray():new[]{categoryKey};
        rebuildingTree=true;
        try
        {
            categoryView.Items.Clear();nodes.Clear();
            categoryView.Items.Add(BuildNode(-1,"Все предметы"));
            foreach(var root in categoryTree.Children(null))categoryView.Items.Add(BuildCategoryNode(root,expanded));
            categoryView.Items.Add(BuildNode(0,Unassigned));
            foreach(var key in restore)
                for(var parent=categoryTree.Get(key)?.ParentId;parent is long p;parent=categoryTree.Get(p)?.ParentId)
                    if(nodes.TryGetValue(p,out var ancestor))ancestor.IsExpanded=true;
            SelectCategories(restore,categoryKey,false);
        }
        finally{rebuildingTree=false;}
    }
    private TreeViewItem BuildCategoryNode(Category cat,HashSet<long> expanded)
    {
        var node=BuildNode(cat.Id,cat.Name);node.IsExpanded=expanded.Contains(cat.Id);
        foreach(var child in categoryTree.Children(cat.Id))node.Items.Add(BuildCategoryNode(child,expanded));
        return node;
    }
    private TreeViewItem BuildNode(long key,string title)
    {
        var text=Ui.Text(title,13);text.TextWrapping=TextWrapping.NoWrap;text.TextTrimming=TextTrimming.CharacterEllipsis;
        var header=new Border{Child=text,Background=Brushes.Transparent,CornerRadius=new CornerRadius(0),Padding=new Thickness(3,2)};
        ToolTip.SetTip(header,title);
        var node=new TreeViewItem{Header=header,Tag=key,Padding=new Thickness(4),CornerRadius=new CornerRadius(0)};
        node.ContextMenu=CategoryMenu(key);nodes[key]=node;
        return node;
    }
    private MenuItem Command(string title,Func<Task> action)
    {
        var item=new MenuItem{Header=title};
        item.Click+=async(_,e)=>{e.Handled=true;try{await action();}catch(Exception ex){await Ui.Error(this,ex);}};
        return item;
    }
    private MenuItem ActionCommand(string title,Action action)=>Command(title,()=>{action();return Task.CompletedTask;});
    private ContextMenu CategoryMenu(long key)
    {
        var list=new List<object>{Command("Добавить предмет",()=>AddItem(key>0?key:null)),Command("Добавить "+NodeKind,()=>AddCategory(null))};
        if(key>0)
        {
            list.Add(Command(storageMode?"Добавить вложенное место":"Добавить подкатегорию",()=>AddCategory(key)));list.Add(Command("Переименовать",()=>RenameCategory(key)));
            list.Add(DestinationMenu(storageMode?"Переместить место":"Переместить категорию",target=>MoveCategoryGroup(CategoryTargets(key),target),()=>CategoryTargets(key).SelectMany(categoryTree.Descendants).ToHashSet(),true));
            list.Add(new Separator());
            if(!storageMode)list.Add(Command("Характеристики категории…",()=>ManageAttributes(key)));
            list.Add(Command(storageMode?"Удалить место":"Удалить категорию",()=>RemoveCategories(CategoryTargets(key))));
        }
        list.Add(new Separator());
        list.Add(ActionCommand("Развернуть все",()=>{foreach(var n in nodes.Values)n.IsExpanded=true;}));
        list.Add(ActionCommand("Свернуть все",()=>{foreach(var n in nodes.Values)n.IsExpanded=false;}));
        return new ContextMenu{ItemsSource=list};
    }
    private long[] ItemTargets(Component item)
    {
        var selected=results.SelectedItems?.OfType<Component>().Select(c=>c.Id).ToArray()??Array.Empty<long>();
        return selected.Contains(item.Id)?selected:new[]{item.Id};
    }
    private ContextMenu ItemMenu(Component item)
    {
        return new ContextMenu{ItemsSource=new object[]{
            Command("Добавить предмет",()=>AddItem(SelectedNavigationId)),
            Command("Редактировать",()=>Edit(item)),
            ActionCommand("Дублировать",()=>{var id=store.Duplicate(item.Id);DiscardSearchReturn();search.Text="";Reload(id);}),
            new Separator(),
            DestinationMenu("Переместить в категорию…",target=>MoveItemGroup(ItemTargets(item),target,false),()=>new HashSet<long>(),false,()=>new CategoryTree(store.Categories()),"Без категории"),
            DestinationMenu("Переместить в место хранения…",target=>MoveItemGroup(ItemTargets(item),target,true),()=>new HashSet<long>(),false,()=>new CategoryTree(store.Locations()),"Без места хранения"),
            Command("История количества",()=>ShowQuantityHistory(item)),
            ActionCommand("Увеличить количество +1",()=>{store.ChangeQuantity(ItemTargets(item),1);Reload(item.Id);}),
            ActionCommand("Уменьшить количество −1",()=>{store.ChangeQuantity(ItemTargets(item),-1);Reload(item.Id);}),
            new Separator(),Command("Удалить",()=>RemoveItems(ItemTargets(item)))
        }};
    }
    private MenuItem DestinationMenu(string title,Action<long?> move,Func<HashSet<long>> getExcluded,bool category,Func<CategoryTree>? getTree=null,string? rootLabel=null)
    {
        HashSet<long> excluded=new();CategoryTree tree=categoryTree;
        MenuItem Branch(Category c)
        {
            var children=tree.Children(c.Id).Where(x=>!excluded.Contains(x.Id)).ToArray();
            if(children.Length==0)return ActionCommand(c.Name,()=>move(c.Id));
            return new MenuItem{Header=c.Name,ItemsSource=new object[]{ActionCommand("Переместить сюда",()=>move(c.Id)),new Separator()}.Concat(children.Select(Branch)).ToArray()};
        }
        // Build the destination tree only when the submenu is opened, not for every visible row/category.
        var menu=new MenuItem{Header=title,ItemsSource=new[]{new MenuItem{Header="…",IsEnabled=false}}};
        menu.SubmenuOpened+=(_,e)=>{
            if(!ReferenceEquals(e.Source,menu))return;excluded=getExcluded();tree=getTree?.Invoke()??categoryTree;
            menu.ItemsSource=new object[]{ActionCommand(rootLabel??(category?"В корень":Unassigned),()=>move(null)),new Separator()}.Concat(tree.Children(null).Where(c=>!excluded.Contains(c.Id)).Select(Branch)).ToArray();
        };
        return menu;
    }
    private Task AddItem(long? key)=>Edit(Component.Empty with{CategoryId=storageMode?null:key,LocationId=storageMode?key:null,Quantity=1});
    private void MoveItemGroup(long[] ids,long? target,bool storage)
    {
        if(ids.Length==0)return;
        if(storage)store.MoveItemsToLocation(ids,target);else store.MoveItems(ids,target);
        SwitchMode(storage);categoryKey=target??0;categoryKeys=new(){categoryKey};Reload(ids[0]);SelectItems(ids,ids[0]);
    }
    private async Task<string?> AskName(string title,string current="")
    {
        var window=new Window{Title=title,Width=420,SizeToContent=SizeToContent.Height,CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        WindowChrome.Configure(window,true);var input=new TextBox{Text=current,Watermark="Название"};
        var save=Ui.Primary("Сохранить",()=>{if(!string.IsNullOrWhiteSpace(input.Text))window.Close(input.Text.Trim());});
        window.Content=new Border{Padding=new Thickness(16),Child=Ui.Stack(input,Ui.Row(Ui.Button("Отмена",()=>window.Close(null)),save))};
        window.Opened+=(_,_)=>{input.Focus();input.SelectAll();};
        input.KeyDown+=(_,e)=>{if(e.Key==Key.Enter&&!string.IsNullOrWhiteSpace(input.Text)){window.Close(input.Text.Trim());e.Handled=true;}};
        return await window.ShowDialog<string?>(this);
    }
    private async Task AddCategory(long? parent)
    {
        var name=await AskName(storageMode?"Новое место хранения":parent==null?"Новая категория":"Новая подкатегория");if(name==null)return;
        categoryKey=storageMode?store.AddLocation(name,parent):store.AddCategory(name,parent);categoryKeys=new(){categoryKey};Reload();
    }
    private async Task RenameCategory(long id)
    {
        var current=categoryTree.Get(id);if(current==null)return;
        var name=await AskName(storageMode?"Переименовать место":"Переименовать категорию",current.Name);if(name==null)return;
        if(storageMode)store.RenameLocation(id,name);else store.RenameCategory(id,name);Reload();
    }
    private async Task RemoveItems(long[] ids)
    {
        if(!await Ui.Confirm(this,"Удаление",$"Удалить выбранные предметы ({ids.Length}) и их вложения?"))return;
        store.DeleteItems(ids);Reload();
    }
    private void MoveCategoryGroup(long[] ids,long? target)
    {
        var roots=categoryTree.TopLevelSelection(ids);if(roots.Count==0)return;
        if(storageMode)store.MoveLocations(ids,target);else store.MoveCategories(ids,target);categoryKey=roots.First();categoryKeys=roots;Reload();
    }
    private async Task RemoveCategories(long[] ids)
    {
        if(ids.Length==0)return;
        if(storageMode){if(await Ui.Confirm(this,"Удаление места хранения","Удалить выбранные места? Предметы и вложенные места будут перенесены на уровень выше, сами предметы не удаляются.")){store.DeleteLocations(ids);categoryKey=-1;categoryKeys=new(){-1};Reload();}return;}
        var branch=ids.SelectMany(categoryTree.Descendants).ToHashSet();int count=items.Count(i=>i.CategoryId is long c&&branch.Contains(c));
        var title=ids.Length==1?$"«{categoryTree.Get(ids[0])?.Name}»":$"выбранные категории ({ids.Length})";
        var window=new Window{Title="Удаление категории",Width=560,SizeToContent=SizeToContent.Height,CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        WindowChrome.Configure(window,true);
        var content=Ui.Stack(Ui.Text($"Удалить {title}?",18,true),Ui.Text($"Предметов в ветках: {count} · Категорий в ветках: {branch.Count}"),
            Ui.Text("Только категория: предметы и подкатегории перейдут на уровень выше. В корне предметы перейдут в «Без категории»."),
            Ui.Primary("Только категорию",()=>window.Close(1)),
            Ui.Text("Категория с содержимым: будут удалены все вложенные категории, предметы, фотографии и документы."),
            Ui.Button("Категорию с содержимым",()=>window.Close(2)),Ui.Button("Отмена",()=>window.Close(0)));
        window.Content=new Border{Padding=new Thickness(16),Child=content};var choice=await window.ShowDialog<int>(this);if(choice==0)return;
        store.DeleteCategories(ids,choice==2);categoryKey=-1;categoryKeys=new(){-1};Reload();
    }
}
