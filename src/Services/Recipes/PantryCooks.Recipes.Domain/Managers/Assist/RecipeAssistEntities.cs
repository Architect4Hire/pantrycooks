using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PantryCooks.BuildingBlocks.Persistence;
using PantryCooks.Recipes.Domain.Managers.Recipes;

namespace PantryCooks.Recipes.Domain.Managers.Assist;

/// <summary>
/// One piece of AI help a member asked for about one of their own drafts (AI-04, RP.3.6): which kind, where it
/// stands, what produced it, and nothing a cook will read without a generated label over it.
/// </summary>
/// <remarks>
/// <para>
/// <b>It is beside the recipe and never part of it.</b> A tag reaches a recipe's taxonomy, and a reading reaches a
/// line's parse, only through the author's own save — through <c>RecipeContentBusiness</c>, the same rules an
/// editor's save goes through (PC-304). Nothing in these four tables is read by any code that draws a public page,
/// and nothing in them is read by the diet and allergen tags (RP.1.9), which are computed from what the recipe's
/// lines actually say.
/// </para>
/// <para>
/// <b>Not <c>IAccountOwned</c>, and that is deliberate.</b> It hangs off <see cref="Recipe"/> and carries no account
/// key, exactly as <c>RecipeTagOverride</c> does: whose it is, is whose the recipe is, and the author's own routes
/// already resolve a submission inside its author before they read anything else. It has to be writable by a
/// consumer too — the answer arrives on <c>Ai.RecipeTagsProposed</c> and its siblings, handled as the service with no
/// caller's account, which an owned row's write guard would refuse (PC-45). The erasure needs nothing of its own
/// either: a community recipe that was never published goes with its account outright and takes these with it
/// (PC-308), and one that was once public keeps its page and these rows, which name nobody.
/// </para>
/// <para>
/// <see cref="State"/> is a state rather than a nullable answer, for <c>ModerationScoreStates</c>' reason: "nobody
/// asked" and "a model read it and proposed nothing" are opposite facts, and an absence must never read as an
/// answer.
/// </para>
/// </remarks>
public sealed class RecipeAssistProposal
{
    /// <summary>The draft this is about. Half the key: one proposal per recipe per kind, ever.</summary>
    public Guid RecipeId { get; set; }

    /// <summary>One of <c>RecipeAssistKinds</c>. The other half of the key.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>One of <c>RecipeAssistStates</c>.</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>
    /// The AI task Recipes asked for, which is how an answer is matched to the ask.
    /// </summary>
    /// <remarks>
    /// Chosen by Recipes, because the asking service chooses a task's id so that a redelivery and a retry name the
    /// same task (<c>Ai.RunAiTask</c>). An answer naming a task this row does not expect is ignored: the recipe has
    /// been read again since, and an older reading must not overwrite a newer one.
    /// </remarks>
    public Guid? TaskId { get; set; }

    /// <summary>When the help was asked for, or null when none was.</summary>
    public DateTimeOffset? RequestedAt { get; set; }

    /// <summary>
    /// The recipe's version when the help was asked for, so a page can say a proposal was made of an older reading.
    /// </summary>
    /// <remarks>
    /// A proposal is not withdrawn when the draft changes — the author may still want the tags they were offered —
    /// but it is said to be of the reading it was made from, because a cook who has rewritten every line since
    /// should know that before accepting anything.
    /// </remarks>
    public int? RecipeVersionRead { get; set; }

    /// <summary>What answered, for the provenance line under the generated label.</summary>
    public string? ModelName { get; set; }

    /// <summary>The template it answered from.</summary>
    public string? PromptTemplateId { get; set; }

    /// <summary>That template's version.</summary>
    public string? PromptTemplateVersion { get; set; }

    /// <summary>When the answer was accepted by the AI service, or null.</summary>
    public DateTimeOffset? AnsweredAt { get; set; }

    /// <summary>When its author accepted or dismissed it, or null.</summary>
    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>
    /// The stable code saying why there is no answer: the AI service's <c>ai.*</c> when it could not do the work, or
    /// one of Recipes' own when there was nothing worth asking about.
    /// </summary>
    public string? FailureReason { get; set; }

