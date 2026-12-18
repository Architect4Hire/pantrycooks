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

/// <summary>
/// What writing the test kitchen's verdict did to the recipe's row (ED-01, RP.4.2), decided inside the write's own
/// transaction so that what is audited and republished is what actually changed.
/// </summary>
public enum TestKitchenWrite
{
    /// <summary>Nothing was written: no such recipe, or a verdict no newer than the one in effect.</summary>
    Ignored,

    /// <summary>The revision moved and nothing a reader sees did: a withdrawal of a mark that was never on.</summary>
    Unchanged,

    /// <summary>The recipe now carries the mark.</summary>
    Marked,

    /// <summary>The mark has come off.</summary>
    Cleared,

    /// <summary>It carried the mark before and after, and the kitchen's words changed.</summary>
    Rewritten,
}

/// <summary>What applying the test kitchen's verdict did, so the consumer can say so without the message's words.</summary>
public enum TestKitchenApplication
{
    /// <summary>The recipe now carries the mark.</summary>
    Marked,

    /// <summary>The mark has come off.</summary>
    Cleared,

    /// <summary>
    /// The notes changed and the mark did not: the kitchen rewrote what it found about a recipe it has already
    /// tested.
    /// </summary>
    Rewritten,

    /// <summary>
    /// The verdict was written and nothing a reader sees changed: a withdrawal of a mark that was never on, or the
    /// same words again. The revision moved, so an older verdict delivered later is still ignored.
    /// </summary>
    Unchanged,

    /// <summary>
    /// Nothing was written: no such recipe, not one the kitchen tests, or a verdict no newer than the one in
    /// effect — a duplicate delivery, or one a later verdict has overtaken.
    /// </summary>
    NothingToDo,

    /// <summary>A producer defect no retry cures: the message names no recipe, or no verdict.</summary>
    Unusable,
}
