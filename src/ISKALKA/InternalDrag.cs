using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Iskalka.Core;

namespace Iskalka;

public sealed partial class MainWindow
{
    private sealed record DragGesture(IPointer Pointer,Point Origin,bool Categories,long[] Ids,long Source,bool CollapseOnClick,bool OwnsPress);
    private DragGesture? gesture;
    private bool dragging;
    private Border? highlighted;
    private string? previousDragStatus;
    private long? itemAnchor;
    private Cursor? moveCursor,noDropCursor;

    private void InitializeInternalDrag()
    {
        // The entire window tracks the pointer, not a narrow TextBlock or a platform DataObject.
        AddHandler(InputElement.PointerPressedEvent,StartGesture,RoutingStrategies.Tunnel,handledEventsToo:true);
        AddHandler(InputElement.PointerMovedEvent,ContinueGesture,RoutingStrategies.Tunnel,handledEventsToo:true);
        AddHandler(InputElement.PointerReleasedEvent,FinishGesture,RoutingStrategies.Tunnel,handledEventsToo:true);
        AddHandler(InputElement.KeyDownEvent,(_,e)=>{if(e.Key==Key.Escape&&gesture!=null){CancelGesture();e.Handled=true;}},RoutingStrategies.Tunnel);
        Deactivated+=(_,_)=>CancelGesture();
    }
    private IEnumerable<long> VisibleCategoryKeys()
    {
        IEnumerable<long> Walk(long id)
        {
            yield return id;
            if(nodes.TryGetValue(id,out var node)&&node.IsExpanded)
                foreach(var c in categoryTree.Children(id))foreach(var child in Walk(c.Id))yield return child;
        }
        yield return -1;
        foreach(var c in categoryTree.Children(null))foreach(var id in Walk(c.Id))yield return id;
        yield return 0;
    }
    private long? CategoryAt(Point point,bool headerOnly)
    {
        if(!categoryView.IsVisible||categoryView.TranslatePoint(new Point(),this) is not Point origin||
            !new Rect(origin,categoryView.Bounds.Size).Contains(point))return null;
        foreach(var id in VisibleCategoryKeys())
        {
            if(!nodes.TryGetValue(id,out var n)||n.Header is not Border header||header.Bounds.Height<=0||
                header.TranslatePoint(new Point(),this) is not Point h)continue;
            if(point.Y>=h.Y&&point.Y<h.Y+header.Bounds.Height&&(!headerOnly||point.X>=h.X))return id;
        }
        return null;
    }
    private static long[] ChooseRange(long clicked,long? anchor,long[] order,IEnumerable<long> current,KeyModifiers modifiers)
    {
        bool ctrl=modifiers.HasFlag(KeyModifiers.Control),shift=modifiers.HasFlag(KeyModifiers.Shift);
        var selected=current.ToHashSet();
        if(shift)
        {
            int a=Array.IndexOf(order,anchor??clicked),b=Array.IndexOf(order,clicked);
            if(a<0)a=b;
            if(!ctrl)selected.Clear();
            if(b>=0)for(int i=Math.Min(a,b);i<=Math.Max(a,b);i++)selected.Add(order[i]);
        }
        else if(ctrl){if(!selected.Remove(clicked))selected.Add(clicked);}
        else{selected.Clear();selected.Add(clicked);}
        return order.Where(selected.Contains).ToArray();
    }
    private void ClickCategory(long id,KeyModifiers keys)
    {
        var next=ChooseRange(id,categoryAnchor??categoryKey,VisibleCategoryKeys().ToArray(),categoryKeys,keys);
        if(!keys.HasFlag(KeyModifiers.Shift))categoryAnchor=id;
        SelectCategories(next,id);
    }
    private long[] SelectedItemIds()=>results.SelectedItems?.OfType<Component>().Select(c=>c.Id).ToArray()??Array.Empty<long>();
    private void SelectItems(IEnumerable<long> ids,long primary)
    {
        var selected=ids.ToHashSet();
        var rows=results.ItemsSource?.OfType<Component>().Where(c=>selected.Contains(c.Id)).OrderBy(c=>c.Id==primary?0:1).ToArray()??Array.Empty<Component>();
        var previous=refreshing;refreshing=true;
        try
        {
            results.SelectedItems!.Clear();
            foreach(var item in rows)results.SelectedItems.Add(item);
        }
        finally{refreshing=previous;}
        ShowDetails();FollowSearchSelection();
    }
    private void ClickItem(long id,KeyModifiers keys)
    {
        var ordered=results.ItemsSource?.OfType<Component>().Select(c=>c.Id).ToArray()??Array.Empty<long>();
        var selection=ChooseRange(id,itemAnchor??Selected?.Id,ordered,SelectedItemIds(),keys);
        if(!keys.HasFlag(KeyModifiers.Shift))itemAnchor=id;
        SelectItems(selection,id);
    }
    private void StartGesture(object? sender,PointerPressedEventArgs e)
    {
        if(photoOverlay!=null)return;
        var state=e.GetCurrentPoint(this).Properties;
        if(!state.IsLeftButtonPressed&&!state.IsRightButtonPressed)return;
        if(gesture!=null)CancelGesture();
        if(e.Source is Visual v&&v.GetVisualAncestors().Prepend(v).OfType<ScrollBar>().Any())return;
        var point=e.GetPosition(this);
        bool modified=e.KeyModifiers.HasFlag(KeyModifiers.Control)||e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if(CategoryAt(point,true) is long category)
        {
            if(state.IsRightButtonPressed){if(categoryKeys.Contains(category)&&categoryKeys.Count>1)e.Handled=true;return;}
            var defer=!modified&&categoryKeys.Contains(category)&&categoryKeys.Count>1;
            if(!defer)ClickCategory(category,e.KeyModifiers);
            var ids=CategoryTargets(category);
            gesture=new(e.Pointer,point,true,ids,category,defer,true);
            e.Pointer.Capture(this);categoryView.Focus();e.Handled=true;return;
        }
        if(e.Source is not Visual source)return;
        var ancestry=source.GetVisualAncestors().Prepend(source).ToArray();
        var row=ancestry.OfType<Grid>().FirstOrDefault(g=>g.Tag is Component);
        var item=row?.Tag as Component??ancestry.OfType<ListBoxItem>().FirstOrDefault()?.DataContext as Component;
        if(item==null)return;
        if(state.IsRightButtonPressed){if(SelectedItemIds().Contains(item.Id)&&SelectedItemIds().Length>1)e.Handled=true;return;}
        bool photoButton=ancestry.OfType<Button>().Any();
        bool deferItem=!modified&&SelectedItemIds().Contains(item.Id)&&SelectedItemIds().Length>1;
        if(!photoButton&&!deferItem)ClickItem(item.Id,e.KeyModifiers);
        gesture=new(e.Pointer,point,false,ItemTargets(item),item.Id,deferItem,!photoButton);
        if(!photoButton){e.Pointer.Capture(this);results.Focus();e.Handled=true;}
    }
    private bool ValidDrop(DragGesture g,long? key)
    {
        if(key==null||g.Ids.Length==0)return false;
        if(!g.Categories)return true;
        if(key==0)return false;
        return key<0||!g.Ids.Any(id=>categoryTree.Descendants(id).Contains(key.Value));
    }
    private void ContinueGesture(object? sender,PointerEventArgs e)
    {
        if(gesture is not {} g||!ReferenceEquals(e.Pointer,g.Pointer))return;
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed){CancelGesture();return;}
        var point=e.GetPosition(this);
        if(!dragging&&Math.Abs(point.X-g.Origin.X)+Math.Abs(point.Y-g.Origin.Y)<7)return;
        if(g.Ids.Length==0)return; // virtual All/Uncategorized rows cannot be dragged
        if(!dragging)
        {
            dragging=true;previousDragStatus=status.Text;
            e.Pointer.Capture(this); // also cancels a photo button's click when dragged
        }
        var target=CategoryAt(point,false);var valid=ValidDrop(g,target);
        if(highlighted!=null)highlighted.Background=Brushes.Transparent;
        highlighted=null;
        if(valid&&target is long k&&nodes.TryGetValue(k,out var n)&&n.Header is Border header)
        {
            highlighted=header;header.Background=GraphiteTheme.Selection;
            status.Text=$"Переместить {(g.Categories?(storageMode?"места":"категории"):"предметы")} ({g.Ids.Length}) → "+(k>0?categoryTree.Path(k):g.Categories?"В корень":Unassigned);
        }
        else status.Text="Перетащи выделенное на нужную категорию";
        Cursor=valid?(moveCursor??=new Cursor(StandardCursorType.SizeAll)):(noDropCursor??=new Cursor(StandardCursorType.No));
        e.Handled=true;
    }
    private async void FinishGesture(object? sender,PointerReleasedEventArgs e)
    {
        if(gesture is not {} g||!ReferenceEquals(e.Pointer,g.Pointer)||e.InitialPressMouseButton!=MouseButton.Left)return;
        bool wasDragging=dragging;var target=CategoryAt(e.GetPosition(this),false);
        bool valid=wasDragging&&ValidDrop(g,target);
        CancelGesture();
        if(wasDragging)
        {
            e.Handled=true;
            if(!valid||target is not long key)return;
            try
            {
                long? category=key>0?key:null;
                if(g.Categories)MoveCategoryGroup(g.Ids,category);
                else
                {
                    if(storageMode)store.MoveItemsToLocation(g.Ids,category);else store.MoveItems(g.Ids,category);categoryKey=key;categoryKeys=new(){key};Reload(g.Ids[0]);
                    SelectItems(g.Ids,g.Ids[0]);
                }
            }
            catch(Exception ex){await Ui.Error(this,ex);}
        }
        else if(g.OwnsPress)
        {
            e.Handled=true;
            if(g.CollapseOnClick){if(g.Categories)ClickCategory(g.Source,KeyModifiers.None);else ClickItem(g.Source,KeyModifiers.None);}
        }
    }
    private void CancelGesture()
    {
        var previous=gesture;gesture=null;
        if(highlighted!=null){highlighted.Background=Brushes.Transparent;highlighted=null;}
        if(dragging){Cursor=null;status.Text=previousDragStatus??status.Text;}
        dragging=false;previousDragStatus=null;
        if(previous!=null&&ReferenceEquals(previous.Pointer.Captured,this))previous.Pointer.Capture(null);
    }
}
