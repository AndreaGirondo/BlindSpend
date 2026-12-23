using System.Security.Claims;
using BlindSpend.Application.Common;

namespace BlindSpend.Api.Security;

// The user comes from the encrypted session cookie, never from a parameter the client could change.
public class HttpContextCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid? Id =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
