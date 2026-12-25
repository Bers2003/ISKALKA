using Avalonia.Media.Imaging;
namespace Iskalka;

// Never dispose a bitmap while Avalonia's compositor may still hold a reference.
// A small LRU-like cache keeps recently displayed thumbnails alive between searches.
internal sealed class ThumbnailCache
{
    private const int Capacity=256;
    private readonly Dictionary<(string,int),(Bitmap? Item,long Use)> cache=new();
    private long clock;
    public Bitmap? Get(string path,int width)
    {
        var key=(path,width);
        if(cache.TryGetValue(key,out var hit)){cache[key]=(hit.Item,++clock);return hit.Item;}
        var image=Ui.LoadThumbnail(path,width);
        if(cache.Count>=Capacity)cache.Remove(cache.MinBy(x=>x.Value.Use).Key);
        cache[key]=(image,++clock);return image;
    }
}
