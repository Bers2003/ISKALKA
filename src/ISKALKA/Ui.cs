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
    public static Button Button(string text, Action click) { var b = new Button { Content = text }; b.Click += (_, _) => click(); return b; }
    public static Button AsyncButton(string text, Func<Task> click) { var b = new Button { Content = text }; b.Click += async (_, _) => { b.IsEnabled = false; try { await click(); } finally { b.IsEnabled = true; } }; return b; }
    public static StackPanel Stack(params Control[] children) { var p = new StackPanel { Spacing = 8 }; foreach(var c in children) p.Children.Add(c); return p; }
    public static StackPanel Row(params Control[] children) { var p = Stack(children); p.Orientation = Orientation.Horizontal; return p; }
    public static async Task<bool> Confirm(Window owner, string title, string message, bool yesNo = true)
    {
        var w = new Window { Title = title, Width = 450, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var row = Row(Button(yesNo ? "Да" : "OK", () => w.Close(true)));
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
    public static Bitmap? LoadThumbnail(string path, int width)
    {
        try { using var stream = File.OpenRead(path); return Bitmap.DecodeToWidth(stream, width); } catch { return null; }
    }
}
