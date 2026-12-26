using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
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
            long rootCat=0,subCat=0;
            if(args.Length==0){rootCat=store.AddCategory("Электроника");subCat=store.AddCategory("Дисплеи",rootCat);}
            if(args.Length==0)for(int i=0;i<54;i++)store.Save(Component.Empty with{Name=i%2==0?"Arduino Mega "+i:"Nokia 5110 "+i,Description=i%2==0?"I2C":"PCD8544",Quantity=1,CategoryId=i%2==0?rootCat:subCat},new[]{new PendingAttachment(photo,"photo.bmp",true)},Array.Empty<long>());
            var expectedIndex=new SearchIndex(store.List());
            var win=new MainWindow(store);win.Show();Dispatcher.UIThread.RunJobs();
            var search=(TextBox)typeof(MainWindow).GetField("search",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
            var results=(ListBox)typeof(MainWindow).GetField("results",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
            var render=typeof(MainWindow).GetMethod("RenderResults",BindingFlags.Instance|BindingFlags.NonPublic)!;
            var queries=new[]{"а","ар","ард","арду","ардуи","ардуин","ардуино","PCD8544","ш2с","", "нет совпадений"};
            for(int cycle=0;cycle<15;cycle++)foreach(var q in queries)
            {
                search.Text=q;render.Invoke(win,new object?[]{null});Dispatcher.UIThread.RunJobs();
                var items=results.ItemsSource!.Cast<Component>().ToArray();
                if(!items.Select(c=>c.Id).SequenceEqual(expectedIndex.Search(q).Select(h=>h.Item.Id)))throw new Exception("UI result mismatch: "+q);
                if(args.Length==0&&(q=="ардуино"||q=="PCD8544")&&items.Length!=27)throw new Exception("Search count: "+q);
                if(q=="нет совпадений"&&items.Length!=0)throw new Exception("Empty result count");
                if(items.Length>1){results.SelectedIndex=items.Length-1;Dispatcher.UIThread.RunJobs();}
            }
            if(args.Length==0)
            {
                var tree=(TreeView)typeof(MainWindow).GetField("categoryView",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
                var nodes=(Dictionary<long,TreeViewItem>)typeof(MainWindow).GetField("nodes",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(win)!;
                search.Text="";nodes[rootCat].IsExpanded=true;tree.SelectedItem=nodes[subCat];Dispatcher.UIThread.RunJobs();render.Invoke(win,new object?[]{null});
                if(results.ItemsSource!.Cast<Component>().Count()!=27)throw new Exception("Nested category filter");
                search.Text="ардуино";render.Invoke(win,new object?[]{null});if(results.ItemsSource!.Cast<Component>().Any())throw new Exception("Search must respect selected branch");
                tree.SelectedItem=nodes[rootCat];Dispatcher.UIThread.RunJobs();search.Text="";render.Invoke(win,new object?[]{null});
                if(results.ItemsSource!.Cast<Component>().Count()!=54)throw new Exception("Parent must include descendants");
                var menu=nodes[subCat].ContextMenu??throw new Exception("Category context menu missing");
                if(!menu.ItemsSource!.Cast<object>().OfType<MenuItem>().Any(m=>Equals(m.Header,"Удалить категорию")))throw new Exception("Delete category command missing");
                tree.SelectedItem=nodes[-1];Dispatcher.UIThread.RunJobs();
                Console.WriteLine("PASS: Category tree, nested and parent filters, context menu");
            }
            // The theme and selection must not depend on the OS theme or accent.
            if(win.ActualThemeVariant!=Avalonia.Styling.ThemeVariant.Dark||win.Icon==null)throw new Exception("Dark theme or window icon missing");
            if(search.SelectionBrush is not Avalonia.Media.ISolidColorBrush selection||selection.Color!=Avalonia.Media.Color.Parse("#626262"))throw new Exception("Search selection background");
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
                Console.WriteLine("PASS: In-window photo overlay, right-click menu, original/fit modes, left-click close");
            }
            if(win.Background is not Avalonia.Media.ISolidColorBrush bg||bg.Color!=Avalonia.Media.Color.Parse("#222222"))throw new Exception("Graphite palette");
            if(search.CornerRadius.TopLeft!=5||results.CornerRadius.TopLeft!=5)throw new Exception("Uniform corner radius");
            var editorSample=sample;var editor=new EditorWindow(store,editorSample);editor.Show();Dispatcher.UIThread.RunJobs();
            if(editor.ShowInTaskbar||editor.Icon==null||editor.ActualThemeVariant!=Avalonia.Styling.ThemeVariant.Dark)throw new Exception("Secondary window configuration");
            var marking=(TextBox)typeof(EditorWindow).GetField("marking",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(editor)!;
            marking.Text="TXS0108E / HW-221";marking.Focus();marking.SelectionStart=0;marking.SelectionEnd=marking.Text.Length;
            Dispatcher.UIThread.RunJobs();
            if(marking.SelectionBrush is not Avalonia.Media.ISolidColorBrush editorSelection||editorSelection.Color!=Avalonia.Media.Color.Parse("#626262"))throw new Exception("Editor selection background");
            if(capture!=null){using var frame=editor.CaptureRenderedFrame();frame?.Save(Path.Combine(capture,"editor.png"));}
            editor.Close();Dispatcher.UIThread.RunJobs();Console.WriteLine("PASS: Dark theme, icon, text selection and secondary window configuration");
            win.Close();Dispatcher.UIThread.RunJobs();Console.WriteLine("PASS: 165 rapid query/selection cycles with image attachments (headless UI)");
        }
        finally{Directory.Delete(root,true);}
    }
}