    /// <summary>Moved by every write.</summary>
    public int Version { get; set; }

    /// <summary>The taxonomy terms proposed, where this is the tags proposal.</summary>
    public ICollection<RecipeAssistTagProposal> Tags { get; } = [];

    /// <summary>The line readings proposed, where this is the line-parse proposal.</summary>
    public ICollection<RecipeAssistLineProposal> Lines { get; } = [];

    /// <summary>The per-line estimates, where this is the nutrition proposal.</summary>
    public ICollection<RecipeAssistNutritionLine> Nutrition { get; } = [];
}

/// <summary>One taxonomy term a model proposed for a draft (AI-04, RP.3.6).</summary>
/// <remarks>
/// Catalog's term id, resolved from the key the model answered with against Recipes' own projection when the answer
/// arrived. A key the projection does not offer — one Catalog has retired, or one this copy has not heard of — is
/// not stored, because it could not be accepted either (PC-131).
/// </remarks>
public sealed class RecipeAssistTagProposal
{
    public Guid RecipeId { get; set; }

    /// <summary>The proposal's kind, so the row belongs to one proposal and not merely to one recipe.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Catalog's term id, from Recipes' projection.</summary>
    public Guid TermId { get; set; }

    /// <summary>Its place among the facet's proposals, from 1: the model's own order.</summary>
    public int Position { get; set; }
}

/// <summary>Which canonical ingredient a model says one unread line names (AI-04, RP.3.6).</summary>
/// <remarks>
/// A proposal and not a parse. The line's own parse is untouched until its author accepts this, at which point the
/// line is <c>confirmed</c> — a person's reading, which is what <c>confirmed</c> has always meant (PC-145).
/// </remarks>
public sealed class RecipeAssistLineProposal
{
    public Guid RecipeId { get; set; }

    public string Kind { get; set; } = string.Empty;

    /// <summary>The ingredient line this is a reading of.</summary>
    public Guid IngredientLineId { get; set; }

    /// <summary>Catalog's ingredient the model chose, which was one of the candidates offered for this line.</summary>
    public Guid IngredientId { get; set; }

    /// <summary>That ingredient's key, kept so a page can name it without a second lookup.</summary>
    public string IngredientKey { get; set; } = string.Empty;

    /// <summary>
    /// The fingerprint of the line's text as the model was shown it
    /// (<c>RecipeAssistFingerprint</c>), so the reading is held to the words it was made of.
    /// </summary>
    /// <remarks>
    /// Without it, a reading of "2 cups flour or oat flour" could be accepted onto a line its author had since
    /// rewritten to "1 cup almond milk or oat milk" — still <c>needs-review</c>, so every other guard passes — and
    /// flour would be confirmed onto the almond-milk line, from which RP.1.9 would answer that the recipe contains
    /// no nuts. The same guard <c>RecipeTagOverride.LinesFingerprint</c> is, and for the same reason.
    /// </remarks>
    public string TextFingerprint { get; set; } = string.Empty;
}

/// <summary>
/// What one ingredient line is estimated to contribute (AI-04, RP.3.6), or that it could not be read.
/// </summary>
/// <remarks>
/// Rows rather than a total, because the total is Recipes' arithmetic: the known lines are summed and divided by the
/// serving count the author entered, on every read, and stored nowhere — the same rule the recipe's total time
/// follows (PC-122). An estimate that was stored as a total could be read after a line changed and still look
/// current.
/// </remarks>
public sealed class RecipeAssistNutritionLine
{
    public Guid RecipeId { get; set; }

    public string Kind { get; set; } = string.Empty;

    /// <summary>The ingredient line this estimates.</summary>
    public Guid IngredientLineId { get; set; }

    /// <summary>
    /// Whether the model could read the line. False means every figure below is zero and nothing is known, which is
    /// a different fact from a line that genuinely contributes nothing.
    /// </summary>
    public bool Known { get; set; }

    public int Kcal { get; set; }

    public int ProteinGrams { get; set; }

    public int FatGrams { get; set; }

    public int CarbohydrateGrams { get; set; }
}

