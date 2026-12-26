namespace Iskalka.Core;

public sealed record Attachment(long Id, string OriginalName, string StoredName, bool IsPhoto);
public sealed record PendingAttachment(string SourcePath, string OriginalName, bool IsPhoto);
public sealed record Component(long Id, string Name, string Marking, string Category, decimal Quantity,
    string Location, string Description, string Notes, IReadOnlyList<Attachment> Attachments)
{
    public long? CategoryId { get; init; }
    public long? LocationId { get; init; }
    public string Unit { get; init; } = "шт.";
    public IReadOnlyList<AttributeValue> Attributes { get; init; } = Array.Empty<AttributeValue>();
    public static Component Empty => new(0, "", "", "", 0, "", "", "", Array.Empty<Attachment>());
}
public sealed record SearchHit(Component Item, int Score);

public sealed record Category(long Id,string Name,long? ParentId);

public sealed record AttributeDefinition(long Id,long? CategoryId,string Name,string Kind,string Unit,bool Archived);
public sealed record AttributeValue(long DefinitionId,string Name,string Kind,string Unit,string Value);
public sealed record QuantityChange(DateTimeOffset At,decimal? Before,string? BeforeUnit,decimal After,string AfterUnit,string Reason);
