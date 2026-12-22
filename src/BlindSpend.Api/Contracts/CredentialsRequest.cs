using System.ComponentModel.DataAnnotations;

namespace BlindSpend.Api.Contracts;

// Body of POST /api/auth/register and /api/auth/login. ToString is overridden because a record
// prints all its properties by default: the password must never end up in a log.
public record CredentialsRequest(
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(128)] string Password)
{
    public override string ToString() => nameof(CredentialsRequest);
}
