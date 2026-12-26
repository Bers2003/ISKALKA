using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Iskalka.Core;
using System.Diagnostics;
namespace Iskalka;

internal static class Ui
{
    public static TextBlock Text(string value, double size = 14, bool bold = false) => new() { Text = value, FontSize = size,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, TextWrapping = TextWrapping.Wrap };
    public static Button PanelButton(string text,Func<Task> click)
    {
        var b=AsyncButton(text,click);b.Width=32;b.Height=32;b.MinWidth=32;b.MinHeight=32;
        b.Padding=new Thickness(0);b.HorizontalContentAlignment=HorizontalAlignment.Center;b.VerticalContentAlignment=VerticalAlignment.Center;
        b.FontSize=16;b.FontWeight=FontWeight.SemiBold;b.CornerRadius=GraphiteTheme.Radius;b.Classes.Add("panel-action");return b;
    }
    public static Button Primary(string text, Action click) { var b=Button(text,click); b.Classes.Add("primary");return b;}
    public static Button PrimaryAsync(string text, Func<Task> click) { var b=AsyncButton(text,click);b.Classes.Add("primary");return b;}
    public static Button Button(string text, Action click) { var b = new Button { Content = text }; b.Click += (_, _) => click(); return b; }
    public static Button AsyncButton(string text, Func<Task> click) { var b = new Button { Content = text }; b.Click += async (_, _) => { b.IsEnabled = false; try { await click(); } catch(Exception e) { CrashLog.Write(e); if(TopLevel.GetTopLevel(b) is Window owner) await Error(owner,e); } finally { b.IsEnabled = true; } }; return b; }
    public static StackPanel Stack(params Control[] children) { var p = new StackPanel { Spacing = 8 }; foreach(var c in children) p.Children.Add(c); return p; }
    public static StackPanel Row(params Control[] children) { var p = Stack(children); p.Orientation = Orientation.Horizontal; return p; }
    public static async Task<bool> Confirm(Window owner, string title, string message, bool yesNo = true)
    {
        var w = new Window { Title = title, Width = 450, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        WindowChrome.Configure(w,true);
        var row = Row(Primary(yesNo ? "Да" : "OK", () => w.Close(true)));
        if (yesNo) row.Children.Add(Button("Отмена", () => w.Close(false)));
        w.Content = new Border { Padding = new Thickness(20), Child = Stack(Text(message), row) };
        return await w.ShowDialog<bool>(owner);
    }
    public static async Task Error(Window owner, Exception e) => await Confirm(owner, "Ошибка", e.Message, false);
    public static async Task Open(Window owner, string path)
    {
        try { if (!File.Exists(path)) throw new FileNotFoundException("Вложение не найдено: " + path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception e) { await Error(owner, e); }
    }
    public static async Task<int> AttachmentType(Window owner,string name,bool photoSuggested)
    {
        var w=new Window{Title="Тип вложения",Width=470,SizeToContent=SizeToContent.Height,CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        WindowChrome.Configure(w,true);
        var photo=photoSuggested?Primary("Фотография",()=>w.Close(1)):Button("Фотография",()=>w.Close(1));var doc=photoSuggested?Button("Документ",()=>w.Close(2)):Primary("Документ",()=>w.Close(2));
        w.Content=new Border{Padding=new Thickness(20),Child=Stack(Text(name,16,true),Text("Как добавить этот файл?"),
            Text(photoSuggested?"Предположительно изображение":"Предположительно документ"),Row(photo,doc,Button("Пропустить",()=>w.Close(0))))};
        return await w.ShowDialog<int>(owner);
    }
    public static Bitmap? LoadThumbnail(string path, int width)
    {
        try { using var stream = File.OpenRead(path); return Bitmap.DecodeToWidth(stream, width); } catch { return null; }
    }
}
