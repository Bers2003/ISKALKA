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
    private readonly TreeView categoryView=new(){Background=Brushes.Transparent};
    private readonly Dictionary<long,TreeViewItem> nodes=new();
    private CategoryTree categoryTree=new(Array.Empty<Category>());
    private HashSet<long>? selectedBranch;
    private HashSet<long> savedExpanded=new();
    private bool rebuildingTree;
    private long categoryKey=-1; // -1 all, 0 uncategorized, positive category ID
    private Grid body=null!;
    private Border categoryFrame=null!;
    private GridSplitter categorySplitter=null!;
    private double categoryWidth=220;
    private bool collapsed;
    private long? SelectedCategoryId=>categoryKey>0?categoryKey:null;
    private string LayoutPath=>Path.Combine(store.DataDirectory,"layout.json");
    private sealed record LayoutState(double CategoryWidth,double ListRatio,bool Collapsed,long CategoryKey,long[] Expanded);
    private void LoadLayout()
    {
        try
        {
            if(File.Exists(LayoutPath)&&JsonSerializer.Deserialize<LayoutState>(File.ReadAllText(LayoutPath)) is {} layout)
            {
                categoryWidth=Math.Clamp(layout.CategoryWidth,150,500);categoryKey=layout.CategoryKey;
                savedExpanded=(layout.Expanded??Array.Empty<long>()).ToHashSet();
                var ratio=Math.Clamp(layout.ListRatio,0.28,0.65);
                body.ColumnDefinitions[2].Width=new GridLength(ratio,GridUnitType.Star);
                body.ColumnDefinitions[4].Width=new GridLength(1-ratio,GridUnitType.Star);
                collapsed=layout.Collapsed;
            }
        }
        catch(Exception e){CrashLog.Write(e);}
        ApplyCategoryVisibility();
    }
    private void SaveLayout()
    {
        try
        {
            if(!collapsed&&body.ColumnDefinitions[0].ActualWidth>=150)categoryWidth=body.ColumnDefinitions[0].ActualWidth;
            var a=body.ColumnDefinitions[2].ActualWidth;var b=body.ColumnDefinitions[4].ActualWidth;
            var expanded=nodes.Where(x=>x.Key>0&&x.Value.IsExpanded).Select(x=>x.Key).ToArray();
            var value=new LayoutState(categoryWidth,a+b>0?a/(a+b):0.4,collapsed,categoryKey,expanded);
            var temp=LayoutPath+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(value));File.Move(temp,LayoutPath,true);
        }
        catch(Exception e){CrashLog.Write(e);}
    }
    private void ToggleCategories()
    {
        if(!collapsed&&body.ColumnDefinitions[0].ActualWidth>=150)categoryWidth=body.ColumnDefinitions[0].ActualWidth;
        collapsed=!collapsed;ApplyCategoryVisibility();
    }
    private void ApplyCategoryVisibility()
    {
        categoryFrame.IsVisible=!collapsed;categorySplitter.IsVisible=!collapsed;
        body.ColumnDefinitions[0].MinWidth=collapsed?0:150;
        body.ColumnDefinitions[0].Width=new GridLength(collapsed?0:categoryWidth);
        body.ColumnDefinitions[1].Width=new GridLength(collapsed?0:GraphiteTheme.Gap);
    }
    private static GridSplitter Splitter()=>new(){Width=GraphiteTheme.Gap,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,Background=Brushes.Transparent,ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext};
    private static Border PanelFrame(Control content,IBrush brush)=>new(){Child=content,Background=brush,BorderBrush=GraphiteTheme.Border,BorderThickness=new Thickness(1),CornerRadius=GraphiteTheme.Radius,ClipToBounds=true};
    private Border BuildCategoryPanel()
    {
        var heading=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto,Auto"),Margin=new Thickness(8)};
        var caption=Ui.Text("Категории",15,true);caption.VerticalAlignment=VerticalAlignment.Center;heading.Children.Add(caption);
        var add=Ui.AsyncButton("+",()=>AddCategory(null));add.Padding=new Thickness(8,5);ToolTip.SetTip(add,"Добавить категорию");Grid.SetColumn(add,1);heading.Children.Add(add);
        var more=new Button{Content="⋯",Padding=new Thickness(8,5),Margin=new Thickness(4,0,0,0)};
        ToolTip.SetTip(more,"Действия с выбранной категорией");
        more.Click+=(_,_)=>{more.ContextMenu=CategoryMenu(categoryKey);more.ContextMenu.Open(more);};Grid.SetColumn(more,2);heading.Children.Add(more);
        var panel=new Grid{RowDefinitions=new RowDefinitions("Auto,*")};panel.Children.Add(heading);Grid.SetRow(categoryView,1);panel.Children.Add(categoryView);
        categoryView.SelectionChanged+=(_,_)=>{
            if(rebuildingTree)return;
            if(categoryView.SelectedItem is TreeViewItem node&&node.Tag is long key){categoryKey=key;UpdateSelectedBranch();RenderResults();}
        };
        categoryView.ContextMenu=new ContextMenu{ItemsSource=new[]{Command("Добавить категорию",()=>AddCategory(null)),Command("Добавить предмет",()=>AddItem(SelectedCategoryId))}};
        return PanelFrame(panel,GraphiteTheme.Surface);
    }
    private void UpdateSelectedBranch()=>selectedBranch=categoryKey>0?categoryTree.Descendants(categoryKey):null;
    private bool InSelectedCategory(Component item)=>categoryKey<0||(categoryKey==0?item.CategoryId==null:item.CategoryId is long cat&&selectedBranch?.Contains(cat)==true);
    private void RebuildCategories()
    {
        var expanded=nodes.Count==0?savedExpanded:nodes.Where(x=>x.Key>0&&x.Value.IsExpanded).Select(x=>x.Key).ToHashSet();
        categoryTree=new CategoryTree(store.Categories());
        if(categoryKey>0&&categoryTree.Get(categoryKey)==null)categoryKey=-1;
        rebuildingTree=true;
        try
        {
            categoryView.Items.Clear();nodes.Clear();
            categoryView.Items.Add(BuildNode(-1,"Все предметы"));
            foreach(var root in categoryTree.Children(null))categoryView.Items.Add(BuildCategoryNode(root,expanded));
            categoryView.Items.Add(BuildNode(0,"Без категории"));
            if(nodes.TryGetValue(categoryKey,out var node))
            {
                for(var parent=categoryTree.Get(categoryKey)?.ParentId;parent is long p;parent=categoryTree.Get(p)?.ParentId)
                    if(nodes.TryGetValue(p,out var ancestor))ancestor.IsExpanded=true;
                categoryView.SelectedItem=node;
            }
            UpdateSelectedBranch();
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
        var header=Ui.Text(title,13);header.TextWrapping=TextWrapping.NoWrap;header.TextTrimming=TextTrimming.CharacterEllipsis;
        ToolTip.SetTip(header,title);
        var node=new TreeViewItem{Header=header,Tag=key,Padding=new Thickness(4),CornerRadius=GraphiteTheme.Radius};
        node.ContextMenu=CategoryMenu(key);nodes[key]=node;
        if(key>0)SetupDrag(header,"iskalka/category",()=>key.ToString());
        DragDrop.SetAllowDrop(node,true);
        node.AddHandler(DragDrop.DragOverEvent,(_,e)=>{
            e.DragEffects=(e.Data.Contains("iskalka/items")||e.Data.Contains("iskalka/category")&&key!=0)?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;
        });
        node.AddHandler(DragDrop.DropEvent,async(_,e)=>{
            e.Handled=true;
            try
            {
                var target=key>0?(long?)key:null;
                if(e.Data.Get("iskalka/items") is string list)
                {
                    var ids=list.Split(',').Select(long.Parse).ToArray();if(ids.Length>0){store.MoveItems(ids,target);categoryKey=key;Reload(ids[0]);}
                }
                else if(key!=0&&e.Data.Get("iskalka/category") is string value&&long.TryParse(value,out var id))
                {store.MoveCategory(id,target);categoryKey=id;Reload();}
            }
            catch(Exception ex){await Ui.Error(this,ex);}
        });
        return node;
    }
    private void SetupDrag(Control control,string format,Func<string> value)
    {
        Point? start=null;
        control.AddHandler(InputElement.PointerPressedEvent,(_,e)=>{
            if(e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)start=e.GetPosition(control);
        },handledEventsToo:true);
        control.PointerReleased+=(_,_)=>start=null;
        control.AddHandler(InputElement.PointerMovedEvent,async(_,e)=>{
            if(start is not Point origin||!e.GetCurrentPoint(control).Properties.IsLeftButtonPressed){start=null;return;}
            var point=e.GetPosition(control);if(Math.Abs(point.X-origin.X)+Math.Abs(point.Y-origin.Y)<8)return;
            start=null;try{var data=new DataObject();data.Set(format,value());await DragDrop.DoDragDrop(e,data,DragDropEffects.Move);}catch(Exception ex){await Ui.Error(this,ex);}
        },handledEventsToo:true);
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
        var list=new List<object>{Command("Добавить предмет",()=>AddItem(key>0?key:null)),Command("Добавить категорию",()=>AddCategory(null))};
        if(key>0)
        {
            list.Add(Command("Добавить подкатегорию",()=>AddCategory(key)));list.Add(Command("Переименовать",()=>RenameCategory(key)));
            list.Add(DestinationMenu("Переместить категорию",target=>{store.MoveCategory(key,target);categoryKey=key;Reload();},categoryTree.Descendants(key),true));
            list.Add(new Separator());
            list.Add(Command("Удалить категорию",()=>RemoveCategory(key)));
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
            Command("Добавить предмет",()=>AddItem(SelectedCategoryId)),
            Command("Редактировать",()=>Edit(item)),
            ActionCommand("Дублировать",()=>{var id=store.Duplicate(item.Id);search.Text="";Reload(id);}),
            new Separator(),
            DestinationMenu("Переместить в…",target=>{var ids=ItemTargets(item);store.MoveItems(ids,target);categoryKey=target??0;Reload(ids[0]);},new(),false),
            ActionCommand("Увеличить количество +1",()=>{store.ChangeQuantity(ItemTargets(item),1);Reload(item.Id);}),
            ActionCommand("Уменьшить количество −1",()=>{store.ChangeQuantity(ItemTargets(item),-1);Reload(item.Id);}),
            new Separator(),Command("Удалить",()=>RemoveItems(ItemTargets(item)))
        }};
    }
    private MenuItem DestinationMenu(string title,Action<long?> move,HashSet<long> excluded,bool category)
    {
        MenuItem Branch(Category c)
        {
            var children=categoryTree.Children(c.Id).Where(x=>!excluded.Contains(x.Id)).ToArray();
            if(children.Length==0)return ActionCommand(c.Name,()=>move(c.Id));
            return new MenuItem{Header=c.Name,ItemsSource=new object[]{ActionCommand("Переместить сюда",()=>move(c.Id)),new Separator()}.Concat(children.Select(Branch)).ToArray()};
        }
        // Build the destination tree only when the submenu is opened, not for every visible row/category.
        var menu=new MenuItem{Header=title,ItemsSource=new[]{new MenuItem{Header="…",IsEnabled=false}}};
        bool loaded=false;
        menu.SubmenuOpened+=(_,_)=>{
            if(loaded)return;loaded=true;
            menu.ItemsSource=new object[]{ActionCommand(category?"В корень":"Без категории",()=>move(null)),new Separator()}.Concat(categoryTree.Children(null).Where(c=>!excluded.Contains(c.Id)).Select(Branch)).ToArray();
        };
        return menu;
    }
    private Task AddItem(long? category)=>Edit(Component.Empty with{CategoryId=category,Quantity=1});
    private async Task<string?> AskName(string title,string current="")
    {
        var window=new Window{Title=title,Width=420,SizeToContent=SizeToContent.Height,CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        WindowChrome.Configure(window,true);var input=new TextBox{Text=current,Watermark="Название категории"};
        var save=Ui.Primary("Сохранить",()=>{if(!string.IsNullOrWhiteSpace(input.Text))window.Close(input.Text.Trim());});
        window.Content=new Border{Padding=new Thickness(16),Child=Ui.Stack(input,Ui.Row(Ui.Button("Отмена",()=>window.Close(null)),save))};
        window.Opened+=(_,_)=>{input.Focus();input.SelectAll();};
        input.KeyDown+=(_,e)=>{if(e.Key==Key.Enter&&!string.IsNullOrWhiteSpace(input.Text)){window.Close(input.Text.Trim());e.Handled=true;}};
        return await window.ShowDialog<string?>(this);
    }
    private async Task AddCategory(long? parent)
    {
        var name=await AskName(parent==null?"Новая категория":"Новая подкатегория");if(name==null)return;
        categoryKey=store.AddCategory(name,parent);Reload();
    }
    private async Task RenameCategory(long id)
    {
        var current=categoryTree.Get(id);if(current==null)return;
        var name=await AskName("Переименовать категорию",current.Name);if(name==null)return;
        store.RenameCategory(id,name);Reload();
    }
    private async Task RemoveItems(long[] ids)
    {
        if(!await Ui.Confirm(this,"Удаление",$"Удалить выбранные предметы ({ids.Length}) и их вложения?"))return;
        store.DeleteItems(ids);Reload();
    }
    private async Task RemoveCategory(long id)
    {
        var current=categoryTree.Get(id);if(current==null)return;
        var branch=categoryTree.Descendants(id);int count=items.Count(i=>i.CategoryId is long c&&branch.Contains(c));
        var window=new Window{Title="Удаление категории",Width=560,SizeToContent=SizeToContent.Height,CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        WindowChrome.Configure(window,true);
        var content=Ui.Stack(Ui.Text($"Удалить «{current.Name}»?",18,true),Ui.Text($"Предметов: {count} · Подкатегорий: {branch.Count-1}"),
            Ui.Text("Только категория: предметы и подкатегории перейдут на уровень выше. В корне предметы перейдут в «Без категории»."),
            Ui.Primary("Только категорию",()=>window.Close(1)),
            Ui.Text("Категория с содержимым: будут удалены все вложенные категории, предметы, фотографии и документы."),
            Ui.Button("Категорию с содержимым",()=>window.Close(2)),Ui.Button("Отмена",()=>window.Close(0)));
        window.Content=new Border{Padding=new Thickness(16),Child=content};var choice=await window.ShowDialog<int>(this);if(choice==0)return;
        store.DeleteCategory(id,choice==2);categoryKey=current.ParentId??-1;Reload();
    }
}
