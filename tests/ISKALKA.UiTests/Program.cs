using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Iskalka;
using Iskalka.Core;
using System.Reflection;

// Run UI layout/selection/render lifecycle headlessly without accessing a user's desktop.
internal static class Program
{
    [STAThread] public static void Main(string[] args)
    {
        AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).UseSkia().SetupWithoutStarting();
        var root=Path.Combine(Path.GetTempPath(),"ISKALKA-ui-tests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            var dataDirectory=Path.Combine(root,"data");
            if(args.Length>0)
            {
                var source=Path.GetFullPath(args[0]);Directory.CreateDirectory(dataDirectory);
                foreach(var f in Directory.GetFiles(source,"*",SearchOption.AllDirectories))
                {
                    var dest=Path.Combine(dataDirectory,Path.GetRelativePath(source,f));Directory.CreateDirectory(Path.GetDirectoryName(dest)!);File.Copy(f,dest);
                }
            }
            using var store=new CatalogStore(dataDirectory);
            // Valid BMP, generated for tests; no personal material in the repository.
            var photo=Path.Combine(root,"photo.bmp");using(var f=new BinaryWriter(File.Create(photo)))
            {f.Write((ushort)0x4D42);f.Write(70);f.Write(0);f.Write(54);f.Write(40);f.Write(2);f.Write(2);f.Write((ushort)1);f.Write((ushort)24);f.Write(0);f.Write(16);f.Write(0);f.Write(0);f.Write(0);f.Write(0);f.Write(new byte[16]);}
            long rootCat=0,subCat=0,tools=0,spare=0,target=0,workshop=0,drawer=0,garage=0;
            if(args.Length==0){rootCat=store.AddCategory("Электроника");subCat=store.AddCategory("Дисплеи",rootCat);tools=store.AddCategory("A-Tools");spare=store.AddCategory("B-Spare");target=store.AddCategory("C-Target");workshop=store.AddLocation("Мастерская");drawer=store.AddLocation("Ящик 3",workshop);garage=store.AddLocation("Гараж");store.AddAttribute(rootCat,"Напряжение","number","В");}
            if(args.Length==0)for(int i=0;i<54;i++)store.Save(Component.Empty with{Name=i%2==0?"Arduino Mega "+i:"Nokia 5110 "+i,Description=i%2==0?"I2C":"PCD8544",Quantity=1,CategoryId=i%2==0?rootCat:subCat,LocationId=i%2==0?drawer:garage},new[]{new PendingAttachment(photo,"photo.bmp",true)},Array.Empty<long>());
            var expectedIndex=new SearchIndex(store.List());
            if(args.Length==0)File.WriteAllText(Path.Combine(dataDirectory,"layout.json"),"{\"CategoryWidth\":220,\"ListRatio\":0.4,\"Collapsed\":true,\"CategoryKey\":-1,\"Expanded\":[]}");
            var win=new MainWindow(store);win.Show();Dispatcher.UIThread.RunJobs();
            var search=(TextBox)typeof(MainWindow).GetField("search",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
            var results=(ListBox)typeof(MainWindow).GetField("results",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
            var render=typeof(MainWindow).GetMethod("RenderResults",BindingFlags.Instance|BindingFlags.NonPublic)!;
            // Check the *first* mouse movement before any query, not only after the search has been used.
            var focusTarget=(Button)typeof(MainWindow).GetField("categoryTab",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
            var searchFrame=(Border)typeof(MainWindow).GetField("searchFrame",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
            var startupClear=(Button)typeof(MainWindow).GetField("clearSearch",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
            void SearchLayout(){Dispatcher.UIThread.RunJobs();win.CaptureRenderedFrame()?.Dispose();Dispatcher.UIThread.RunJobs();}
            void CheckSearchSurface(bool focused)
            {
                SearchLayout();
                if(search.IsFocused!=focused)throw new Exception($"Search focus mismatch: expected {focused}, actual {search.IsFocused}");
                var templateBorder=search.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Name=="PART_BorderElement")??throw new Exception("Search template border missing");
                if(templateBorder.BorderThickness.Top!=0||templateBorder.Background is not Avalonia.Media.ISolidColorBrush transparent||transparent.Color.A!=0)throw new Exception($"Search template should have no visible chrome: {templateBorder.Background}, {templateBorder.BorderThickness}");
                var frame=searchFrame;
                if(frame.BorderBrush is not Avalonia.Media.ISolidColorBrush border||border.Color!=Avalonia.Media.Color.Parse("#484848")||frame.BorderThickness.Top!=1)
                    throw new Exception($"Search border changed: {frame.BorderBrush}, {frame.BorderThickness}");
                if(frame.Background is not Avalonia.Media.ISolidColorBrush fill||fill.Color!=Avalonia.Media.Color.Parse("#191919"))
                    throw new Exception($"Search fill focus mismatch: focus={focused}, actual={frame.Background}");
            }
            SearchLayout();
            if(!search.IsFocused)throw new Exception("Search must receive focus on launch");
            if(results.SelectedItem!=null)throw new Exception("No automatic selection on launch");
            win.KeyTextInput("ар");SearchLayout();
            if(search.Text!="ар")throw new Exception("Typing immediately after launch");
            search.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape});SearchLayout();
            if(!search.IsFocused||!string.IsNullOrEmpty(search.Text))throw new Exception("Escape clears initial query");
            focusTarget.Focus();SearchLayout();
            Point searchPoint=search.TranslatePoint(new Point(20,search.Bounds.Height/2),win)!.Value;
            Point clearPoint=startupClear.TranslatePoint(new Point(startupClear.Bounds.Width/2,startupClear.Bounds.Height/2),win)!.Value;
            var outside=new Point(20,120);
            if(startupClear.IsEnabled||startupClear.IsHitTestVisible)throw new Exception("Idle clear area must not intercept pointer");
            foreach(var p in new[]{outside,searchPoint,clearPoint,searchPoint,clearPoint,outside}){win.MouseMove(p,RawInputModifiers.None);CheckSearchSurface(false);}
            search.Focus();CheckSearchSurface(true);
            foreach(var p in new[]{searchPoint,clearPoint,outside}){win.MouseMove(p,RawInputModifiers.None);CheckSearchSurface(true);}
            focusTarget.Focus();CheckSearchSurface(false);
            // Committed text, including Cyrillic, is redirected from a focused navigation control.
            win.KeyTextInput("ардуино");SearchLayout();
            if(!search.IsFocused||search.Text!="ардуино")throw new Exception("Global Cyrillic text input from navigation");
            win.KeyTextInput(" 5");SearchLayout();
            if(search.Text!="ардуино 5")throw new Exception("Text must continue in search exactly once");
            search.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape});SearchLayout();
            focusTarget.Focus();var emptyEsc=new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape};focusTarget.RaiseEvent(emptyEsc);SearchLayout();
            if(!emptyEsc.Handled||!search.IsFocused||!string.IsNullOrEmpty(search.Text))throw new Exception("Esc on empty query returns search focus");
            Console.WriteLine("PASS: Initial typing, global Unicode text input, empty Escape, stable search appearance");
            var queries=new[]{"а","ар","ард","арду","ардуи","ардуин","ардуино","ardunio","ардунио","PCD8544","ш2с","", "нет совпадений"};
            for(int cycle=0;cycle<15;cycle++)foreach(var q in queries)
            {
                search.Text=q;render.Invoke(win,new object?[]{null});Dispatcher.UIThread.RunJobs();
                var items=results.ItemsSource!.Cast<Component>().ToArray();
                var expected=expectedIndex.Search(q);
                if(string.IsNullOrWhiteSpace(q))
                {
                    var inBranch=typeof(MainWindow).GetMethod("InSelectedCategory",BindingFlags.Instance|BindingFlags.NonPublic)!;
                    expected=expected.Where(h=>(bool)inBranch.Invoke(win,new object[]{h.Item})!).ToArray();
                }
                if(!items.Select(c=>c.Id).SequenceEqual(expected.Select(h=>h.Item.Id)))throw new Exception("UI result mismatch: "+q);
                if(args.Length==0&&(q=="ардуино"||q=="ardunio"||q=="ардунио"||q=="PCD8544")&&items.Length!=27)throw new Exception("Search count: "+q);
                if(q=="нет совпадений"&&items.Length!=0)throw new Exception("Empty result count");
                if(items.Length>1){results.SelectedIndex=items.Length-1;Dispatcher.UIThread.RunJobs();}
            }
            if(args.Length==0)
            {
                var tree=(TreeView)typeof(MainWindow).GetField("categoryView",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
                var nodes=(Dictionary<long,TreeViewItem>)typeof(MainWindow).GetField("nodes",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
                search.Text="";render.Invoke(win,new object?[]{null});nodes[rootCat].IsExpanded=true;tree.SelectedItem=nodes[subCat];Dispatcher.UIThread.RunJobs();render.Invoke(win,new object?[]{null});
                if(results.ItemsSource!.Cast<Component>().Count()!=27)throw new Exception("Nested category filter");
                var original=results.ItemsSource!.Cast<Component>().Last();results.SelectedItem=original;Dispatcher.UIThread.RunJobs();
                search.Text="ардуино";render.Invoke(win,new object?[]{null});
                if(results.ItemsSource!.Cast<Component>().Count()!=27||results.ItemsSource!.Cast<Component>().Any(c=>c.CategoryId!=rootCat)||!ReferenceEquals(tree.SelectedItem,nodes[subCat]))throw new Exception("Global search must find items outside selected category without changing navigation");
                if(results.SelectedItem!=null)throw new Exception("New search must not auto-select a result");
                search.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape});Dispatcher.UIThread.RunJobs();
                if(results.ItemsSource!.Cast<Component>().Count()!=27||results.ItemsSource!.Cast<Component>().Any(c=>c.CategoryId!=subCat)||!ReferenceEquals(tree.SelectedItem,nodes[subCat])||(results.SelectedItem as Component)?.Id!=original.Id)throw new Exception("Escape without selection must restore original category and item");
                search.Text="ардуино";render.Invoke(win,new object?[]{null});
                var searchHit=results.ItemsSource!.Cast<Component>().Last();results.SelectedItem=searchHit;Dispatcher.UIThread.RunJobs();
                if(!ReferenceEquals(tree.SelectedItem,nodes[rootCat])||(results.SelectedItem as Component)?.Id!=searchHit.Id||results.ItemsSource!.Cast<Component>().Count()!=27)throw new Exception("Selecting a global result must follow its category in the current tab");
                search.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape});Dispatcher.UIThread.RunJobs();
                if(results.ItemsSource!.Cast<Component>().Count()!=54||!ReferenceEquals(tree.SelectedItem,nodes[rootCat])||(results.SelectedItem as Component)?.Id!=searchHit.Id)throw new Exception("Escape after selection must keep the found item and its category");
                tree.SelectedItem=nodes[subCat];Dispatcher.UIThread.RunJobs();
                search.Text="   ";render.Invoke(win,new object?[]{null});
                if(results.ItemsSource!.Cast<Component>().Count()!=27||results.ItemsSource!.Cast<Component>().Any(c=>c.CategoryId!=subCat))throw new Exception("Whitespace-only search preserves navigation filter");
                tree.SelectedItem=nodes[rootCat];Dispatcher.UIThread.RunJobs();search.Text="";render.Invoke(win,new object?[]{null});
                if(results.ItemsSource!.Cast<Component>().Count()!=54)throw new Exception("Parent must include descendants");
                var menu=nodes[subCat].ContextMenu??throw new Exception("Category context menu missing");
                if(!menu.ItemsSource!.Cast<object>().OfType<MenuItem>().Any(m=>Equals(m.Header,"Удалить категорию")))throw new Exception("Delete category command missing");
                tree.SelectedItem=nodes[-1];Dispatcher.UIThread.RunJobs();
                Console.WriteLine("PASS: Category tree, nested and parent filters, context menu");
                void Layout(){Dispatcher.UIThread.RunJobs();win.CaptureRenderedFrame()?.Dispose();Dispatcher.UIThread.RunJobs();}
                Point Center(Control control)
                {
                    Layout();return control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),win)??throw new Exception("Test control not laid out");
                }
                Point CategoryPoint(long id)=>Center((Control)nodes[id].Header!);
                void Click(Point p,RawInputModifiers mods=RawInputModifiers.None){win.MouseDown(p,MouseButton.Left,mods);win.MouseUp(p,MouseButton.Left,mods);Layout();}
                void Drag(Point from,Point to)
                {
                    win.MouseDown(from,MouseButton.Left);
                    win.MouseMove(new Point(from.X+12,from.Y),RawInputModifiers.LeftMouseButton);
                    win.MouseMove(to,RawInputModifiers.LeftMouseButton);
                    win.MouseUp(to,MouseButton.Left);Layout();
                }
                long[] SelectedCategories()=>tree.SelectedItems!.OfType<TreeViewItem>().Select(n=>(long)n.Tag!).Order().ToArray();
                Click(CategoryPoint(tools));Click(CategoryPoint(spare),RawInputModifiers.Control);
                if(!SelectedCategories().SequenceEqual(new[]{tools,spare}.Order()))throw new Exception("Category Ctrl selection");
                search.Text="ардуино";render.Invoke(win,new object?[]{null});Layout();
                if(results.ItemsSource!.Cast<Component>().Count()!=27||!SelectedCategories().SequenceEqual(new[]{tools,spare}.Order()))throw new Exception("Global search ignores empty multi-selection categories");
                Click(Center(startupClear));
                if(results.ItemsSource!.Cast<Component>().Any()||!SelectedCategories().SequenceEqual(new[]{tools,spare}.Order()))throw new Exception("Clear restores empty multi-selection categories");
                Click(CategoryPoint(tools));Click(CategoryPoint(spare),RawInputModifiers.Shift);
                if(!SelectedCategories().SequenceEqual(new[]{tools,spare}.Order()))throw new Exception("Category Shift range");
                Drag(CategoryPoint(tools),CategoryPoint(target));
                if(!store.Categories().Where(c=>c.Id==tools||c.Id==spare).All(c=>c.ParentId==target))throw new Exception("Multi-category pointer drag did not move both categories");
                Click(CategoryPoint(-1));search.Text="";render.Invoke(win,new object?[]{null});
                ((DispatcherTimer)typeof(MainWindow).GetField("searchTimer",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!).Stop();Layout();
                var listTop=results.TranslatePoint(new Point(),win)!.Value.Y;
                var visibleRows=win.GetVisualDescendants().OfType<Grid>().Where(g=>g.Tag is Component&&g.Bounds.Height>0&&g.TranslatePoint(new Point(),win) is Point p&&p.Y>=listTop&&p.Y+g.Bounds.Height<=listTop+results.Bounds.Height).OrderBy(g=>g.TranslatePoint(new Point(),win)?.Y??double.MaxValue).Take(3).ToArray();
                if(visibleRows.Length<3)throw new Exception("Item rows not rendered");
                var first=(Component)visibleRows[0].Tag!;var second=(Component)visibleRows[1].Tag!;var third=(Component)visibleRows[2].Tag!;
                Click(Center(visibleRows[0]));win.KeyTextInput("PCD8544");Layout();
                if(!search.IsFocused||search.Text!="PCD8544")throw new Exception("Typing from item list");
                search.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape});Layout();
                // Reacquire virtualized rows after clearing the filter.
                visibleRows=win.GetVisualDescendants().OfType<Grid>().Where(g=>g.Tag is Component&&g.Bounds.Height>0&&g.TranslatePoint(new Point(),win) is Point p&&p.Y>=listTop&&p.Y+g.Bounds.Height<=listTop+results.Bounds.Height).OrderBy(g=>g.TranslatePoint(new Point(),win)?.Y??double.MaxValue).Take(3).ToArray();
                first=(Component)visibleRows[0].Tag!;second=(Component)visibleRows[1].Tag!;third=(Component)visibleRows[2].Tag!;
                Click(Center(visibleRows[0]));Click(Center(visibleRows[1]),RawInputModifiers.Control);
                if(results.SelectedItems!.OfType<Component>().Count()!=2)throw new Exception("Item Ctrl selection");
                Click(Center(visibleRows[0]));Click(Center(visibleRows[2]),RawInputModifiers.Shift);
                if(results.SelectedItems!.OfType<Component>().Count()!=3)throw new Exception("Item Shift range");
                Drag(Center(visibleRows[0]),CategoryPoint(target));
                if(!store.List().Where(c=>c.Id==first.Id||c.Id==second.Id||c.Id==third.Id).All(c=>c.CategoryId==target))throw new Exception("Multi-item pointer drag did not move all three items");
                Click(CategoryPoint(-1));
                var buttons=win.GetVisualDescendants().OfType<Button>().Where(b=>b.Classes.Contains("panel-action")).ToArray();
                if(tree.Bounds.Width<=0||!tree.IsVisible||win.GetVisualDescendants().OfType<Button>().Any(b=>Equals(b.Content,"Дерево")))throw new Exception("Navigation should remain visible even with old collapsed layout");
                var categoryTab=(Button)typeof(MainWindow).GetField("categoryTab",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
                var storageTab=(Button)typeof(MainWindow).GetField("storageTab",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
                double gap=storageTab.TranslatePoint(new Point(),win)!.Value.X-categoryTab.TranslatePoint(new Point(),win)!.Value.X-categoryTab.Bounds.Width;
                if(Math.Abs(gap-4)>0.1)throw new Exception("Navigation tab spacing");
                var body=(Grid)typeof(MainWindow).GetField("body",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
                void CheckTabs()
                {
                    Layout();
                    if(Math.Abs(categoryTab.Bounds.Width-116)>0.1||Math.Abs(storageTab.Bounds.Width-116)>0.1||Math.Abs(categoryTab.Bounds.Height-32)>0.1||Math.Abs(storageTab.Bounds.Height-32)>0.1)throw new Exception("Navigation tabs must remain 116×32");
                    if(new[]{categoryTab,storageTab}.Any(b=>b.Content is not TextBlock t||t.TextWrapping!=Avalonia.Media.TextWrapping.NoWrap))throw new Exception("Single-line navigation tabs");
                    var left=categoryTab.TranslatePoint(new Point(),body)!.Value.X;
                    var right=storageTab.TranslatePoint(new Point(storageTab.Bounds.Width,0),body)!.Value.X;
                    if(Math.Abs((left+right)/2-body.ColumnDefinitions[0].ActualWidth/2)>1||Math.Abs(right-left-236)>0.1)throw new Exception("Navigation tab block must stay centered");
                }
                CheckTabs();
                if(Math.Abs(body.ColumnDefinitions[0].MinWidth-254)>0.1||body.ColumnDefinitions[0].ActualWidth<254)throw new Exception("Navigation panel minimum width");
                body.ColumnDefinitions[0].Width=new GridLength(365);CheckTabs();
                body.ColumnDefinitions[0].Width=new GridLength(254);CheckTabs();
                if(buttons.Length!=3||buttons.Any(b=>b.Width!=32||b.Height!=32||b.CornerRadius.TopLeft!=5||b.Classes.Contains("primary")))throw new Exception("Unified panel buttons");
                Console.WriteLine("PASS: Real pointer Ctrl/Shift range selection, captured multi-category and multi-item drag, consistent panel buttons");
                var switchMode=typeof(MainWindow).GetMethod("SwitchMode",BindingFlags.Instance|BindingFlags.NonPublic)!;
                var selectedForStorage=store.List().First(c=>c.LocationId==drawer);
                results.SelectedItem=results.ItemsSource!.Cast<Component>().Single(c=>c.Id==selectedForStorage.Id);Layout();
                Click(Center(storageTab));CheckTabs();
                if(!SelectedCategories().SequenceEqual(new[]{drawer})||(results.SelectedItem as Component)?.Id!=selectedForStorage.Id)throw new Exception("Storage tab must follow selected item");
                nodes[workshop].IsExpanded=true;Layout();Click(CategoryPoint(drawer));
                var inDrawer=results.ItemsSource!.Cast<Component>().ToArray();
                if(inDrawer.Length!=27||inDrawer.Any(c=>c.LocationId!=drawer))throw new Exception("Storage tree filter");
                search.Text="PCD8544";render.Invoke(win,new object?[]{null});Layout();
                if(results.ItemsSource!.Cast<Component>().Count()!=27||results.ItemsSource!.Cast<Component>().Any(c=>c.LocationId!=garage)||!SelectedCategories().SequenceEqual(new[]{drawer}))throw new Exception("Global search must ignore selected storage branch");
                Click(Center(startupClear));
                if(results.ItemsSource!.Cast<Component>().Count()!=27||results.ItemsSource!.Cast<Component>().Any(c=>c.LocationId!=drawer)||!SelectedCategories().SequenceEqual(new[]{drawer}))throw new Exception("Clear restores selected storage branch");
                search.Text="PCD8544";render.Invoke(win,new object?[]{null});Layout();
                if(results.SelectedItem!=null)throw new Exception("Do not auto-select found item");
                var foundGrid=win.GetVisualDescendants().OfType<Grid>().First(g=>g.Tag is Component&&g.Bounds.Height>0&&g.TranslatePoint(new Point(),win) is Point p&&p.Y>=listTop&&p.Y+g.Bounds.Height<=listTop+results.Bounds.Height);
                var found=(Component)foundGrid.Tag!;Click(Center(foundGrid));
                if((results.SelectedItem as Component)?.Id!=found.Id)throw new Exception("Click must select found item");
                if(!SelectedCategories().SequenceEqual(new[]{garage})||results.ItemsSource!.Cast<Component>().Count()!=27)throw new Exception("Click must follow storage in the current tab without narrowing global results");
                Click(Center(categoryTab));Layout();
                if(!SelectedCategories().SequenceEqual(new[]{found.CategoryId??0})||(results.SelectedItem as Component)?.Id!=found.Id||results.ItemsSource!.Cast<Component>().Count()!=27)throw new Exception("Global search persists across tree switch and follows selected item");
                Click(Center(storageTab));Layout();
                if(!SelectedCategories().SequenceEqual(new[]{garage})||(results.SelectedItem as Component)?.Id!=found.Id)throw new Exception("Storage tab follows globally found item");
                Click(Center(startupClear));Layout();
                if(!SelectedCategories().SequenceEqual(new[]{garage})||(results.SelectedItem as Component)?.Id!=found.Id)throw new Exception("Clear after selection and switching tabs keeps confirmed destination");
                Click(CategoryPoint(drawer));
                Console.WriteLine("PASS: Global search, explicit result selection, tab navigation and confirmed destination survives clearing");
                Drag(CategoryPoint(drawer),CategoryPoint(garage));
                if(!store.Locations().Any(loc=>loc.Id==drawer&&loc.ParentId==garage)||store.List().Count(c=>c.LocationId==drawer)!=27)throw new Exception("Move storage subtree without moving individual items");
                switchMode.Invoke(win,new object[]{false});Layout();
                if(!nodes.ContainsKey(rootCat)||store.List().Count!=54)throw new Exception("Independent navigation tree");
                Click(CategoryPoint(-1));
                nodes[rootCat].IsExpanded=false;Layout();
                search.Text="PCD8544";render.Invoke(win,new object?[]{null});Layout();
                var nestedHitGrid=win.GetVisualDescendants().OfType<Grid>().First(g=>g.Tag is Component c&&c.CategoryId==subCat&&g.Bounds.Height>0&&g.TranslatePoint(new Point(),win) is Point p&&p.Y>=listTop&&p.Y+g.Bounds.Height<=listTop+results.Bounds.Height);
                var nestedHit=(Component)nestedHitGrid.Tag!;Click(Center(nestedHitGrid));
                if(!SelectedCategories().SequenceEqual(new[]{subCat})||!nodes[rootCat].IsExpanded||(results.SelectedItem as Component)?.Id!=nestedHit.Id||results.ItemsSource!.Cast<Component>().Count()!=27)throw new Exception("Click must reveal collapsed category and preserve global results");
                search.Text="";render.Invoke(win,new object?[]{null});Layout();
                if(!SelectedCategories().SequenceEqual(new[]{subCat})||!nodes[rootCat].IsExpanded||(results.SelectedItem as Component)?.Id!=nestedHit.Id||results.ItemsSource!.Cast<Component>().Any(c=>c.CategoryId!=subCat))throw new Exception("Deleting query text keeps the clicked nested item and branch");
                Click(CategoryPoint(-1));
                Console.WriteLine("PASS: Real search-result click follows current category/storage, expands ancestors, preserves results and commits navigation on clear");
                var clear=(Button)typeof(MainWindow).GetField("clearSearch",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
                if(!clear.IsVisible||clear.IsEnabled||clear.Opacity>=1)throw new Exception("Empty clear button should be visible but dimmed");
                var centerBefore=Center(clear);
                var icon=(Control)typeof(MainWindow).GetField("clearIcon",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
                if(Math.Abs(Center(icon).Y-Center(search).Y)>0.75)throw new Exception($"Clear icon not vertically centered: icon {Center(icon)}, field {Center(search)}, button {Center(clear)}");
                search.Text="PCD8544";render.Invoke(win,new object?[]{null});Layout();
                if(!clear.IsVisible||!clear.IsEnabled||!clear.IsHitTestVisible||clear.Opacity!=1||results.ItemsSource!.Cast<Component>().Count()!=27)throw new Exception("Clear search button active with query");
                if(Math.Abs(Center(clear).Y-centerBefore.Y)>0.75||Math.Abs(Center(clear).X-centerBefore.X)>0.75)throw new Exception("Clear icon moved on activation");
                Click(Center(clear));
                if(!string.IsNullOrEmpty(search.Text)||!clear.IsVisible||clear.IsEnabled||clear.IsHitTestVisible||clear.Opacity>=1||results.ItemsSource!.Cast<Component>().Count()!=54||!search.IsFocused)throw new Exception("Clear button reset");
                CheckSearchSurface(true);focusTarget.Focus();CheckSearchSurface(false);
                Click(CategoryPoint(rootCat));search.Text="несуществующее";render.Invoke(win,new object?[]{null});Layout();Click(Center(clear));
                if(!SelectedCategories().SequenceEqual(new[]{rootCat})||results.ItemsSource!.Cast<Component>().Any(c=>c.CategoryId!=rootCat&&c.CategoryId!=subCat))throw new Exception("Clear search must preserve tree filter");
                search.Text="несуществующее";render.Invoke(win,new object?[]{null});Layout();
                var escape=new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape};
                search.RaiseEvent(escape);Layout();
                if(!escape.Handled||!string.IsNullOrEmpty(search.Text)||clear.IsEnabled||!clear.IsVisible||!SelectedCategories().SequenceEqual(new[]{rootCat})||!results.ItemsSource!.Cast<Component>().Any())throw new Exception("Esc must clear search and preserve tree");
                search.Text="ардуино";render.Invoke(win,new object?[]{null});Layout();
                results.Focus();var listEscape=new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape};results.RaiseEvent(listEscape);Layout();
                if(!listEscape.Handled||!string.IsNullOrEmpty(search.Text)||!search.IsFocused)throw new Exception("Esc from result list");
                Layout();
                var rowToSelect=win.GetVisualDescendants().OfType<Grid>().First(g=>g.Tag is Component&&g.Bounds.Height>0&&g.TranslatePoint(new Point(),win) is Point p&&p.Y>=listTop&&p.Y+g.Bounds.Height<=listTop+results.Bounds.Height);
                Click(Center(rowToSelect));
                var row=win.GetVisualDescendants().OfType<ListBoxItem>().FirstOrDefault(n=>n.IsSelected);
                if(row==null||row.CornerRadius.TopLeft!=0||nodes[rootCat].CornerRadius.TopLeft!=0)throw new Exception("Square selected rows");
                var selectedPresenter=row.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().FirstOrDefault(n=>n.Name=="PART_ContentPresenter");
                if(selectedPresenter?.Background is not Avalonia.Media.ISolidColorBrush rowBrush||rowBrush.Color!=Avalonia.Media.Color.Parse("#484848"))throw new Exception("Selected item color");
                Click(CategoryPoint(-1));
                Console.WriteLine("PASS: Centered stable clear icon, dimmed empty state, click and Esc clearing, preserved tree filter, fixed navigation, equal spacing and square selected rows");
                Console.WriteLine("PASS: Independent storage tab, location filtering and pointer-driven container move");


            }
            // The theme and selection must not depend on the OS theme or accent.
            if(win.ActualThemeVariant!=Avalonia.Styling.ThemeVariant.Dark||win.Icon==null)throw new Exception("Dark theme or window icon missing");
            if(search.SelectionBrush is not Avalonia.Media.ISolidColorBrush selection||selection.Color!=Avalonia.Media.Color.Parse("#484848"))throw new Exception("Search selection background");
            if(search.SelectionForegroundBrush is not Avalonia.Media.ISolidColorBrush foreground||foreground.Color!=Avalonia.Media.Colors.White)throw new Exception("Search selection foreground");
            search.Text="";render.Invoke(win,new object?[]{null});Dispatcher.UIThread.RunJobs();
            var capture=Environment.GetEnvironmentVariable("ISKALKA_TEST_SCREENSHOTS");
            if(capture!=null){Directory.CreateDirectory(capture);using var frame=win.CaptureRenderedFrame();frame?.Save(Path.Combine(capture,"main.png"));}
            // The lightbox is in the existing window, shows no controls until right-click,
            // switches to the original size, and closes on a left click.
            var sample=store.List().First();
            var attached=sample.Attachments.FirstOrDefault(a=>a.IsPhoto);
            if(attached!=null)
            {
                var overlayField=typeof(MainWindow).GetField("photoOverlay",BindingFlags.Instance|BindingFlags.NonPublic)!;
                var show=typeof(MainWindow).GetMethod("ShowPhoto",BindingFlags.Instance|BindingFlags.NonPublic)!;
                ((Task)show.Invoke(win,new object[]{store.Resolve(attached),attached.OriginalName})!).GetAwaiter().GetResult();
                Dispatcher.UIThread.RunJobs();win.CaptureRenderedFrame()?.Dispose();
                var overlay=(Control?)overlayField.GetValue(win)??throw new Exception("Photo overlay missing");
                if(TopLevel.GetTopLevel(overlay)!=win)throw new Exception("Photo opened in a different window");
                var menu=(Border)overlay.GetType().GetField("menu",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(overlay)!;
                var content=(ContentControl)overlay.GetType().GetField("photoContent",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(overlay)!;
                if(menu.IsVisible||content.Content is not Image)throw new Exception("Photo should open without menu in fit mode");
                var point=new Point(150,150);
                win.MouseDown(point,MouseButton.Right);win.MouseUp(point,MouseButton.Right);Dispatcher.UIThread.RunJobs();
                if(!menu.IsVisible)throw new Exception("Right-click menu did not appear");
                var pixelButton=menu.GetVisualDescendants().OfType<Button>().First(b=>Equals(b.Content,"100% · оригинал"));
                // Routed click exercises the same command as pointer interaction.
                pixelButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                if(menu.IsVisible||content.Content is not ScrollViewer)throw new Exception("Original size command failed");
                win.MouseDown(point,MouseButton.Right);win.MouseUp(point,MouseButton.Right);Dispatcher.UIThread.RunJobs();
                if(!menu.IsVisible)throw new Exception("Right-click menu did not reopen");
                var fitButton=menu.GetVisualDescendants().OfType<Button>().First(b=>Equals(b.Content,"По размеру окна"));
                fitButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));Dispatcher.UIThread.RunJobs();
                if(menu.IsVisible||content.Content is not Image)throw new Exception("Fit command failed");
                win.MouseDown(new Point(win.Bounds.Width/2,win.Bounds.Height/2),MouseButton.Left);
                win.MouseUp(new Point(win.Bounds.Width/2,win.Bounds.Height/2),MouseButton.Left);Dispatcher.UIThread.RunJobs();
                if(overlayField.GetValue(win)!=null)throw new Exception("Left click did not close the photo");
                search.Text="PCD8544";render.Invoke(win,new object?[]{null});
                ((Task)show.Invoke(win,new object[]{store.Resolve(attached),attached.OriginalName})!).GetAwaiter().GetResult();
                Dispatcher.UIThread.RunJobs();win.CaptureRenderedFrame()?.Dispose();
                var secondOverlay=(Control)overlayField.GetValue(win)!;
                win.KeyTextInput("ignored");Dispatcher.UIThread.RunJobs();
                if(search.Text!="PCD8544")throw new Exception("Photo overlay must not redirect text");
                secondOverlay.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=Key.Escape});Dispatcher.UIThread.RunJobs();
                if(overlayField.GetValue(win)!=null||search.Text!="PCD8544")throw new Exception("Photo Esc priority over search");
                search.Text="";render.Invoke(win,new object?[]{null});
                Console.WriteLine("PASS: In-window photo overlay, right-click menu, original/fit modes, left-click close");
            }
            if(win.Background is not Avalonia.Media.ISolidColorBrush bg||bg.Color!=Avalonia.Media.Color.Parse("#222222"))throw new Exception("Graphite palette");
            if(search.CornerRadius.TopLeft!=5||results.CornerRadius.TopLeft!=5)throw new Exception("Uniform corner radius");
            var editorSample=sample;var editor=new EditorWindow(store,editorSample);editor.Show();Dispatcher.UIThread.RunJobs();
            if(editor.ShowInTaskbar||editor.Icon==null||editor.ActualThemeVariant!=Avalonia.Styling.ThemeVariant.Dark)throw new Exception("Secondary window configuration");
            var marking=(TextBox)typeof(EditorWindow).GetField("marking",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(editor)!;
            marking.Text="TXS0108E / HW-221";marking.Focus();marking.SelectionStart=0;marking.SelectionEnd=marking.Text.Length;
            Dispatcher.UIThread.RunJobs();
            if(marking.SelectionBrush is not Avalonia.Media.ISolidColorBrush editorSelection||editorSelection.Color!=Avalonia.Media.Color.Parse("#484848"))throw new Exception("Editor selection background");
            if(capture!=null){using var frame=editor.CaptureRenderedFrame();frame?.Save(Path.Combine(capture,"editor.png"));}
            editor.Close();Dispatcher.UIThread.RunJobs();Console.WriteLine("PASS: Dark theme, icon, text selection and secondary window configuration");
            win.Close();Dispatcher.UIThread.RunJobs();Console.WriteLine("PASS: 195 rapid query/selection cycles with image attachments (headless UI)");
        }
        finally{Directory.Delete(root,true);}
    }
}
