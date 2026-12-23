using System.Reflection;
using EventStorage.Configurations;
using EventStorage.Exceptions;
using EventStorage.Inbox;
using EventStorage.Inbox.Models;
using EventStorage.Inbox.Repositories;
using EventStorage.Management.Models;
using EventStorage.Models;
using EventStorage.Tests.Domain;
using EventStorage.Tests.Domain.Module1;
using InMemoryMessaging.Management.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using IServiceScopeFactory = Microsoft.Extensions.DependencyInjection.IServiceScopeFactory;

namespace EventStorage.Tests.UnitTests.Inbox;

internal class InboxEventsProcessorTests
{
    private InboxEventsProcessor _inboxEventsProcessor;
    private IServiceProvider _serviceProvider;
    private IInboxRepository _inboxRepository;
    private ILogger<InboxEventsProcessor> _logger;

    #region SetUp

    [SetUp]
    public void Setup()
    {
        var serviceProvider = Substitute.For<IKeyedServiceProvider>();
        _logger = Substitute.For<ILogger<InboxEventsProcessor>>();
        serviceProvider.GetService(typeof(ILogger<InboxEventsProcessor>)).Returns(_logger);
        _inboxRepository = Substitute.For<IInboxRepository>();
        serviceProvider.GetService(typeof(IInboxRepository)).Returns(_inboxRepository);
        _serviceProvider = serviceProvider;

        CreateInboxEventsProcessor(new InboxOrOutboxStructure
            { MaxConcurrency = 1, TryCount = 3, TryAfterMinutesIfTryCountExceeded = 5, TryAfterMinutesIfEventNotFound = 10 });
    }

    #endregion

    #region AddHandler

    [Test]
    public void AddHandler_OneEventWithSingleHandler_OneHandlerInformationShouldAddToDictionary()
    {
        var typeOfReceiveEvent = typeof(SimpleEntityWasCreated);
        var typeOfEventReceiver = typeof(SimpleEntityWasCreatedHandler);
        var providerType = EventProviderType.Unknown;
        _inboxEventsProcessor.AddHandler(typeOfReceiveEvent, typeOfEventReceiver, providerType);

        var handlers = GetHandlersInformation();

        var handlerKey = InboxEventsProcessor.GetHandlerKey(typeOfReceiveEvent.Name, providerType.ToString());
        Assert.That(handlers.ContainsKey(handlerKey), Is.True);

        var handlersInformation = handlers[handlerKey];
        Assert.That(handlersInformation.Count, Is.EqualTo(1));
        Assert.That(handlersInformation.Any(r =>
                r.EventType == typeOfReceiveEvent && r.EventHandlerType == typeOfEventReceiver),
            Is.True);
    }

    [Test]
    public void AddHandler_OneEventWithTwoHandlers_TwoHandlersInformationShouldAddToDictionary()
    {
        var typeOfReceiveEvent1 = typeof(UserCreated);
        var typeOfReceiveEvent2 = typeof(UserCreated);
        var typeOfEventHandler1 = typeof(Domain.Module1.UserCreatedHandler);
        var typeOfEventHandler2 = typeof(Domain.Module2.UserCreatedHandler);
        var providerType = EventProviderType.MessageBroker;
        _inboxEventsProcessor.AddHandler(typeOfReceiveEvent1, typeOfEventHandler1, providerType);
        _inboxEventsProcessor.AddHandler(typeOfReceiveEvent2, typeOfEventHandler2, providerType);

        var receivers = GetHandlersInformation();

        var receiverKey = InboxEventsProcessor.GetHandlerKey(typeOfReceiveEvent1.Name, providerType.ToString());
        Assert.That(receivers.ContainsKey(receiverKey), Is.True);

        var receiversInformation = receivers[receiverKey];
        Assert.That(receiversInformation.Count, Is.EqualTo(2));
        Assert.That(receiversInformation.Any(r =>
            r.EventType == typeOfReceiveEvent1 && r.EventHandlerType == typeOfEventHandler1), Is.True);
        Assert.That(receiversInformation.Any(r =>
            r.EventType == typeOfReceiveEvent2 && r.EventHandlerType == typeOfEventHandler2), Is.True);
    }

