using BlindSpend.Application.Common;

namespace BlindSpend.IntegrationTests.TestDoubles;

public sealed class TestUser(Guid? id) : ICurrentUser
{
    public Guid? Id { get; } = id;
}
