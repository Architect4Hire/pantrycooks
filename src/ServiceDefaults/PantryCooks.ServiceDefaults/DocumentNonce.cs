using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace PantryCooks.ServiceDefaults;

/// <summary>
/// The per-response nonce a PantryCooks document's inline styles and scripts carry, so the document CSP can refuse
/// every other inline style and script without <c>'unsafe-inline'</c>.
/// </summary>
/// <remarks>
/// <para>
/// Angular writes component styles into the page as <c>&lt;style&gt;</c> elements, and a server-rendered page also
/// carries the event-replay script inline. Each must be named by a nonce the policy names too, and the two must be
/// the same value in the same response. The gateway owns the policy, so the gateway makes the nonce: it replaces
/// whatever a caller sent in <see cref="HeaderName"/> with a fresh one, forwards it to the host that renders the
/// document, and states the same value in the response's <c>Content-Security-Policy</c>. The SSR host hands it to
/// Angular (<c>CSP_NONCE</c>), and the web host writes it onto the shell's root element (<c>ngCspNonce</c>), where
/// Angular reads it for every style it adds later.
/// </para>
/// <para>
/// A host behind the gateway trusts the header only when it is well formed — 16 random bytes in base64 — and makes
/// its own otherwise, so a host reached directly in development still serves a consistent document. A nonce is not
/// a secret from the reader of the page; it is unpredictable per response, which is what stops an injected tag from
/// carrying the right one. A response that carries one is therefore never shared between visitors at an edge cache
/// (<c>.claude/rules/gateway.md</c>, "Edge policy").
/// </para>
/// </remarks>
public static partial class DocumentNonce
{
    /// <summary>The request header the gateway sends the document hosts their response's nonce in.</summary>
    public const string HeaderName = "X-PantryCooks-Csp-Nonce";

    private const string ItemKey = "PantryCooks.DocumentNonce";

    /// <summary>A fresh nonce: 16 bytes from the system's cryptographic generator, in base64.</summary>
    public static string Generate() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));

    /// <summary>Whether a value is a nonce this application would have made: 16 bytes of base64 and nothing else.</summary>
    public static bool IsWellFormed(string? value) => value is not null && WellFormed().IsMatch(value);

    /// <summary>
    /// The nonce of this response: the one the pipeline chose for it, or — for a response that started without one
    /// — a fresh one, remembered for the rest of the request.
    /// </summary>
    public static string For(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Items[ItemKey] is string nonce)
        {
            return nonce;
        }

        nonce = Generate();
        context.Items[ItemKey] = nonce;
        return nonce;
    }

    /// <summary>
    /// The edge: every request gets a fresh nonce, which replaces anything the caller sent in <see cref="HeaderName"/>
    /// and is forwarded to the host that renders the document.
    /// </summary>
    public static WebApplication UseDocumentNonceAtEdge(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.Use((context, next) =>
        {
            var nonce = Generate();
            context.Items[ItemKey] = nonce;
            context.Request.Headers[HeaderName] = nonce;
            return next(context);
        });
        return app;
    }

    /// <summary>
    /// A document host behind the edge: the gateway's nonce when it sent a well-formed one, its own otherwise.
    /// </summary>
    public static WebApplication UseDocumentNonceBehindEdge(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.Use((context, next) =>
        {
            var sent = context.Request.Headers[HeaderName].ToString();
            context.Items[ItemKey] = IsWellFormed(sent) ? sent : Generate();
            return next(context);
        });
        return app;
    }

    [GeneratedRegex("^[A-Za-z0-9+/]{22}==$", RegexOptions.CultureInvariant)]
    private static partial Regex WellFormed();
}
