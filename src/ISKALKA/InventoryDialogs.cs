using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Iskalka.Core;

namespace Iskalka;

public sealed partial class MainWindow
{
    private async Task ShowQuantityHistory(Component item)
    {
        var window=new Window{Title="История количества — "+item.Name,Width=620,Height=440,MinWidth=420,MinHeight=300,WindowStartupLocation=WindowStartupLocation.CenterOwner};WindowChrome.Configure(window,true);
        var entries=new StackPanel{Spacing=8,Margin=new Thickness(10)};
        foreach(var entry in store.QuantityHistory(item.Id))
        {
            var before=entry.Before is decimal n?n.ToString("0.######")+" "+entry.BeforeUnit:"—";
            var after=entry.After.ToString("0.######")+" "+entry.AfterUnit;
            var row=Ui.Stack(Ui.Text(before+"  →  "+after,15,true),Ui.Text(entry.At.ToLocalTime().ToString("dd.MM.yyyy HH:mm")+" · "+entry.Reason,12));
            entries.Children.Add(new Border{Background=GraphiteTheme.Surface,CornerRadius=GraphiteTheme.Radius,Padding=new Thickness(8),Child=row});
        }
        if(entries.Children.Count==0)entries.Children.Add(Ui.Text("История пока пуста."));
        window.Content=new ScrollViewer{Content=entries};await window.ShowDialog(this);
    }
    private async Task ManageAttributes(long category)
    {
        var tree=new CategoryTree(store.Categories());var window=new Window{Title="Характеристики — "+tree.Path(category),Width=620,Height=500,MinWidth=450,MinHeight=300,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        WindowChrome.Configure(window,true);
        var entries=new StackPanel{Spacing=8,Margin=new Thickness(10)};
        void Refresh()
        {
            entries.Children.Clear();
            var defs=store.InheritedAttributes(category);
            foreach(var d in defs)
            {
                var kind=d.Kind switch{"number"=>"Число","bool"=>"Да/нет",_=>"Текст"};
                var desc=Ui.Stack(Ui.Text(d.Name+(d.Unit.Length>0?" ("+d.Unit+")":""),14,true),Ui.Text(kind+(d.CategoryId!=category?" · унаследовано: "+tree.Path(d.CategoryId):""),12));
                var row=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto")};row.Children.Add(desc);
                if(d.CategoryId==category)
                {
                    var archive=Ui.AsyncButton("Убрать",async()=>{
                        if(await Ui.Confirm(window,"Убрать характеристику","Поле исчезнет из новых карточек. Ранее заполненные значения сохранятся.")){store.ArchiveAttribute(d.Id);Refresh();}
                    });Grid.SetColumn(archive,1);row.Children.Add(archive);
                }
                entries.Children.Add(new Border{Child=row,Background=GraphiteTheme.Surface,CornerRadius=GraphiteTheme.Radius,Padding=new Thickness(8)});
            }
            if(defs.Count==0)entries.Children.Add(Ui.Text("Пока нет характеристик."));
        }
        var root=new Grid{RowDefinitions=new RowDefinitions("*,Auto")};root.Children.Add(new ScrollViewer{Content=entries});
        var add=Ui.PrimaryAsync("+ Характеристика",async()=>{if(await NewAttribute(window,category))Refresh();});
        var close=Ui.Button("Закрыть",()=>window.Close());var footer=Ui.Row(add,close);footer.Margin=new Thickness(10);
        Grid.SetRow(footer,1);root.Children.Add(footer);window.Content=root;Refresh();await window.ShowDialog(this);Reload();
    }
    private async Task<bool> NewAttribute(Window owner,long category)
    {
        var w=new Window{Title="Новая характеристика",Width=420,SizeToContent=SizeToContent.Height,CanResize=false,WindowStartupLocation=WindowStartupLocation.CenterOwner};WindowChrome.Configure(w,true);
        var name=new TextBox{Watermark="Например, ток коллектора"};
        var kinds=new[]{"Текст","Число","Да/нет"};var kind=new ComboBox{ItemsSource=kinds,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch,CornerRadius=GraphiteTheme.Radius};
        var unit=new TextBox{Watermark="Например, мА (необязательно)"};var error=Ui.Text("");error.Foreground=GraphiteTheme.Error;
        kind.SelectionChanged+=(_,_)=>unit.IsEnabled=kind.SelectedIndex!=2;
        var save=Ui.Primary("Добавить",()=>{try{store.AddAttribute(category,name.Text??"",kind.SelectedIndex switch{1=>"number",2=>"bool",_=>"text"},unit.Text??"");w.Close(true);}catch(Exception ex){error.Text=ex.Message;}});
        w.Content=new Border{Padding=new Thickness(16),Child=Ui.Stack(Ui.Text("Название"),name,Ui.Text("Тип"),kind,Ui.Text("Единица измерения"),unit,error,Ui.Row(Ui.Button("Отмена",()=>w.Close(false)),save))};
        return await w.ShowDialog<bool>(owner);
    }
}
