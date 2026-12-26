using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Iskalka;

// A lightbox in the existing catalog window. No secondary window or permanent toolbar.
internal sealed class PhotoOverlay : Grid
{
    private readonly Window owner;
    private readonly string path;
    private readonly Bitmap bitmap;
    private readonly Action close;
    private readonly ContentControl photoContent = new()
    {
        HorizontalContentAlignment=HorizontalAlignment.Stretch,
        VerticalContentAlignment=VerticalAlignment.Stretch
    };
    private readonly Canvas menuLayer = new();
    private readonly Border menu;
    private bool original;
    public PhotoOverlay(Window owner,string path,string name,Action close)
    {
        this.owner=owner;this.path=path;this.close=close;
        using(var stream=File.OpenRead(path))bitmap=new Bitmap(stream);
        Focusable=true;ClipToBounds=true;
        var hitArea=new Grid{Background=new SolidColorBrush(Color.Parse("#ED080808"))};
        hitArea.Children.Add(photoContent);
        hitArea.PointerReleased+=(_,e)=>
        {
            var kind=e.InitialPressMouseButton;
            if(kind==MouseButton.Right){ShowMenu(e.GetPosition(this));e.Handled=true;}
            else if(kind==MouseButton.Left){close();e.Handled=true;}
        };
        Children.Add(hitArea);
        var fit=MenuButton("По размеру окна",()=>SetMode(false));
        var actual=MenuButton("100% · оригинал",()=>SetMode(true));
        var open=Ui.AsyncButton("Открыть в системе",async()=>{HideMenu();await Ui.Open(owner,path);});
        StyleMenuButton(open);
        var caption=Ui.Text($"{name}\n{bitmap.PixelSize.Width} × {bitmap.PixelSize.Height}",12);
        caption.MaxLines=3;caption.TextTrimming=TextTrimming.CharacterEllipsis;caption.Foreground=GraphiteTheme.Muted;caption.Margin=new Thickness(10,5);
        var items=new StackPanel{Spacing=2};
        items.Children.Add(caption);items.Children.Add(fit);items.Children.Add(actual);items.Children.Add(open);items.Children.Add(MenuButton("Закрыть",close));
        menu=new Border{Background=new SolidColorBrush(Color.Parse("#D9282828")),BorderBrush=new SolidColorBrush(Color.Parse("#C0808080")),BorderThickness=new Thickness(1),CornerRadius=GraphiteTheme.Radius,Padding=new Thickness(5),Width=224,Child=items,IsVisible=false};
        menuLayer.Children.Add(menu);Children.Add(menuLayer);
        // Right click on the menu toggles it; left click in its empty areas must not close the photo.
        menu.PointerReleased+=(_,e)=>{if(e.InitialPressMouseButton==MouseButton.Right)HideMenu();e.Handled=true;};
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape){if(menu.IsVisible)HideMenu();else close();e.Handled=true;}};
        SizeChanged+=(_,_)=>HideMenu();
        SetMode(false);
    }
    private static void StyleMenuButton(Button button)
    {
        button.Background=Brushes.Transparent;button.BorderBrush=Brushes.Transparent;button.HorizontalAlignment=HorizontalAlignment.Stretch;button.HorizontalContentAlignment=HorizontalAlignment.Left;
    }
    private Button MenuButton(string label,Action action)
    {
        var b=Ui.Button(label,()=>{HideMenu();action();});StyleMenuButton(b);return b;
    }
    private void SetMode(bool pixelSize)
    {
        original=pixelSize;
        if(!original)
        {
            photoContent.Content=new Image{Source=bitmap,Stretch=Stretch.Uniform};
        }
        else
        {
            var scale=owner.RenderScaling;
            photoContent.Content=new ScrollViewer
            {
                HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                Content=new Image{Source=bitmap,Width=bitmap.PixelSize.Width/scale,Height=bitmap.PixelSize.Height/scale,Stretch=Stretch.Fill,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}
            };
        }
        Focus();
    }
    private void ShowMenu(Point point)
    {
        menu.IsVisible=true;menu.Measure(new Size(Bounds.Width,Bounds.Height));
        Canvas.SetLeft(menu,Math.Clamp(point.X,0,Math.Max(0,Bounds.Width-menu.DesiredSize.Width)));
        Canvas.SetTop(menu,Math.Clamp(point.Y,0,Math.Max(0,Bounds.Height-menu.DesiredSize.Height)));
    }
    private void HideMenu()=>menu.IsVisible=false;
}
