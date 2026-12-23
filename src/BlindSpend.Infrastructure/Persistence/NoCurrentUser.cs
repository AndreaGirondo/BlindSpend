using BlindSpend.Application.Common;

namespace BlindSpend.Infrastructure.Persistence;

// For "dotnet ef", which builds the model without any request.
internal sealed class NoCurrentUser : ICurrentUser
{
    public Guid? Id => null;
}
