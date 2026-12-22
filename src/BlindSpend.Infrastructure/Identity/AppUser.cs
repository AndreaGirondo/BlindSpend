using Microsoft.AspNetCore.Identity;

namespace BlindSpend.Infrastructure.Identity;

// A person who can sign in. Lives in Infrastructure: the domain knows nothing about passwords.
// Identity stores a salted hash (PBKDF2), never the password itself.
public class AppUser : IdentityUser<Guid>
{
    public AppUser()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.NewGuid().ToString();
    }
}
