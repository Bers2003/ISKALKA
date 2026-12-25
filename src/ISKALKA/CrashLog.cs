namespace Iskalka;
internal static class CrashLog
{
    public static void Write(Exception error)
    {
        try{var dir=Path.Combine(AppContext.BaseDirectory,"data");Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir,"crash.log"),$"{DateTimeOffset.Now:O}\n{error}\n\n");}catch{}
    }
}
