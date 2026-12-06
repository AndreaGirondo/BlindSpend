using BlindSpend.Application.Persistence;
using BlindSpend.Application.Privacy;
using BlindSpend.Domain.AiExchanges;
using BlindSpend.UnitTests.TestDoubles;
using Moq;

namespace BlindSpend.UnitTests.Application.Privacy;

// Real PrivacyFilter and TransparencyLogger over a scripted model and an in-memory log.
public abstract class PrivacyFilterTestBase
{
    protected static readonly DateOnly Today = new(2026, 12, 4);

    protected FakeChatClient Chat { get; } = new();
    protected List<AiExchangeLog> Logs { get; } = [];
    protected List<string> Events { get; } = []; // "log" and "send", in the order they happened

    protected PrivacyFilterTestBase()
    {
        Chat.OnRequest = () => Events.Add("send");
    }

    protected PrivacyFilter CreateFilter()
    {
        var repository = new Mock<IAiExchangeLogRepository>();
        repository.Setup(r => r.Add(It.IsAny<AiExchangeLog>())).Callback<AiExchangeLog>(log =>
        {
            Logs.Add(log);
            Events.Add("log");
        });

        var time = new FixedTimeProvider(new DateTimeOffset(Today.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero));
        var logger = new TransparencyLogger(repository.Object, new Mock<IUnitOfWork>().Object, time);

        return new PrivacyFilter(Chat, logger, time, AppLog);
    }

    // The application log (not the transparency log): it must never contain user data.
    protected CapturingLogger<PrivacyFilter> AppLog { get; } = new();
}
