namespace ClaimsPlatform.Api.Outbox;

// An event waiting to be published, written in the same transaction as the change that raised it.
public sealed class OutboxMessage
{
    private OutboxMessage()
    {
    }

    public OutboxMessage(Guid id, string type, string key, string payload, DateTimeOffset occurredAt)
    {
        Id = id;
        Type = type;
        Key = key;
        Payload = payload;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; private set; }
    public string Type { get; private set; } = null!;
    public string Key { get; private set; } = null!;
    public string Payload { get; private set; } = null!;
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset? PublishedAt { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    public void MarkPublished(DateTimeOffset now) => PublishedAt = now;

    // A failure caused by the message itself; counts toward the publisher's attempt limit.
    public void RecordFailure(string error)
    {
        Attempts++;
        RecordTransientFailure(error);
    }

    // A failure caused by Kafka being unavailable; recorded but not counted.
    public void RecordTransientFailure(string error) => LastError = error.Length > 2000 ? error[..2000] : error;
}
