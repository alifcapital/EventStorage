using System.Text.Json;
using EventStorage.Configurations;
using EventStorage.Exceptions;
using Microsoft.Extensions.Configuration;

namespace EventStorage.Tests.UnitTests;

internal class InboxOrOutboxStructureTests
{
    [Test]
    public void Bind_TryAfterSecondsAndTryAfterMinutesIfTryCountExceeded_ShouldSetThem()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["TryAfterSeconds"] = "15",
                ["TryAfterMinutesIfTryCountExceeded"] = "30"
            })
            .Build();

        var settings = configuration.Get<InboxOrOutboxStructure>();

        Assert.That(settings.TryAfterSeconds, Is.EqualTo(15));
        Assert.That(settings.TryAfterMinutesIfTryCountExceeded, Is.EqualTo(30));
    }

    [Test]
    public void Bind_SecondsToWaitForFetchedEventsToBeProcessed_ShouldSetIt()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string>
            {
                ["SecondsToWaitForFetchedEventsToBeProcessed"] = "120"
            })
            .Build();

        var settings = configuration.Get<InboxOrOutboxStructure>();

        Assert.That(settings.SecondsToWaitForFetchedEventsToBeProcessed, Is.EqualTo(120));
    }

    [Test]
    public void Bind_MaxTryCount_ShouldSetIt()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string> { ["MaxTryCount"] = "50" })
            .Build();

        var settings = configuration.Get<InboxOrOutboxStructure>();

        Assert.That(settings.MaxTryCount, Is.EqualTo(50));
        Assert.That(settings.IsNonRetryableException, Is.Null);
    }

    #region CanBeRetried

    [Test]
    public void CanBeRetried_DefaultSettings_ShouldReturnTrueForAnyTryCount()
    {
        var settings = new InboxOrOutboxStructure();

        var canBeRetried = settings.CanBeRetried(new InvalidOperationException(), tryCount: 1000);

        Assert.That(canBeRetried, Is.True);
    }

    [Test]
    public void CanBeRetried_DeserializationException_ShouldReturnFalse()
    {
        var settings = new InboxOrOutboxStructure();
        var exception = new EventDeserializationException(new JsonException(), "Could not deserialize");

        var canBeRetried = settings.CanBeRetried(exception, tryCount: 1);

        Assert.That(canBeRetried, Is.False);
    }

    [Test]
    public void CanBeRetried_ExceptionIsNonRetryable_ShouldReturnFalse()
    {
        var settings = new InboxOrOutboxStructure { IsNonRetryableException = e => e is ArgumentException };

        var canBeRetried = settings.CanBeRetried(new ArgumentException(), tryCount: 1);

        Assert.That(canBeRetried, Is.False);
    }

    [Test]
    public void CanBeRetried_ExceptionIsRetryable_ShouldReturnTrue()
    {
        var settings = new InboxOrOutboxStructure { IsNonRetryableException = e => e is ArgumentException };

        var canBeRetried = settings.CanBeRetried(new TimeoutException(), tryCount: 1);

        Assert.That(canBeRetried, Is.True);
    }

    [TestCase(9, true)]
    [TestCase(10, false)]
    [TestCase(11, false)]
    public void CanBeRetried_MaxTryCountIsSet_ShouldReturnFalseWhenItIsReached(int tryCount, bool expected)
    {
        var settings = new InboxOrOutboxStructure { MaxTryCount = 10 };

        var canBeRetried = settings.CanBeRetried(new InvalidOperationException(), tryCount);

        Assert.That(canBeRetried, Is.EqualTo(expected));
    }

    #endregion

    #region SwitchesToSlowRetries

    [TestCase(5, false)]
    [TestCase(6, true)]
    [TestCase(7, false)]
    public void SwitchesToSlowRetries_TryCountIsFive_ShouldReturnTrueOnlyForTheSixthAttempt(int tryCount, bool expected)
    {
        var settings = new InboxOrOutboxStructure { TryCount = 5 };

        var switchesToSlowRetries = settings.IsSwitchingToSlowRetries(tryCount);

        Assert.That(switchesToSlowRetries, Is.EqualTo(expected));
    }

    #endregion

    #region GetProcessingTimeoutAt

    [Test]
    public void GetProcessingTimeoutAt_DefaultSettings_ShouldReturnTimeAfterSixHundredSeconds()
    {
        var settings = new InboxOrOutboxStructure();

        var result = settings.GetProcessingTimeoutAt();

        Assert.That(result, Is.EqualTo(DateTime.Now.AddSeconds(600)).Within(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public void GetProcessingTimeoutAt_SecondsAreConfigured_ShouldReturnTimeWithWholeSeconds()
    {
        var settings = new InboxOrOutboxStructure { SecondsToWaitForFetchedEventsToBeProcessed = 30 };

        var result = settings.GetProcessingTimeoutAt();

        Assert.That(result, Is.EqualTo(DateTime.Now.AddSeconds(30)).Within(TimeSpan.FromSeconds(2)));
        Assert.That(result.Ticks % TimeSpan.TicksPerSecond, Is.Zero);
    }

    #endregion
}
