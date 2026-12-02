using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.BuildingBlocks.Results;

namespace PantryCooks.BuildingBlocks.Problems;

/// <summary>
/// Maps application errors to RFC 9457 <c>ProblemDetails</c> with a stable <c>code</c>, the request's
/// <c>traceId</c> and <c>retry</c> advice (<c>.claude/rules/api-contract.md</c>, "Shapes"). The one place a
/// service's HTTP status and retry advice are decided; a controller never sets either.
/// </summary>
public static class ProblemResults
{
    public const string MalformedRequestCode = "request.malformed";

    /// <summary>What is said about a field the binder could not read, in place of the framework's own words.</summary>
    public const string UnreadableFieldMessage = "This value could not be read. Check it and try again.";

    /// <summary>
    /// A write lost an optimistic-concurrency check that no business layer caught. Answered by the exception
    /// handler (<c>BuildingBlocks.Persistence</c>), never by a facade: a safety net for a path that should have
    /// refused with its own code.
    /// </summary>
    public const string ConcurrencyConflictCode = "concurrency.stale.conflict";

    /// <summary>The key was already used for a different request. Well formed, but not acceptable: 422.</summary>
    public const string IdempotencyKeyReusedCode = "idempotency.key_reused";

    /// <summary>
    /// The extension a 429 or 503 reads its <c>Retry-After</c> from: an instant, as a <see cref="DateTimeOffset"/>.
    /// </summary>
    public const string RetryAtExtension = "resetsAt";

    /// <summary>
    /// Each code's classified advice, read from <see cref="RetryAdviceAttribute"/> by <see cref="RegisterCodes"/>.
    /// Process-wide, because <see cref="RetryFor"/> is called where there is no service provider (a problem the
    /// framework writes); it only ever grows, and a code is classified the same way wherever it is read.
    /// </summary>
    private static readonly ConcurrentDictionary<string, string> ClassifiedCodes = new(StringComparer.Ordinal)
    {
        [ConcurrencyConflictCode] = ProblemRetry.Reread,
    };

