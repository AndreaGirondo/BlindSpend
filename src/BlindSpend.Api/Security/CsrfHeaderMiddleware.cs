using Microsoft.AspNetCore.Mvc;

namespace BlindSpend.Api.Security;

// Second line of defence against CSRF, after the SameSite=Strict cookie. Every request that changes
// something must carry a custom header: a form on another site cannot add one, and a script on another
// site would need a CORS permission this API never gives.
public class CsrfHeaderMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-BlindSpend-Csrf";

    public async Task InvokeAsync(HttpContext context)
    {
        if (ChangesState(context.Request.Method) && !context.Request.Headers.ContainsKey(HeaderName))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = $"The {HeaderName} header is required.",
            });
            return;
        }

        await next(context);
    }

    private static bool ChangesState(string method) =>
        !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method);
}
