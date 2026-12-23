namespace EventStorage.Exceptions;

/// <summary>
/// Thrown when the payload of an inbox/outbox event cannot be deserialized to its type. It is not retryable, since the
/// payload never changes, so the event gets the DeadLettered status right away.
/// </summary>
public class EventDeserializationException(Exception innerException, string message)
    : EventStoreException(innerException, message);
