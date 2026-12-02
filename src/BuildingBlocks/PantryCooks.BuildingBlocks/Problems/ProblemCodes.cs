using Microsoft.AspNetCore.Http;

namespace PantryCooks.BuildingBlocks.Problems;

/// <summary>
/// The codes for problems no application error code describes: the framework's own (a 401 from authentication, a
/// 404 for an unmatched route) and the edge's.
/// </summary>
/// <remarks>
/// Shared by every HTTP host, so a problem the gateway makes and one a service makes look the same to a browser.
/// Application codes are dotted (<c>area.reason</c>); these HTTP-level codes are single snake_case words, so the
/// two can never collide.
/// </remarks>
public static class ProblemCodes
{
    public const string Extension = "code";

    public const string RequestTooLarge = "request_too_large";

    public const string InternalError = "internal_error";

    public static string ForStatus(int status) => status switch
    {
        >= StatusCodes.Status500InternalServerError and not StatusCodes.Status502BadGateway
            and not StatusCodes.Status503ServiceUnavailable and not StatusCodes.Status504GatewayTimeout => InternalError,
        StatusCodes.Status502BadGateway or StatusCodes.Status504GatewayTimeout => "upstream_unavailable",
        StatusCodes.Status503ServiceUnavailable => "service_unavailable",
        StatusCodes.Status400BadRequest => "bad_request",
        StatusCodes.Status401Unauthorized => "unauthorized",
        StatusCodes.Status403Forbidden => "forbidden",
        StatusCodes.Status404NotFound => "not_found",
        StatusCodes.Status405MethodNotAllowed => "method_not_allowed",
        StatusCodes.Status409Conflict => "conflict",
        StatusCodes.Status413PayloadTooLarge => RequestTooLarge,
        StatusCodes.Status415UnsupportedMediaType => "unsupported_media_type",
        StatusCodes.Status429TooManyRequests => "rate_limited",
        _ => $"http_{status}",
    };
}
