using BlindSpend.Api.Contracts;
using BlindSpend.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BlindSpend.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(UserManager<AppUser> users, SignInManager<AppUser> signIn) : ControllerBase
{
    // Creates the account and signs in.
    [HttpPost("register")]
    [AllowAnonymous]
    [ProducesResponseType<CurrentUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CurrentUserResponse>> Register(CredentialsRequest request)
    {
        var email = request.Email.Trim();
        var user = new AppUser { UserName = email, Email = email };

        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            return BadRequest(ToProblem(result));
        }

        await signIn.SignInAsync(user, isPersistent: false);
        return Ok(new CurrentUserResponse(email));
    }

    // Same answer for an unknown email, a wrong password and a locked account: nothing to learn from it.
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<CurrentUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CurrentUserResponse>> Login(CredentialsRequest request)
    {
        var email = request.Email.Trim();
        var result = await signIn.PasswordSignInAsync(email, request.Password, isPersistent: false, lockoutOnFailure: true);

        return result.Succeeded
            ? Ok(new CurrentUserResponse(email))
            : Unauthorized(new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Wrong email or password, or too many attempts.",
            });
    }

    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return NoContent();
    }

    // The web app calls it on load to know whether a session is open.
    [HttpGet("me")]
    [ProducesResponseType<CurrentUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<CurrentUserResponse> Me() => Ok(new CurrentUserResponse(User.Identity!.Name!));

    // Identity reports a taken email twice (user name and email): keep one message per field.
    private static ValidationProblemDetails ToProblem(IdentityResult result) =>
        new(result.Errors
            .Select(e => e.Code switch
            {
                nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName) =>
                    (Field: nameof(CredentialsRequest.Email), Message: "This email already has an account."),
                _ when e.Code.StartsWith("Password", StringComparison.Ordinal) =>
                    (Field: nameof(CredentialsRequest.Password), Message: e.Description),
                _ => (Field: nameof(CredentialsRequest.Email), Message: "This email cannot be used."),
            })
            .Distinct()
            .GroupBy(e => e.Field)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray()));
}
