using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Iskalka;

internal static class GraphiteTheme
{
    public const double Gap = 8;
    public static readonly CornerRadius Radius = new(5);
    public static readonly Color CanvasColor = Color.Parse("#222222");
    public static readonly Color SurfaceColor = Color.Parse("#2B2B2B");
    public static readonly Color AccentColor = Color.Parse("#D0D0D0");
    public static readonly IBrush Canvas = new SolidColorBrush(CanvasColor);
    public static readonly IBrush Surface = new SolidColorBrush(SurfaceColor);
    public static readonly IBrush Input = Brush("#191919");
    public static readonly IBrush FocusedSearch = Brush("#2B2B2B");
    public static readonly IBrush Border = Brush("#484848");
    public static readonly IBrush Foreground = Brush("#F3F3F3");
    public static readonly IBrush Muted = Brush("#B9B9B9");
    public static readonly IBrush Accent = new SolidColorBrush(AccentColor);
    public static readonly IBrush AccentText = Brush("#1C1C1C");
    public static readonly IBrush Selection = Border;
    public static readonly IBrush SelectedRow = Border;
    public static readonly IBrush HoverRow = Brush("#383838");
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
            Accent=AccentColor,RegionColor=CanvasColor,AltHigh=C("#191919"),AltMediumHigh=C("#202020"),AltMedium=C("#2B2B2B"),AltMediumLow=C("#383838"),AltLow=C("#484848"),
            BaseHigh=C("#F3F3F3"),BaseMediumHigh=C("#DFDFDF"),BaseMedium=C("#B9B9B9"),BaseMediumLow=C("#858585"),BaseLow=C("#484848"),
            ChromeAltLow=C("#DFDFDF"),ChromeBlackHigh=C("#151515"),ChromeBlackMedium=C("#191919"),ChromeBlackMediumLow=C("#2B2B2B"),ChromeBlackLow=C("#484848"),
            ChromeDisabledHigh=C("#484848"),ChromeDisabledLow=C("#858585"),ChromeGray=C("#858585"),ChromeHigh=C("#484848"),ChromeLow=C("#191919"),ChromeMedium=C("#2B2B2B"),ChromeMediumLow=C("#262626"),ChromeWhite=C("#F3F3F3"),ListLow=C("#383838"),ListMedium=C("#454545"),ErrorText=C("#FF9D9D")};
        app.Styles.Add(fluent);
        // All selected states are the same neutral frame color, including hovered/pressed tree rows.
        foreach(var state in new[]{"Selected","SelectedPointerOver","SelectedPressed","SelectedDisabled"})
        {
            app.Resources["TreeViewItemBackground"+state]=SelectedRow;
            app.Resources["TreeViewItemForeground"+state]=Foreground;
            app.Resources["TreeViewItemBorderBrush"+state]=SelectedRow;
        }
        app.Styles.Add(new Style(x=>x.OfType<Window>()){Setters={new Setter(Window.BackgroundProperty,Canvas),new Setter(Window.ForegroundProperty,Foreground)}});
        app.Styles.Add(new Style(x=>x.OfType<TextBox>()){Setters={new Setter(TextBox.BackgroundProperty,Input),new Setter(TextBox.ForegroundProperty,Foreground),new Setter(TextBox.BorderBrushProperty,Border),new Setter(TextBox.SelectionBrushProperty,Selection),new Setter(TextBox.SelectionForegroundBrushProperty,Brushes.White),new Setter(TextBox.CaretBrushProperty,Accent),new Setter(TextBox.PaddingProperty,new Thickness(10,6)),new Setter(TextBox.CornerRadiusProperty,Radius)}});
        // A hover over the clear control must not change the search border. Only actual keyboard focus changes the fill.
        app.Styles.Add(new Style(x=>x.OfType<TextBox>().Class("catalog-search").Template().OfType<Avalonia.Controls.Border>().Name("PART_BorderElement")){Setters={new Setter(Avalonia.Controls.Border.BorderBrushProperty,Border),new Setter(Avalonia.Controls.Border.BorderThicknessProperty,new Thickness(1)),new Setter(Avalonia.Controls.Border.BackgroundProperty,Input)}});
        app.Styles.Add(new Style(x=>x.OfType<TextBox>().Class("catalog-search").Class(":pointerover").Template().OfType<Avalonia.Controls.Border>().Name("PART_BorderElement")){Setters={new Setter(Avalonia.Controls.Border.BorderBrushProperty,Border),new Setter(Avalonia.Controls.Border.BorderThicknessProperty,new Thickness(1)),new Setter(Avalonia.Controls.Border.BackgroundProperty,Input)}});
        app.Styles.Add(new Style(x=>x.OfType<TextBox>().Class("catalog-search").Class(":focus").Template().OfType<Avalonia.Controls.Border>().Name("PART_BorderElement")){Setters={new Setter(Avalonia.Controls.Border.BorderBrushProperty,Border),new Setter(Avalonia.Controls.Border.BorderThicknessProperty,new Thickness(1)),new Setter(Avalonia.Controls.Border.BackgroundProperty,FocusedSearch)}});
        app.Styles.Add(new Style(x=>x.OfType<TextBox>().Class("catalog-search").Class(":focus").Class(":pointerover").Template().OfType<Avalonia.Controls.Border>().Name("PART_BorderElement")){Setters={new Setter(Avalonia.Controls.Border.BorderBrushProperty,Border),new Setter(Avalonia.Controls.Border.BorderThicknessProperty,new Thickness(1)),new Setter(Avalonia.Controls.Border.BackgroundProperty,FocusedSearch)}});
        // Explicit selection colors are independent of Windows system accent and high-level theme defaults.
        app.Styles.Add(new Style(x=>x.OfType<ListBox>()){Setters={new Setter(ListBox.BackgroundProperty,Input),new Setter(ListBox.BorderBrushProperty,Border),new Setter(ListBox.BorderThicknessProperty,new Thickness(1)),new Setter(ListBox.CornerRadiusProperty,Radius)}});
        app.Styles.Add(new Style(x=>x.OfType<ListBoxItem>()){Setters={new Setter(ListBoxItem.HorizontalContentAlignmentProperty,Avalonia.Layout.HorizontalAlignment.Stretch),new Setter(ListBoxItem.PaddingProperty,new Thickness(6)),new Setter(ListBoxItem.CornerRadiusProperty,new CornerRadius(0))}});
        app.Styles.Add(new Style(x=>x.OfType<ListBoxItem>().Class(":selected").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,SelectedRow),new Setter(ContentPresenter.ForegroundProperty,Foreground),new Setter(ContentPresenter.CornerRadiusProperty,new CornerRadius(0))}});
        app.Styles.Add(new Style(x=>x.OfType<ListBoxItem>().Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,HoverRow)}});
        app.Styles.Add(new Style(x=>x.OfType<ListBoxItem>().Class(":selected").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,SelectedRow)}});
        app.Styles.Add(new Style(x=>x.OfType<TreeViewItem>()){Setters={new Setter(TreeViewItem.CornerRadiusProperty,new CornerRadius(0))}});
        app.Styles.Add(new Style(x=>x.OfType<TreeViewItem>().Class(":selected")){Setters={new Setter(TreeViewItem.BackgroundProperty,SelectedRow),new Setter(TreeViewItem.ForegroundProperty,Foreground)}});
        app.Styles.Add(new Style(x=>x.OfType<Button>()){Setters={new Setter(Button.PaddingProperty,new Thickness(12,7)),new Setter(Button.CornerRadiusProperty,Radius)}});
        app.Styles.Add(new Style(x=>x.OfType<Button>().Class("search-clear").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,Brushes.Transparent),new Setter(ContentPresenter.BorderThicknessProperty,new Thickness(0))}});
        app.Styles.Add(new Style(x=>x.OfType<Button>().Class("search-clear").Class(":disabled").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,Brushes.Transparent),new Setter(ContentPresenter.BorderThicknessProperty,new Thickness(0))}});
        app.Styles.Add(new Style(x=>x.OfType<Button>().Class("search-clear").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,HoverRow),new Setter(ContentPresenter.BorderThicknessProperty,new Thickness(0))}});
        app.Styles.Add(new Style(x=>x.OfType<Button>().Class("panel-action")){Setters={new Setter(Button.BackgroundProperty,Brush("#454545")),new Setter(Button.ForegroundProperty,Foreground),new Setter(Button.BorderBrushProperty,Border)}});
        app.Styles.Add(new Style(x=>x.OfType<Button>().Class("primary")){Setters={new Setter(Button.BackgroundProperty,Accent),new Setter(Button.ForegroundProperty,AccentText),new Setter(Button.BorderBrushProperty,Accent),new Setter(Button.FontWeightProperty,FontWeight.SemiBold)}});
        app.Styles.Add(new Style(x=>x.OfType<Button>().Class("primary").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,Brush("#E3E3E3")),new Setter(ContentPresenter.ForegroundProperty,AccentText)}});
        app.Styles.Add(new Style(x=>x.OfType<Button>().Class("primary").Class(":pressed").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")){Setters={new Setter(ContentPresenter.BackgroundProperty,Brush("#B9B9B9")),new Setter(ContentPresenter.ForegroundProperty,AccentText)}});
    }
}
