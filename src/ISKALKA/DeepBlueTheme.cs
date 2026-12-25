using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Iskalka;

internal static class DeepBlueTheme
{
    public static readonly Color CanvasColor = Color.Parse("#111B2E");
    public static readonly Color SurfaceColor = Color.Parse("#172640");
    public static readonly Color AccentColor = Color.Parse("#62A9FF");
    public static readonly IBrush Canvas = new SolidColorBrush(CanvasColor);
    public static readonly IBrush Surface = new SolidColorBrush(SurfaceColor);
    public static readonly IBrush Input = Brush("#0D1728");
    public static readonly IBrush Border = Brush("#344C6B");
    public static readonly IBrush Foreground = Brush("#F1F5FC");
    public static readonly IBrush Muted = Brush("#AEC0D9");
    public static readonly IBrush Accent = new SolidColorBrush(AccentColor);
    public static readonly IBrush AccentText = Brush("#081427");
    public static readonly IBrush Selection = Brush("#205CA5");
    public static readonly IBrush SelectedRow = Brush("#214B7D");
    public static readonly IBrush HoverRow = Brush("#1D3553");
    public static readonly IBrush Error = Brush("#FF9D9D");
    private static BitmapHolder? icon;
    private static IBrush Brush(string hex)=>new SolidColorBrush(Color.Parse(hex));
    private static Color C(string hex)=>Color.Parse(hex);
    public static WindowIcon Icon=> (icon??=new BitmapHolder()).Window;
    public static Avalonia.Media.Imaging.Bitmap Logo=> (icon??=new BitmapHolder()).Bitmap;
    private sealed class BitmapHolder
    {
        public WindowIcon Window {get;}
        public Avalonia.Media.Imaging.Bitmap Bitmap {get;}
        public BitmapHolder(){var uri=new Uri("avares://ISKALKA/Assets/iskalka.png");using(var s=AssetLoader.Open(uri))Window=new WindowIcon(s);using(var s=AssetLoader.Open(uri))Bitmap=new Avalonia.Media.Imaging.Bitmap(s);}
    }
    public static void Apply(Application app)
    {
        app.RequestedThemeVariant=ThemeVariant.Dark;
        var fluent=new FluentTheme();
        fluent.Palettes[ThemeVariant.Dark]=new ColorPaletteResources{
            Accent=AccentColor,RegionColor=CanvasColor,AltHigh=C("#0D1728"),AltMediumHigh=C("#101D31"),AltMedium=C("#172640"),AltMediumLow=C("#233853"),AltLow=C("#344C6B"),
            BaseHigh=C("#F1F5FC"),BaseMediumHigh=C("#DCE7F7"),BaseMedium=C("#AEC0D9"),BaseMediumLow=C("#7289A8"),BaseLow=C("#344C6B"),
            ChromeAltLow=C("#DCE7F7"),ChromeBlackHigh=C("#07111F"),ChromeBlackMedium=C("#0D1728"),ChromeBlackMediumLow=C("#172640"),ChromeBlackLow=C("#344C6B"),
            ChromeDisabledHigh=C("#344C6B"),ChromeDisabledLow=C("#7289A8"),ChromeGray=C("#7289A8"),ChromeHigh=C("#344C6B"),ChromeLow=C("#0D1728"),ChromeMedium=C("#172640"),ChromeMediumLow=C("#131F35"),ChromeWhite=C("#F1F5FC"),ListLow=C("#1D3553"),ListMedium=C("#214B7D"),ErrorText=C("#FF9D9D")};
        app.Styles.Add(fluent);
        app.Styles.Add(new Style(x=>x.OfType<Window>()){Setters={new Setter(Window.BackgroundProperty,Canvas),new Setter(Window.ForegroundProperty,Foreground)}});
        app.Styles.Add(new Style(x=>x.OfType<TextBox>()){Setters={new Setter(TextBox.BackgroundProperty,Input),new Setter(TextBox.ForegroundProperty,Foreground),new Setter(TextBox.BorderBrushProperty,Border),new Setter(TextBox.SelectionBrushProperty,Selection),new Setter(TextBox.SelectionForegroundBrushProperty,Brushes.White),new Setter(TextBox.CaretBrushProperty,Accent),new Setter(TextBox.PaddingProperty,new Thickness(10,6))}});
        // Explicit selection colors are independent of Windows system accent and high-level theme defaults.
        app.Styles.Add(new Style(x=>x.OfType<ListBox>()){Setters={new Setter(ListBox.BackgroundProperty,Input),new Setter(ListBox.BorderBrushProperty,Border),new Setter(ListBox.BorderThicknessProperty,new Thickness(1))}});
        app.Styles.Add(new Style(x=>x.OfType<ListBoxItem>()){Setters={new Setter(ListBoxItem.HorizontalContentAlignmentProperty,Avalonia.Layout.HorizontalAlignment.Stretch),new Setter(ListBoxItem.PaddingProperty,new Thickness(6))}});
        app.Styles.Add(new Style(x=>x.OfType<ListBoxItem>().Class(":selected").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,SelectedRow),new Setter(ContentPresenter.ForegroundProperty,Foreground)}});
        app.Styles.Add(new Style(x=>x.OfType<ListBoxItem>().Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,HoverRow)}});
        app.Styles.Add(new Style(x=>x.OfType<ListBoxItem>().Class(":selected").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,SelectedRow)}});
        app.Styles.Add(new Style(x=>x.OfType<Button>()){Setters={new Setter(Button.PaddingProperty,new Thickness(12,7)),new Setter(Button.CornerRadiusProperty,new CornerRadius(5))}});
        app.Styles.Add(new Style(x=>x.OfType<Button>().Class("primary")){Setters={new Setter(Button.BackgroundProperty,Accent),new Setter(Button.ForegroundProperty,AccentText),new Setter(Button.BorderBrushProperty,Accent),new Setter(Button.FontWeightProperty,FontWeight.SemiBold)}});
        app.Styles.Add(new Style(x=>x.OfType<Button>().Class("primary").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,Brush("#8BC0FF")),new Setter(ContentPresenter.ForegroundProperty,AccentText)}});
        app.Styles.Add(new Style(x=>x.OfType<Button>().Class("primary").Class(":pressed").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,Brush("#4C96E9")),new Setter(ContentPresenter.ForegroundProperty,AccentText)}});
    }
}
