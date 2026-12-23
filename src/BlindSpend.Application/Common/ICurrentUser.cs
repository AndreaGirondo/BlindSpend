namespace BlindSpend.Application.Common;

// Whose data the current request works on.
public interface ICurrentUser
{
    // Null when nobody is signed in: queries then return nothing, and saving owned data fails.
    Guid? Id { get; }
}