/// <summary>The lengths a proposal's columns are bounded by.</summary>
public static class RecipeAssistLengths
{
    /// <summary>A kind, a state or a failure code.</summary>
    /// <remarks>
    /// Wide enough for a code nobody has written yet. RP.3.3 shipped a 564-character refusal into an
    /// <c>nvarchar(400)</c> and the SQLite tests could not see it (PC-285): on SQL Server every refusal would have
    /// failed at <c>SaveChanges</c> and rolled back the run it was protecting. The codes stored here are the AI
    /// service's own <c>ai.*</c> constants and Recipes' own, the longest of them under forty characters, and
    /// <see cref="Bounded"/> is the floor under that rather than the mechanism.
    /// </remarks>
    public const int Code = 120;

    /// <summary>
    /// A code cut to the column, so a failure can always be recorded as a failure.
    /// </summary>
    /// <remarks>
    /// A truncated code reads as one the page has not been taught, which prints a plain sentence — a worse answer
    /// than the exact one and a far better one than losing the fact that the work failed at all.
    /// </remarks>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(code))]
    public static string? Bounded(string? code) =>
        code is null || code.Length <= Code ? code : code[..Code];

    /// <summary>A model's name as a provider reports it, and a prompt template's id.</summary>
    public const int ModelName = 120;

    /// <summary>An ingredient's key, as Catalog bounds it.</summary>
    public const int IngredientKey = 60;

    /// <summary><c>sha256:</c> and 64 hexadecimal characters, as <c>RecipeTagOverride</c> bounds its own.</summary>
    public const int Fingerprint = 80;
}