    #endregion

    #region ExecuteUnprocessedEvents

    [Test]
    public async Task ExecuteUnprocessedEvents_ThereIsNoEventsToProcess_ShouldNotProcessedAnyEvents()
    {
        _inboxRepository.LockUnprocessedEventsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns([]);

        var scope = Substitute.For<IServiceScope>();
        var serviceScopeFactory = Substitute.For<IServiceScopeFactory>();
        _serviceProvider.GetService(typeof(IServiceScopeFactory)).Returns(serviceScopeFactory);
        serviceScopeFactory.CreateScope().Returns(scope);
        scope.ServiceProvider.Returns(_serviceProvider);
        scope.ServiceProvider.GetService(typeof(SimpleEntityWasCreatedHandler))
            .Returns(new SimpleEntityWasCreatedHandler());

        await _inboxEventsProcessor.ExecuteUnprocessedEventsAsync(CancellationToken.None);

        await _inboxRepository
            .DidNotReceive()
            .UpdateEventAsync(Arg.Any<InboxMessage>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExecuteUnprocessedEvents_ThereIsTwoEventsToProcess_BothShouldBeProcessed()
    {
        var inboxEvent1 = new InboxMessage
        {
            Id = Guid.NewGuid(),
            EventName = nameof(SimpleEntityWasCreated),
            EventPath = typeof(SimpleEntityWasCreated).Namespace,
            Provider = "Unknown",
            Payload = "{}",
            Headers = null,
            AdditionalData = null,
            NamingPolicyType = nameof(NamingPolicyType.PascalCase),
            TryCount = 0,
            TryAfterAt = DateTime.UtcNow.AddMinutes(-1)
        };
        var inboxEvent2 = new InboxMessage
        {
            Id = Guid.NewGuid(),
            EventName = nameof(SimpleEntityWasCreated),
            EventPath = typeof(SimpleEntityWasCreated).Namespace,
            Provider = "Unknown",
            Payload = "{}",
            Headers = null,
            AdditionalData = null,
            NamingPolicyType = nameof(NamingPolicyType.PascalCase),
            TryCount = 0,
            TryAfterAt = DateTime.UtcNow.AddMinutes(-1)
        };

        var items = new[] { inboxEvent1, inboxEvent2 };
        _inboxRepository.LockUnprocessedEventsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(items);

        var scope = Substitute.For<IServiceScope>();
        var serviceScopeFactory = Substitute.For<IServiceScopeFactory>();
        _serviceProvider.GetService(typeof(IServiceScopeFactory)).Returns(serviceScopeFactory);
        serviceScopeFactory.CreateScope().Returns(scope);
        scope.ServiceProvider.Returns(_serviceProvider);
        scope.ServiceProvider.GetService(typeof(SimpleEntityWasCreatedHandler))
            .Returns(new SimpleEntityWasCreatedHandler());

        _inboxEventsProcessor.AddHandler(typeof(SimpleEntityWasCreated), typeof(SimpleEntityWasCreatedHandler),
            EventProviderType.Unknown);

        await _inboxEventsProcessor.ExecuteUnprocessedEventsAsync(CancellationToken.None);

        await _inboxRepository
            .Received(2)
            .UpdateEventAsync(Arg.Any<InboxMessage>(), Arg.Any<CancellationToken>());
        await _inboxRepository.DidNotReceive().UnlockEventsAsync(Arg.Any<IEnumerable<InboxMessage>>(),
            Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ExecuteUnprocessedEvents_HandlingOneEventFails_ShouldUnlockOnlyThatEvent()
    {
        MockServiceScope();
        _inboxEventsProcessor.AddHandler(typeof(SimpleEntityWasCreated), typeof(SimpleEntityWasCreatedHandler),
            EventProviderType.Unknown);
        var handledEvent = CreateInboxMessage("{}");
        var notHandledEvent = CreateInboxMessage("{}");
        _inboxRepository.LockUnprocessedEventsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns([handledEvent, notHandledEvent]);
        _inboxRepository.UpdateEventAsync(notHandledEvent, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<bool>(new EventStoreException("Test failure")));

        await Assert.ThrowsAsync<EventStoreException>(() =>
            _inboxEventsProcessor.ExecuteUnprocessedEventsAsync(CancellationToken.None));

        await _inboxRepository.Received(1).UnlockEventsAsync(
            Arg.Is<IEnumerable<InboxMessage>>(events => events.Single() == notHandledEvent), Arg.Any<DateTime>(),
            CancellationToken.None);
    }

    [Test]
    public async Task ExecuteUnprocessedEvents_CancelledAfterLockingEvents_ShouldUnlockEventsWithTheSameProcessingTimeout()
    {
        MockServiceScope();
        _inboxEventsProcessor.AddHandler(typeof(SimpleEntityWasCreated), typeof(SimpleEntityWasCreatedHandler),
            EventProviderType.Unknown);
        using var stoppingTokenSource = new CancellationTokenSource();
        var items = new[] { CreateInboxMessage("{}") };
        var processingTimeoutAt = default(DateTime);
        _inboxRepository.LockUnprocessedEventsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                processingTimeoutAt = callInfo.ArgAt<DateTime>(1);
                stoppingTokenSource.Cancel();
                return items;
            });

        await Assert.CatchAsync<OperationCanceledException>(() =>
            _inboxEventsProcessor.ExecuteUnprocessedEventsAsync(stoppingTokenSource.Token));

        Assert.That(processingTimeoutAt, Is.EqualTo(DateTime.Now.AddSeconds(600)).Within(TimeSpan.FromSeconds(5)));
        await _inboxRepository.DidNotReceive().UpdateEventAsync(Arg.Any<InboxMessage>(), Arg.Any<CancellationToken>());
        await _inboxRepository.Received(1).UnlockEventsAsync(
            Arg.Is<IEnumerable<InboxMessage>>(events => events.SequenceEqual(items)), processingTimeoutAt,
            CancellationToken.None);
    }

    [Test]
    public async Task ExecuteUnprocessedEvents_EventCannotBeExecuted_ShouldUnlockOnlyThatEvent()
    {
        MockServiceScope();
        _inboxEventsProcessor.AddHandler(typeof(SimpleEntityWasCreated), typeof(SimpleEntityWasCreatedHandler),
            EventProviderType.Unknown);
        var pendingEvent = CreateInboxMessage("{}");
        var processedEvent = CreateInboxMessage("{}");
        processedEvent.Processed();
        _inboxRepository.LockUnprocessedEventsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns([pendingEvent, processedEvent]);

        await _inboxEventsProcessor.ExecuteUnprocessedEventsAsync(CancellationToken.None);

        await _inboxRepository.Received(1).UpdateEventAsync(pendingEvent, Arg.Any<CancellationToken>());
        await _inboxRepository.Received(1).UnlockEventsAsync(
            Arg.Is<IEnumerable<InboxMessage>>(events => events.Single() == processedEvent), Arg.Any<DateTime>(),
            CancellationToken.None);
    }

    [Test]
    public async Task ExecuteUnprocessedEvents_UnlockingEventsFails_ShouldNotThrow()
    {
        MockServiceScope();
        var processedEvent = CreateInboxMessage("{}");
        processedEvent.Processed();
        _inboxRepository.LockUnprocessedEventsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns([processedEvent]);
        _inboxRepository.UnlockEventsAsync(Arg.Any<IEnumerable<InboxMessage>>(), Arg.Any<DateTime>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new EventStoreException("Test failure")));

        await Assert.DoesNotThrowAsync(() => _inboxEventsProcessor.ExecuteUnprocessedEventsAsync(CancellationToken.None));
    }

    [Test]
    public async Task ExecuteUnprocessedEvents_UnlockingEventsFails_ShouldLogErrorWithException()
    {
        MockServiceScope();
        var processedEvent = CreateInboxMessage("{}");
        processedEvent.Processed();
        _inboxRepository.LockUnprocessedEventsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns([processedEvent]);
        _inboxRepository.UnlockEventsAsync(Arg.Any<IEnumerable<InboxMessage>>(), Arg.Any<DateTime>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new EventStoreException("Test failure")));

        await _inboxEventsProcessor.ExecuteUnprocessedEventsAsync(CancellationToken.None);

        AssertIsLoggedWithException(LogLevel.Error, "Test failure");
    }

