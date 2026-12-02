using System.Text.RegularExpressions;
using PantryCooks.ServiceDefaults;

namespace PantryCooks.Web;

/// <summary>
/// The signed-in app's shell document, <c>index.html</c>, served with this response's nonce on its root element.
/// </summary>
/// <remarks>
/// Angular adds a component's styles as <c>&lt;style&gt;</c> elements when the component first renders, and takes
/// their nonce from the <c>ngCspNonce</c> attribute it finds on the application's root (<c>pc-root</c>). The document
/// CSP names the same nonce (<see cref="DocumentNonce"/>), so those styles apply and an injected one does not. The
/// shell is therefore written per response rather than served as a static file, and is never cached.
/// </remarks>
internal sealed partial class SpaShell(string indexPath)
{
    /// <summary>Writes the shell for one response.</summary>
    public async Task<IResult> RenderAsync(HttpContext context)
    {
        var html = await File.ReadAllTextAsync(indexPath, context.RequestAborted).ConfigureAwait(false);
        var nonce = DocumentNonce.For(context);
        context.Response.Headers.CacheControl = "no-cache";
        return Results.Content(WithNonce(html, nonce), "text/html; charset=utf-8");
    }

    /// <summary>The shell with <paramref name="nonce"/> on its root element, replacing any it already carried.</summary>
    internal static string WithNonce(string html, string nonce)
    {
        if (!DocumentNonce.IsWellFormed(nonce))
        {
            throw new ArgumentException("A document nonce is 16 bytes of base64.", nameof(nonce));
        }

        var withoutOld = ExistingNonce().Replace(html, string.Empty);
        return RootElement().Replace(withoutOld, $"<pc-root ngCspNonce=\"{nonce}\"", 1);
    }

    [GeneratedRegex(@"\s+ngCspNonce=""[^""]*""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExistingNonce();

    [GeneratedRegex(@"<pc-root(?=[\s>/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RootElement();
}
