using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PantryCooks.Ai.Domain.Managers.Prompts;

namespace PantryCooks.Ai.Domain.Managers.Tasks;

/// <summary>
/// Holds every declared capability to what PC-273 says a capability is: a handler, a loaded prompt template and a
/// safety class that matches it.
/// </summary>
/// <remarks>
/// <para>
/// <b>This existed only as a sentence until the safety review looked for it.</b> The decision record and the skill both
/// said startup refuses a capability whose pieces disagree, and `AiTaskBusiness` carried a comment saying a kind
/// declared with no handler "cannot happen because startup refuses it". Nothing checked, so all three were claims
/// about code that was not there, and a deployment assembled wrongly would have accepted work nothing could do.
/// </para>
/// <para>
/// Each of these is a misconfiguration whose symptom appears far from its cause: a cook waiting for an answer nothing
/// is going to produce, a template that is missing only on the path that needs it, or a model instructed more loosely
/// than the capability's own template says it should be. Checked where a deployment notices.
/// </para>
/// </remarks>
public static class AiCapabilityCheck
{
    /// <summary>Every way a declared capability disagrees with itself, or none.</summary>
    /// <param name="catalog">What this deployment says it offers.</param>
    /// <param name="handlers">What is registered to do it.</param>
    /// <param name="templates">The prompts the host loaded.</param>
    public static IReadOnlyList<string> Problems(
        AiTaskCatalog catalog, IEnumerable<IAiTaskHandler> handlers, IPromptTemplateStore templates)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(handlers);
        ArgumentNullException.ThrowIfNull(templates);

        var problems = new List<string>();
        var byKind = handlers.ToLookup(handler => handler.Kind, StringComparer.Ordinal);

        foreach (var descriptor in catalog.All)
        {
            var registered = byKind[descriptor.Kind].ToList();

            if (registered.Count == 0)
            {
                problems.Add(
                    $"The AI task kind '{descriptor.Kind}' is declared in the catalogue with no IAiTaskHandler "
                    + "registered for it. A deployment that accepts work nothing can do leaves a cook waiting for an "
                    + "answer that is never coming.");
            }
            else if (registered.Count > 1)
            {
                problems.Add(
                    $"The AI task kind '{descriptor.Kind}' has {registered.Count} handlers registered. One kind is "
                    + "one capability, and which of them ran would depend on registration order.");
            }

            PromptTemplate? template = null;

            try
            {
                template = templates.Get(descriptor.PromptTemplateId);
            }
            catch (PromptTemplateException exception)
            {
                problems.Add(
                    $"The AI task kind '{descriptor.Kind}' names the prompt template "
                    + $"'{descriptor.PromptTemplateId}', which is not loaded: {exception.Message}");
            }

            if (template is not null && template.SafetyClass != descriptor.SafetyClass)
            {
                problems.Add(
                    $"The AI task kind '{descriptor.Kind}' declares safety class {descriptor.SafetyClass} but its "
                    + $"template '{template.Identity}' declares {template.SafetyClass}. The template's class decides "
                    + "the food-domain caution the model is given, so the two disagreeing is a disagreement about how "
                    + "carefully it is instructed.");
            }
        }

        return problems;
    }
}

/// <summary>Runs <see cref="AiCapabilityCheck"/> before the host serves anything.</summary>
/// <remarks>
/// <para>
/// A hosted service rather than a registration-time check, because the handlers are resolved from the container and
/// the catalogue is populated by the host. Throwing here stops the host, which is the point.
/// </para>
/// <para>
/// The handlers are resolved inside a scope of their own. A real capability is scoped — it reaches a model through
/// the scoped completion gateway, and another service through a scoped client — so a check that took them as a
/// singleton's dependency would refuse to build the container it was meant to be checking (RP.3.4).
/// </para>
/// </remarks>
internal sealed class AiCapabilityCheckService(
    AiTaskCatalog catalog, IServiceScopeFactory scopes, IPromptTemplateStore templates) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var handlers = scope.ServiceProvider.GetServices<IAiTaskHandler>();

        var problems = AiCapabilityCheck.Problems(catalog, handlers, templates);

        return problems.Count == 0
            ? Task.CompletedTask
            : throw new InvalidOperationException(
                "This deployment declares AI capabilities that disagree with themselves:"
                + Environment.NewLine
                + string.Join(Environment.NewLine, problems.Select(problem => $"  - {problem}")));
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
