namespace PantryCooks.Recipes.Domain.Managers.Recipes;

/// <summary>
/// What applying one moderator's decision to a recipe did (RP.3.2, AD-02). The consumer says which, and nothing else
/// about it: never the recipe's title, and never the moderator's words, which are Community's.
/// </summary>
public enum ModerationApplication
{
    /// <summary>The recipe is now public, and its publication has been staged for every consumer.</summary>
    Published,

    /// <summary>The recipe has left the public, or stays out of it.</summary>
    Hidden,

    /// <summary>The recipe went back to its author to change.</summary>
    Returned,

    /// <summary>
    /// Nothing was written: no such recipe, or it has moved on since it was judged, or it is in a state this
    /// decision does not apply to. Not a producer's fault, and not something a retry would cure.
    /// </summary>
    NothingToDo,

    /// <summary>
    /// The message cannot be applied at all: it names no recipe, no version, or no decision this service knows. A
    /// producer defect, which the consumer dead-letters.
    /// </summary>
    Unusable,
}