    [Test]
    public async Task ExecuteUnprocessedEvents_HandlerFailsWhileStopping_ShouldUnlockEventWithoutUpdatingIt()
    {
        MockServiceScope();
        _inboxEventsProcessor.AddHandler(typeof(SimpleEntityWasCreated), typeof(SimpleEntityWasCreatedHandler),
            EventProviderType.Unknown);
        using var stoppingTokenSource = new CancellationTokenSource();
        MockHandlerFailsWhileStopping(stoppingTokenSource);
        var inboxEvent = CreateInboxMessage("{}");
        _inboxRepository.LockUnprocessedEventsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns([inboxEvent]);

        await Assert.CatchAsync<OperationCanceledException>(() =>
            _inboxEventsProcessor.ExecuteUnprocessedEventsAsync(stoppingTokenSource.Token));

        await _inboxRepository.DidNotReceive().UpdateEventAsync(Arg.Any<InboxMessage>(), Arg.Any<CancellationToken>());
        await _inboxRepository.Received(1).UnlockEventsAsync(
            Arg.Is<IEnumerable<InboxMessage>>(events => events.Single() == inboxEvent), Arg.Any<DateTime>(),
            CancellationToken.None);
    }

    [Test]
    public async Task ExecuteUnprocessedEvents_StoppingTokenIsPassed_ShouldPassItToRepository()
    {
        MockServiceScope();
        using var stoppingTokenSource = new CancellationTokenSource();
        _inboxRepository.LockUnprocessedEventsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns([]);

        await _inboxEventsProcessor.ExecuteUnprocessedEventsAsync(stoppingTokenSource.Token);

        await _inboxRepository.Received(1).LockUnprocessedEventsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), stoppingTokenSource.Token);
    }

    [Test]
    public async Task ExecuteUnprocessedEvents_CancellationRequested_ShouldThrowWithoutFetchingEvents()
    {
        MockServiceScope();
        using var stoppingTokenSource = new CancellationTokenSource();
        stoppingTokenSource.Cancel();

        await Assert.CatchAsync<OperationCanceledException>(() =>
            _inboxEventsProcessor.ExecuteUnprocessedEventsAsync(stoppingTokenSource.Token));
        await _inboxRepository.DidNotReceive()
            .LockUnprocessedEventsAsync(Arg.Any<int>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    #endregion

    #region ProcessSingleEventAsync

    [Test]
    public async Task ProcessSingleEventAsync_EventIsAlreadyProcessed_ShouldSkipWithoutUpdating()
    {
        MockServiceScope();
        _inboxEventsProcessor.AddHandler(typeof(SimpleEntityWasCreated), typeof(SimpleEntityWasCreatedHandler),
            EventProviderType.Unknown);
        var inboxEvent = CreateInboxMessage("{}");
        inboxEvent.Processed();

        var result = await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null,
            CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(MessageActionResultStatus.InvalidState));
        await _inboxRepository.DidNotReceive().UpdateEventAsync(Arg.Any<InboxMessage>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ProcessSingleEventAsync_ProcessedEventWithForce_ShouldExecuteAgain()
    {
        MockServiceScope();
        _inboxEventsProcessor.AddHandler(typeof(SimpleEntityWasCreated), typeof(SimpleEntityWasCreatedHandler),
            EventProviderType.Unknown);
        var inboxEvent = CreateInboxMessage("{}");
        inboxEvent.Processed();
        var request = new EventActionRequest { PerformedBy = "operator", Comment = "Re-run", Force = true };

        var result = await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, request, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(inboxEvent.Status, Is.EqualTo(EventStatus.Processed));
        Assert.That(inboxEvent.UpdatedBy, Is.EqualTo("operator"));
        Assert.That(inboxEvent.StatusComment, Is.EqualTo("Re-run"));
        await _inboxRepository.Received(1).UpdateEventAsync(inboxEvent, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ProcessSingleEventAsync_PayloadCannotBeDeserialized_ShouldDeadLetterEventAndStoreFailureReason()
    {
        MockServiceScope();
        _inboxEventsProcessor.AddHandler(typeof(SimpleEntityWasCreated), typeof(SimpleEntityWasCreatedHandler),
            EventProviderType.Unknown);
        var inboxEvent = CreateInboxMessage("not a json");

        var result = await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null,
            CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(MessageActionResultStatus.Failed));
        Assert.That(inboxEvent.Status, Is.EqualTo(EventStatus.DeadLettered));
        Assert.That(inboxEvent.TryCount, Is.EqualTo(1));
        Assert.That(inboxEvent.FailureReason, Does.StartWith(
            $"EventStorage.Exceptions.EventDeserializationException: Could not deserialize the inbox event to the {typeof(SimpleEntityWasCreated).FullName} type."));
        Assert.That(inboxEvent.FailureReason, Does.Contain("System.Text.Json.JsonException"));
        Assert.That(result.FailureReason, Is.EqualTo(inboxEvent.FailureReason));
        await _inboxRepository.Received(1).UpdateEventAsync(inboxEvent, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ProcessSingleEventAsync_ThereIsNoHandler_ShouldStoreFailureReason()
    {
        MockServiceScope();
        var inboxEvent = CreateInboxMessage("{}");

        var result = await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null,
            CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(MessageActionResultStatus.Failed));
        Assert.That(inboxEvent.Status, Is.EqualTo(EventStatus.Failed));
        Assert.That(inboxEvent.FailureReason, Is.EqualTo(
            $"No event handler configured for the {nameof(SimpleEntityWasCreated)} event with the Unknown provider."));
        Assert.That(inboxEvent.TryAfterAt, Is.EqualTo(DateTime.Now.AddMinutes(10)).Within(TimeSpan.FromSeconds(5)));
        await _inboxRepository.Received(1).UpdateEventAsync(inboxEvent, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ProcessSingleEventAsync_CancellationTokenIsPassed_ShouldPassItToUpdate()
    {
        MockServiceScope();
        using var cancellationTokenSource = new CancellationTokenSource();
        var inboxEvent = CreateInboxMessage("{}");

        await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null,
            cancellationTokenSource.Token);

        await _inboxRepository.Received(1).UpdateEventAsync(inboxEvent, cancellationTokenSource.Token);
    }

    [Test]
    public async Task ProcessSingleEventAsync_HandlerExists_ShouldResolveHandlerAndRepositoryFromOneScope()
    {
        // The handler is registered only in the scope, so it cannot be resolved from the root service provider.
        var scopeServiceProvider = Substitute.For<IServiceProvider>();
        scopeServiceProvider.GetService(typeof(IInboxRepository)).Returns(_inboxRepository);
        scopeServiceProvider.GetService(typeof(SimpleEntityWasCreatedHandler))
            .Returns(new SimpleEntityWasCreatedHandler());
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(scopeServiceProvider);
        var serviceScopeFactory = Substitute.For<IServiceScopeFactory>();
        serviceScopeFactory.CreateScope().Returns(scope);
        _serviceProvider.GetService(typeof(IServiceScopeFactory)).Returns(serviceScopeFactory);
        _inboxEventsProcessor.AddHandler(typeof(SimpleEntityWasCreated), typeof(SimpleEntityWasCreatedHandler),
            EventProviderType.Unknown);
        var inboxEvent = CreateInboxMessage("{}");

        var result = await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        serviceScopeFactory.Received(1).CreateScope();
        scopeServiceProvider.Received(1).GetService(typeof(SimpleEntityWasCreatedHandler));
        await _inboxRepository.Received(1).UpdateEventAsync(inboxEvent, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task ProcessSingleEventAsync_HandlerFailsBeforeSwitchingToSlowRetries_ShouldMarkEventAsFailedAndLogWarningWithException()
    {
        MockServiceScope();
        AddSimpleEntityWasCreatedHandler();
        MockHandlerFails(new InvalidOperationException("Test failure"));
        var inboxEvent = CreateInboxMessage("{}", tryCount: 2);

        var result = await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null,
            CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(MessageActionResultStatus.Failed));
        Assert.That(inboxEvent.Status, Is.EqualTo(EventStatus.Failed));
        Assert.That(inboxEvent.TryCount, Is.EqualTo(3));
        await _inboxRepository.Received(1).UpdateEventAsync(inboxEvent, Arg.Any<CancellationToken>());
        AssertIsLoggedWithException(LogLevel.Warning, "Test failure");
        AssertErrorIsNotLogged();
    }

    [Test]
    public async Task ProcessSingleEventAsync_HandlerFailsAndSwitchesToSlowRetries_ShouldMarkEventAsFailedAndLogErrorWithException()
    {
        MockServiceScope();
        AddSimpleEntityWasCreatedHandler();
        MockHandlerFails(new InvalidOperationException("Test failure"));
        var inboxEvent = CreateInboxMessage("{}", tryCount: 3);

        await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null, CancellationToken.None);

        Assert.That(inboxEvent.Status, Is.EqualTo(EventStatus.Failed));
        Assert.That(inboxEvent.TryCount, Is.EqualTo(4));
        Assert.That(inboxEvent.TryAfterAt, Is.EqualTo(DateTime.Now.AddMinutes(5)).Within(TimeSpan.FromSeconds(5)));
        AssertIsLoggedWithException(LogLevel.Error, "Test failure");
    }

    [Test]
    public async Task ProcessSingleEventAsync_HandlerFailsAfterFastRetries_ShouldMarkEventAsFailedAndLogWarning()
    {
        MockServiceScope();
        AddSimpleEntityWasCreatedHandler();
        MockHandlerFails(new InvalidOperationException("Test failure"));
        var inboxEvent = CreateInboxMessage("{}", tryCount: 5);

        await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null, CancellationToken.None);

        Assert.That(inboxEvent.Status, Is.EqualTo(EventStatus.Failed));
        Assert.That(inboxEvent.TryCount, Is.EqualTo(6));
        AssertIsLoggedWithException(LogLevel.Warning, "Test failure");
        AssertErrorIsNotLogged();
    }

    [Test]
    public async Task ProcessSingleEventAsync_HandlerThrowsNonRetryableException_ShouldDeadLetterEventAndLogErrorOnce()
    {
        CreateInboxEventsProcessor(new InboxOrOutboxStructure
        {
            MaxConcurrency = 1, TryCount = 3,
            IsNonRetryableException = exception => exception is ArgumentException
        });
        MockServiceScope();
        AddSimpleEntityWasCreatedHandler();
        MockHandlerFails(new ArgumentException("Business rule failure"));
        var inboxEvent = CreateInboxMessage("{}");

        var result = await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null,
            CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(MessageActionResultStatus.Failed));
        Assert.That(inboxEvent.Status, Is.EqualTo(EventStatus.DeadLettered));
        Assert.That(inboxEvent.TryCount, Is.EqualTo(1));
        Assert.That(inboxEvent.FailureReason, Does.StartWith("System.ArgumentException: Business rule failure"));
        await _inboxRepository.Received(1).UpdateEventAsync(inboxEvent, Arg.Any<CancellationToken>());
        AssertIsLoggedWithException(LogLevel.Error, "Business rule failure");
        _logger.DidNotReceive().Log(LogLevel.Warning, Arg.Any<EventId>(), Arg.Any<object>(), Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception, string>>()!);
    }

    [Test]
    public async Task ProcessSingleEventAsync_HandlerThrowsRetryableException_ShouldNotDeadLetterEvent()
    {
        CreateInboxEventsProcessor(new InboxOrOutboxStructure
        {
            MaxConcurrency = 1, TryCount = 3,
            IsNonRetryableException = exception => exception is ArgumentException
        });
        MockServiceScope();
        AddSimpleEntityWasCreatedHandler();
        MockHandlerFails(new TimeoutException("Temporary failure"));
        var inboxEvent = CreateInboxMessage("{}");

        await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null, CancellationToken.None);

        Assert.That(inboxEvent.Status, Is.EqualTo(EventStatus.Failed));
        AssertIsLoggedWithException(LogLevel.Warning, "Temporary failure");
    }

    [Test]
    public async Task ProcessSingleEventAsync_HandlerFailsAndMaxTryCountIsReached_ShouldDeadLetterEventAndLogError()
    {
        CreateInboxEventsProcessor(new InboxOrOutboxStructure { MaxConcurrency = 1, TryCount = 3, MaxTryCount = 10 });
        MockServiceScope();
        AddSimpleEntityWasCreatedHandler();
        MockHandlerFails(new InvalidOperationException("Test failure"));
        var inboxEvent = CreateInboxMessage("{}", tryCount: 9);

        await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null, CancellationToken.None);

        Assert.That(inboxEvent.Status, Is.EqualTo(EventStatus.DeadLettered));
        Assert.That(inboxEvent.TryCount, Is.EqualTo(10));
        AssertIsLoggedWithException(LogLevel.Error, "Test failure");
    }

    [Test]
    public async Task ProcessSingleEventAsync_HandlerFailsBeforeMaxTryCount_ShouldMarkEventAsFailed()
    {
        CreateInboxEventsProcessor(new InboxOrOutboxStructure { MaxConcurrency = 1, TryCount = 3, MaxTryCount = 10 });
        MockServiceScope();
        AddSimpleEntityWasCreatedHandler();
        MockHandlerFails(new InvalidOperationException("Test failure"));
        var inboxEvent = CreateInboxMessage("{}", tryCount: 8);

        await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null, CancellationToken.None);

        Assert.That(inboxEvent.Status, Is.EqualTo(EventStatus.Failed));
        Assert.That(inboxEvent.TryCount, Is.EqualTo(9));
    }

    [Test]
    public async Task ProcessSingleEventAsync_DeadLetteredEventIsExecutedManually_ShouldMarkEventAsProcessed()
    {
        MockServiceScope();
        AddSimpleEntityWasCreatedHandler();
        var inboxEvent = CreateInboxMessage("{}");
        inboxEvent.DeadLettered("Previous failure");
        var manualRequest = new EventActionRequest { PerformedBy = "operator" };

        var result = await _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest,
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(inboxEvent.Status, Is.EqualTo(EventStatus.Processed));
        Assert.That(inboxEvent.UpdatedBy, Is.EqualTo("operator"));
    }

    [Test]
    public async Task ProcessSingleEventAsync_HandlerFailsWhileStopping_ShouldThrowWithoutLoggingOrMarkingEventAsFailed()
    {
        MockServiceScope();
        _inboxEventsProcessor.AddHandler(typeof(SimpleEntityWasCreated), typeof(SimpleEntityWasCreatedHandler),
            EventProviderType.Unknown);
        using var stoppingTokenSource = new CancellationTokenSource();
        MockHandlerFailsWhileStopping(stoppingTokenSource);
        var inboxEvent = CreateInboxMessage("{}");
        var originalStatus = inboxEvent.Status;

        await Assert.CatchAsync<OperationCanceledException>(() =>
            _inboxEventsProcessor.ProcessSingleEventAsync(inboxEvent, manualRequest: null, stoppingTokenSource.Token));

        Assert.That(inboxEvent.Status, Is.EqualTo(originalStatus));
        Assert.That(inboxEvent.TryCount, Is.Zero);
        Assert.That(inboxEvent.FailureReason, Is.Null);
        await _inboxRepository.DidNotReceive().UpdateEventAsync(Arg.Any<InboxMessage>(), Arg.Any<CancellationToken>());
        _logger.DidNotReceive().Log(Arg.Is<LogLevel>(level => level >= LogLevel.Warning), Arg.Any<EventId>(), Arg.Any<object>(), Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception, string>>()!);
    }

    #endregion

    #region Helper methods

    private void MockServiceScope()
    {
        var scope = Substitute.For<IServiceScope>();
        var serviceScopeFactory = Substitute.For<IServiceScopeFactory>();
        _serviceProvider.GetService(typeof(IServiceScopeFactory)).Returns(serviceScopeFactory);
        serviceScopeFactory.CreateScope().Returns(scope);
        scope.ServiceProvider.Returns(_serviceProvider);
        _serviceProvider.GetService(typeof(SimpleEntityWasCreatedHandler))
            .Returns(new SimpleEntityWasCreatedHandler());
    }

    /// <summary>
    /// Simulates stopping the application while the handler is being resolved, so its scope is already disposed.
    /// </summary>
    private void MockHandlerFailsWhileStopping(CancellationTokenSource stoppingTokenSource)
    {
        _serviceProvider.GetService(typeof(SimpleEntityWasCreatedHandler)).Returns(_ =>
        {
            stoppingTokenSource.Cancel();
            throw new ObjectDisposedException(nameof(IServiceProvider));
        });
    }

    private void CreateInboxEventsProcessor(InboxOrOutboxStructure inboxSettings)
    {
        _serviceProvider.GetService(typeof(InboxAndOutboxSettings))
            .Returns(new InboxAndOutboxSettings { Inbox = inboxSettings });
        _inboxEventsProcessor = new InboxEventsProcessor(_serviceProvider);
    }

    private void AddSimpleEntityWasCreatedHandler()
    {
        _inboxEventsProcessor.AddHandler(typeof(SimpleEntityWasCreated), typeof(SimpleEntityWasCreatedHandler),
            EventProviderType.Unknown);
    }

    private void MockHandlerFails(Exception exception)
    {
        _serviceProvider.GetService(typeof(SimpleEntityWasCreatedHandler)).Returns(_ => throw exception);
    }

    private void AssertIsLoggedWithException(LogLevel logLevel, string errorMessage)
    {
        _logger.Received(1).Log(
            logLevel,
            Arg.Any<EventId>(),
            Arg.Any<object>(),
            Arg.Is<Exception>(exception => exception != null && exception.Message == errorMessage),
            Arg.Any<Func<object, Exception, string>>()!);
    }

    private void AssertErrorIsNotLogged()
    {
        _logger.DidNotReceive().Log(LogLevel.Error, Arg.Any<EventId>(), Arg.Any<object>(), Arg.Any<Exception>(),
            Arg.Any<Func<object, Exception, string>>()!);
    }

    private static InboxMessage CreateInboxMessage(string payload, int tryCount = 0)
    {
        return new InboxMessage
        {
            TryCount = tryCount,
            Id = Guid.NewGuid(),
            EventName = nameof(SimpleEntityWasCreated),
            EventPath = typeof(SimpleEntityWasCreated).Namespace,
            Provider = nameof(EventProviderType.Unknown),
            Payload = payload,
            NamingPolicyType = nameof(NamingPolicyType.PascalCase),
            TryAfterAt = DateTime.Now.AddMinutes(-1)
        };
    }

    private Dictionary<string, List<EventHandlerInformation>> GetHandlersInformation()
    {
        const string receiversFieldName = "_receivers";
        var field = _inboxEventsProcessor.GetType().GetField(receiversFieldName,
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.That(field, Is.Not.Null, "_receivers field not found via reflection");

        var receivers = (Dictionary<string, List<EventHandlerInformation>>)field!.GetValue(_inboxEventsProcessor);
        return receivers;
    }

    #endregion
}