    /// <summary>
    /// Reads every <see cref="RetryAdviceAttribute"/> on a public constant in <paramref name="assemblies"/>. A
    /// service calls it once, at startup, with its Domain assembly.
    /// </summary>
    public static void RegisterCodes(params Assembly[] assemblies)
    {
        foreach (var (code, advice) in assemblies.SelectMany(ClassifiedCodesIn))
        {
            var stored = ClassifiedCodes.GetOrAdd(code, advice);
            if (!string.Equals(stored, advice, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The error code '{code}' is classified twice, as '{stored}' and as '{advice}'.");
            }
        }
    }

    /// <summary>Every classified code declared in one assembly. Used by a service's <c>ProblemCatalogTests</c>.</summary>
    public static IEnumerable<(string Code, string Advice)> ClassifiedCodesIn(Assembly assembly) =>
        from field in ErrorCodeFieldsIn(assembly)
        let advice = field.GetCustomAttribute<RetryAdviceAttribute>()
        where advice is not null
        select ((string)field.GetRawConstantValue()!, advice.Advice);

    /// <summary>Every public string constant whose declaring type's name ends in <c>ErrorCodes</c>.</summary>
    public static IEnumerable<FieldInfo> ErrorCodeFieldsIn(Assembly assembly) =>
        from type in assembly.GetTypes()
        where type.Name.EndsWith("ErrorCodes", StringComparison.Ordinal)
        from field in type.GetFields(BindingFlags.Public | BindingFlags.Static)
        where field.IsLiteral && field.FieldType == typeof(string)
        select field;

    /// <summary>
    /// HTTP status for an application error code. Codes follow <c>area.reason</c>; the suffix selects the status
    /// so a new code maps consistently: <c>.not_found</c> 404 (also used to hide existence), <c>.forbidden</c>
    /// 403, <c>.conflict</c> 409, <c>.gone</c> 410, <c>.unprocessable</c> 422, <c>.payload_too_large</c> 413,
    /// <c>.unavailable</c> 503, <c>.exhausted</c> 429, <c>.suspended</c> 403. Anything else is a 400.
    /// </summary>
    public static int StatusFor(string code) => code switch
    {
        IdempotencyKeyReusedCode => StatusCodes.Status422UnprocessableEntity,
        _ when code.EndsWith(".not_found", StringComparison.Ordinal) => StatusCodes.Status404NotFound,
        _ when code.EndsWith(".forbidden", StringComparison.Ordinal) => StatusCodes.Status403Forbidden,
        _ when code.EndsWith(".conflict", StringComparison.Ordinal) => StatusCodes.Status409Conflict,
        _ when code.EndsWith(".gone", StringComparison.Ordinal) => StatusCodes.Status410Gone,
        _ when code.EndsWith(".unprocessable", StringComparison.Ordinal) => StatusCodes.Status422UnprocessableEntity,
        _ when code.EndsWith(".payload_too_large", StringComparison.Ordinal) => StatusCodes.Status413PayloadTooLarge,

        // A dependency this request needs is not answering. Nothing was written; the same request may succeed.
        _ when code.EndsWith(".unavailable", StringComparison.Ordinal) => StatusCodes.Status503ServiceUnavailable,

        // A spent allowance (`limits.*.exhausted`, .claude/rules/backend.md, "Limits"): temporary and carrying the
        // instant it resolves at, so 429 rather than 403.
        _ when code.EndsWith(".exhausted", StringComparison.Ordinal) => StatusCodes.Status429TooManyRequests,

        // Switched off administratively: not temporary, so deliberately not a 429.
        _ when code.EndsWith(".suspended", StringComparison.Ordinal) => StatusCodes.Status403Forbidden,
        _ => StatusCodes.Status400BadRequest,
    };

    /// <summary>The advice for a problem: the code's own classification first, then what its status implies.</summary>
    public static string RetryFor(string code, int status) =>
        ClassifiedCodes.TryGetValue(code, out var advice) ? advice : ProblemRetry.ForStatus(status);

    /// <summary>
    /// Registers <c>ProblemDetails</c> for a service: every problem the framework writes (an exception, a status
    /// code page, a 401) carries a code and retry advice and never exception text.
    /// </summary>
    public static IServiceCollection AddServiceProblems(this IServiceCollection services) =>
        services.AddProblemDetails(options => options.CustomizeProblemDetails = Customize);

    /// <summary>
    /// Completes a problem the framework wrote. Problems built by <see cref="ProblemFor(ControllerBase, OperationError)"/>
    /// already carry both extensions and keep them.
    /// </summary>
    public static void Customize(ProblemDetailsContext context)
    {
        var status = context.ProblemDetails.Status ?? context.HttpContext.Response.StatusCode;

        context.ProblemDetails.Extensions.TryAdd(ProblemCodes.Extension, ProblemCodes.ForStatus(status));
        var code = context.ProblemDetails.Extensions[ProblemCodes.Extension] as string ?? ProblemCodes.ForStatus(status);
        context.ProblemDetails.Extensions.TryAdd(ProblemRetry.Extension, RetryFor(code, status));

        // A problem body never carries exception text, a provider body, a connection string, a storage path or
        // SQL (.claude/rules/api-contract.md, "Shapes").
        context.ProblemDetails.Detail = null;
        context.ProblemDetails.Extensions.Remove("exception");
    }

    public static ObjectResult ProblemFor(this ControllerBase controller, OperationError error) =>
        ProblemFor(controller.HttpContext, controller.ProblemDetailsFactory, error);

    /// <summary>The same problem for a caller that has no controller (a filter refusing before the body is read).</summary>
    public static ObjectResult ProblemFor(HttpContext httpContext, OperationError error) =>
        ProblemFor(httpContext, httpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>(), error);

    private static ObjectResult ProblemFor(HttpContext httpContext, ProblemDetailsFactory factory, OperationError error)
    {
        var modelState = new ModelStateDictionary();
        foreach (var (field, messages) in error.FieldErrors)
        {
            foreach (var message in messages)
            {
                modelState.AddModelError(field, message);
            }
        }

        var status = StatusFor(error.Code);
        var problem = factory.CreateValidationProblemDetails(httpContext, modelState, status, title: error.Message);
        problem.Extensions[ProblemCodes.Extension] = error.Code;
        problem.Extensions[ProblemRetry.Extension] = RetryFor(error.Code, status);

        foreach (var (name, value) in error.Extensions ?? new Dictionary<string, object?>())
        {
            // `code`, `retry` and `traceId` are this layer's to set. An application error that could overwrite one
            // could lie about which refusal this is, how to recover from it, or which request it belongs to.
            if (name is not (ProblemCodes.Extension or ProblemRetry.Extension or "traceId"))
            {
                problem.Extensions[name] = value;
            }
        }

        SetRetryAfter(httpContext.Response, status, error);

        return new ObjectResult(problem)
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" },
        };
    }

    /// <summary>
    /// Used for requests that fail before reaching a facade, such as unreadable JSON.
    /// </summary>
    /// <remarks>
    /// The fields the binder could not read are named; <strong>what it said about them is not</strong>. The
    /// framework's own message for a JSON type error carries the fully-qualified name of the ViewModel it was
    /// binding and the byte offset it stopped at — exception text and internal structure, which a problem body
    /// never carries (<c>.claude/rules/api-contract.md</c>, "Shapes"). Each message is replaced by one fixed
    /// sentence, so a client still learns which field to look at and nothing about the server.
    /// </remarks>
    public static IActionResult MalformedRequest(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The keys the binder reported, each with one fixed sentence in place of what it said.
        var named = new ModelStateDictionary();
        foreach (var field in context.ModelState.Keys)
        {
            named.AddModelError(field, UnreadableFieldMessage);
        }

        var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problem = factory.CreateValidationProblemDetails(
            context.HttpContext, named, StatusCodes.Status400BadRequest, title: "The request body could not be read.");
        problem.Extensions[ProblemCodes.Extension] = MalformedRequestCode;
        problem.Extensions[ProblemRetry.Extension] = ProblemRetry.None;

        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status400BadRequest,
            ContentTypes = { "application/problem+json" },
        };
    }

    /// <summary>
    /// Writes <c>Retry-After</c>, as an HTTP-date, on a 429 or 503 that named the instant it resolves at — here
    /// rather than in each controller, so no route can tell a client to back off without saying until when.
    /// </summary>
    private static void SetRetryAfter(HttpResponse response, int status, OperationError error)
    {
        if (status is not (StatusCodes.Status429TooManyRequests or StatusCodes.Status503ServiceUnavailable)
            || error.Extensions?.TryGetValue(RetryAtExtension, out var value) is not true
            || value is not DateTimeOffset retryAt)
        {
            return;
        }

        response.Headers.RetryAfter = retryAt.ToUniversalTime().ToString("R", CultureInfo.InvariantCulture);
    }
}
