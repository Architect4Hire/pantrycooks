namespace PantryCooks.BuildingBlocks.Problems;

/// <summary>
/// Classifies one application error code's <see cref="ProblemRetry"/> advice, on the constant that declares it.
/// </summary>
/// <remarks>
/// <para>
/// A status alone cannot say what a 409 wants: one conflict is cured by reading again, another by sending the same
/// request again, and a third by neither. So every <c>.conflict</c> code a service declares is classified where it
/// is declared:
/// </para>
/// <code>
/// [RetryAdvice(ProblemRetry.Reread)]
/// public const string Stale = "recipes.version.stale.conflict";
/// </code>
/// <para>
/// <see cref="ProblemResults.RegisterCodes"/> reads these once at startup, and the service's
/// <c>ProblemCatalogTests</c> fails on a <c>.conflict</c> code that has none and is not on its reviewed list of
/// state conflicts (<c>.claude/rules/api-contract.md</c>, "Shapes"). A controller never sets <c>retry</c>.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
public sealed class RetryAdviceAttribute : Attribute
{
    public RetryAdviceAttribute(string advice)
    {
        if (advice is not (ProblemRetry.Reread or ProblemRetry.Same or ProblemRetry.None or ProblemRetry.Later))
        {
            throw new ArgumentOutOfRangeException(nameof(advice), advice, "Not a ProblemRetry value.");
        }

        Advice = advice;
    }

    public string Advice { get; }
}
