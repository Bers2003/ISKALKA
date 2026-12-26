namespace Iskalka.Core;

public sealed record Attachment(long Id, string OriginalName, string StoredName, bool IsPhoto);
public sealed record PendingAttachment(string SourcePath, string OriginalName, bool IsPhoto);
public sealed record Component(long Id, string Name, string Marking, string Category, int Quantity,
    string Location, string Description, string Notes, IReadOnlyList<Attachment> Attachments)
{
    public long? CategoryId { get; init; }
    public static Component Empty => new(0, "", "", "", 0, "", "", "", Array.Empty<Attachment>());
}
public sealed record SearchHit(Component Item, int Score);

public sealed record Category(long Id,string Name,long? ParentId);
