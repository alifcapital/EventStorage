using EventStorage.Exceptions;

namespace EventStorage.Configurations;

public record InboxOrOutboxStructure
{
    /// <summary>
    /// To enable using an inbox/outbox for storing all received/sending events. Default value is "false".
    /// </summary>
    public bool IsEnabled { get; init; } = false;

    /// <summary>
    /// The table name of Inbox/Outbox for storing all received/sending events. Default value is "Inbox" if it is for Inbox, otherwise "Outbox".
    /// </summary>
    public string TableName { get; set; }

    /// <summary>
    /// Maximum concurrency tasks to execute received/publishing events. Default value is "10".
    /// </summary>
    public int MaxConcurrency { get; init; } = 10;

    /// <summary>
    /// The maximum number of events to fetch and process in a single batch. Default value is "100".
    /// </summary>
    public int MaxEventsToFetch { get; init; } = 100;

    /// <summary>
    /// For increasing the TryAfterAt by the TryAfterMinutesIfTryCountExceeded when the TryCount is higher than the value. Default value is "10".
    /// </summary>
    public int TryCount { get; init; } = 10;

    /// <summary>
    /// For increasing the TryAfterAt to amount of seconds on each failure while the TryCount is not higher than the max try count. Default value is "5".
    /// </summary>
    public int TryAfterSeconds { get; init; } = 5;

    /// <summary>
    /// For increasing the TryAfterAt to amount of minutes if the event fails and the TryCount is higher than the max try count. Default value is "5".
    /// </summary>
    public int TryAfterMinutesIfTryCountExceeded { get; init; } = 5;

    /// <summary>
    /// The maximum number of attempts to process a failed event. When it is reached, the event gets the
    /// <see cref="Models.EventStatus.DeadLettered"/> status and is not retried automatically anymore.
    /// Default value is "0", which means no limit: the event is retried every TryAfterMinutesIfTryCountExceeded minutes forever.
    /// </summary>
    public int MaxTryCount { get; init; }

    /// <summary>
    /// Decides whether an exception thrown while processing an event is not retryable, for example a business rule
    /// violation which will fail on every retry. Such an event gets the <see cref="Models.EventStatus.DeadLettered"/>
    /// status right away. The exception is passed without the reflection/task wrappers. Deserialization errors of the
    /// event's payload are always not retryable. It can be set only from code, in the options of AddEventStore.
    /// </summary>
    public Func<Exception, bool> IsNonRetryableException { get; set; }

    /// <summary>
    /// For increasing the TryAfterAt to amount of minutes if the event not found to publish or receive. Default value is "60".
    /// </summary>
    public int TryAfterMinutesIfEventNotFound { get; init; } = 60;

    /// <summary>
    /// Seconds to delay for processing events. Default value is "1".
    /// </summary>
    public int SecondsToDelayProcessEvents { get; init; } = 1;

    /// <summary>
    /// When the processor fetches a batch of events, they are marked as "Processing" and other instances skip them for
    /// this number of seconds. It is counted from the fetch time of the whole batch, not from the start of each event,
    /// so it must be longer than processing all events of a batch (MaxEventsToFetch / MaxConcurrency rounds). If an
    /// instance stops before finishing its batch (crash, kill), the unfinished events are fetched again after this time.
    /// If it is too short, an event may be processed twice. Default value is "600".
    /// </summary>
    public int SecondsToWaitForFetchedEventsToBeProcessed { get; init; } = 600;

    /// <summary>
    /// Days to cleaning up the processed events. Default value is "0". It will work when value is higher than or equal 1.
    /// </summary>
    public int DaysToCleanUpEvents { get; init; }

    /// <summary>
    /// Hours to delay for cleaning up the processed events. Default value is "1".
    /// </summary>
    public int HoursToDelayCleanUpEvents { get; init; } = 1;

    /// <summary>
    /// The maximum length of the failure reason to store. Longer reasons are truncated. Default value is "4000". The "0" value means no limit.
    /// </summary>
    public int MaxFailureReasonLength { get; init; } = 4000;

    /// <summary>
    /// To store the stack trace of the exception in the failure reason. Default value is "false",
    /// since stack traces (and messages) of exceptions may carry personal or account data.
    /// </summary>
    public bool StoreFailureStackTrace { get; init; }

    /// <summary>
    /// The database connection string of Inbox/Outbox for storing or reading all received/sending events.
    /// </summary>
    public string ConnectionString { get; set; }

    #region Methods

    /// <summary>
    /// Gets the time until which the fetched events stay locked. Fractions of a second are truncated, since the
    /// database rounds the stored time to whole seconds and unlocking finds the events by the exact same value.
    /// </summary>
    internal DateTime GetProcessingTimeoutAt()
    {
        var processingTimeoutAt = DateTime.Now.AddSeconds(SecondsToWaitForFetchedEventsToBeProcessed);
        return processingTimeoutAt.AddTicks(-(processingTimeoutAt.Ticks % TimeSpan.TicksPerSecond));
    }

    /// <summary>
    /// Checks whether the event which failed with the exception may be retried: the exception is not a deserialization
    /// error, it is not marked as not retryable by <see cref="IsNonRetryableException"/>, and the event has not reached
    /// <see cref="MaxTryCount"/> yet.
    /// </summary>
    /// <param name="exception">The exception without the reflection/task wrappers.</param>
    /// <param name="tryCount">The try count of the event including the failed attempt.</param>
    internal bool CanBeRetried(Exception exception, int tryCount)
    {
        if (exception is EventDeserializationException)
            return false;

        if (MaxTryCount > 0 && tryCount >= MaxTryCount)
            return false;

        return IsNonRetryableException?.Invoke(exception) != true;
    }

    /// <summary>
    /// Checks whether the failed attempt is the first one after which the event is retried every
    /// TryAfterMinutesIfTryCountExceeded minutes instead of every TryAfterSeconds seconds. Only this failure of a
    /// retryable event is logged as an error, so a failing event is reported once instead of on every retry.
    /// The other attempts are logged as warnings.
    /// </summary>
    /// <param name="tryCount">The try count of the event including the failed attempt.</param>
    internal bool IsSwitchingToSlowRetries(int tryCount) => tryCount == TryCount + 1;

    #endregion
}