internal sealed class RecipeAssistProposalConfiguration : IEntityTypeConfiguration<RecipeAssistProposal>
{
    public void Configure(EntityTypeBuilder<RecipeAssistProposal> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeAiProposals");

        // The recipe and the kind are the key: one reading of each sort per recipe, which the database guarantees
        // rather than the code above it. Asking again replaces the row.
        builder.HasKey(proposal => new { proposal.RecipeId, proposal.Kind });
        builder.Property(proposal => proposal.Kind).HasMaxLength(RecipeAssistLengths.Code);
        builder.Property(proposal => proposal.State).IsRequired().HasMaxLength(RecipeAssistLengths.Code);
        builder.Property(proposal => proposal.FailureReason).HasMaxLength(RecipeAssistLengths.Code);
        builder.Property(proposal => proposal.ModelName).HasMaxLength(RecipeAssistLengths.ModelName);
        builder.Property(proposal => proposal.PromptTemplateId).HasMaxLength(RecipeAssistLengths.ModelName);
        builder.Property(proposal => proposal.PromptTemplateVersion).HasMaxLength(RecipeAssistLengths.Code);
        builder.Property(proposal => proposal.Version).IsConcurrencyToken();

        // An answer arrives naming the task it was asked for, and is matched by it.
        builder.HasIndex(proposal => proposal.TaskId).HasDatabaseName("IX_RecipeAiProposals_Task");

        // It is the recipe's, so it goes when the recipe goes — which is what takes an erased account's unpublished
        // draft's proposals with it (PC-308).
        builder.HasOne<Recipe>().WithMany()
            .HasForeignKey(proposal => proposal.RecipeId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(proposal => proposal.Tags).WithOne()
            .HasForeignKey(tag => new { tag.RecipeId, tag.Kind })
            .OnDelete(DeleteBehavior.Cascade);

        // ClientCascade on both of these, not Cascade. Each row also has a cascading foreign key to the ingredient
        // line it is about — the database's own guarantee that a reading can never outlive its line, which is the rule
        // a step's reference follows (PC-118) — and that path already reaches Recipes through the line. A second
        // cascading path to the same table is the one SQL Server refuses. EF still removes the rows, because the save
        // that replaces a proposal has them tracked, and a deleted recipe takes them through the line's own path.
        builder.HasMany(proposal => proposal.Lines).WithOne()
            .HasForeignKey(line => new { line.RecipeId, line.Kind })
            .OnDelete(DeleteBehavior.ClientCascade);

        builder.HasMany(proposal => proposal.Nutrition).WithOne()
            .HasForeignKey(line => new { line.RecipeId, line.Kind })
            .OnDelete(DeleteBehavior.ClientCascade);
    }
}

internal sealed class RecipeAssistTagProposalConfiguration : IEntityTypeConfiguration<RecipeAssistTagProposal>
{
    public void Configure(EntityTypeBuilder<RecipeAssistTagProposal> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeAiTagProposals");

        // One term once per proposal: a model that named the same term twice cannot write it twice.
        builder.HasKey(tag => new { tag.RecipeId, tag.Kind, tag.TermId });
        builder.Property(tag => tag.Kind).HasMaxLength(RecipeAssistLengths.Code);
    }
}

internal sealed class RecipeAssistLineProposalConfiguration : IEntityTypeConfiguration<RecipeAssistLineProposal>
{
    public void Configure(EntityTypeBuilder<RecipeAssistLineProposal> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeAiLineProposals");
        builder.HasKey(line => new { line.RecipeId, line.Kind, line.IngredientLineId });
        builder.Property(line => line.Kind).HasMaxLength(RecipeAssistLengths.Code);
        builder.Property(line => line.IngredientKey).IsRequired().HasMaxLength(RecipeAssistLengths.IngredientKey);
        builder.Property(line => line.TextFingerprint).IsRequired().HasMaxLength(RecipeAssistLengths.Fingerprint);

        // A reading can never outlive the line it is a reading of, whatever code does or forgets — the rule a step's
        // reference to a line follows, and for the same reason (PC-118).
        builder.HasOne<RecipeIngredientLine>().WithMany()
            .HasForeignKey(line => line.IngredientLineId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RecipeAssistNutritionLineConfiguration : IEntityTypeConfiguration<RecipeAssistNutritionLine>
{
    public void Configure(EntityTypeBuilder<RecipeAssistNutritionLine> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeAiNutritionLines");
        builder.HasKey(line => new { line.RecipeId, line.Kind, line.IngredientLineId });
        builder.Property(line => line.Kind).HasMaxLength(RecipeAssistLengths.Code);

        builder.HasOne<RecipeIngredientLine>().WithMany()
            .HasForeignKey(line => line.IngredientLineId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// One time an account asked for one of its drafts to be read over (AI-04, RP.3.6): which recipe, which kind, and
/// when. Append-only.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is what the per-account limit is counted from</b>, and it is a table for the reason
/// <c>RecipeSubmissions</c> is one (PC-307): a proposal row is <em>replaced</em> when the same help is asked for
/// again, so counting proposals would count a loop on one recipe as a single ask. A count has to be of the asks
/// themselves, and from rows rather than a counter a restart forgets.
/// </para>
/// <para>
/// Account-owned (<c>.claude/rules/tenancy.md</c>, "Data zones"), so it is <see cref="IAccountOwned"/> with a global
/// query filter on the caller's account: the fourth filtered table in the <c>recipes</c> schema. Only the author's
/// own request writes it — an answer arriving from the AI service writes the proposal, never this — so there is no
/// path that needs to write it without a caller.
/// </para>
/// </remarks>
public sealed class RecipeAssistRequest : IAccountOwned
{
    public Guid Id { get; set; }

    /// <summary>The draft the help was asked about.</summary>
    public Guid RecipeId { get; set; }

    /// <summary>One of <c>RecipeAssistKinds</c>.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Who asked: the session's account, never a request field (PC-134).</summary>
    public Guid AccountId { get; set; }

    public DateTimeOffset RequestedAt { get; set; }
}

internal sealed class RecipeAssistRequestConfiguration : IEntityTypeConfiguration<RecipeAssistRequest>
{
    public void Configure(EntityTypeBuilder<RecipeAssistRequest> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("RecipeAiRequests");
        builder.HasKey(request => request.Id);
        builder.Property(request => request.Kind).IsRequired().HasMaxLength(RecipeAssistLengths.Code);

        // The limit's own query: this account's asks since an instant.
        builder.HasIndex(request => new { request.AccountId, request.RequestedAt });
    }
}
