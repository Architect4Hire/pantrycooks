using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PantryCooks.BuildingBlocks.Analytics;

/// <summary>
/// The fields of one recorded event, written through the only five ways a field can be set: an id, a count, a
/// duration, a flag, a declared choice or a configured token. Each is checked against the catalogue as it is
/// written — an undeclared field, the wrong kind, a value out of range, a choice the field does not declare or a
/// token that is not one is an <see cref="AnalyticsContractException"/> and nothing is recorded.
/// </summary>
/// <remarks>
/// There is no method that takes free text, so no call site can carry a search term, a review body or a name,
/// however it is spelled.
/// </remarks>
public sealed class AnalyticsFieldSet
{
    private readonly AnalyticsEventDefinition definition;
    private readonly Dictionary<string, JsonNode?> values = new(StringComparer.Ordinal);

    internal AnalyticsFieldSet(AnalyticsEventDefinition definition) => this.definition = definition;

    /// <summary>An opaque server identifier: a recipe, a grocery partner's integration record.</summary>
    public AnalyticsFieldSet Id(string key, Guid value)
    {
        Set(key, AnalyticsFieldKind.Id, _ => JsonValue.Create(value.ToString("D", CultureInfo.InvariantCulture)));
        return this;
    }

    /// <summary>A whole non-negative number: how many results, lines, steps or servings.</summary>
    public AnalyticsFieldSet Count(string key, int value)
    {
        Set(key, AnalyticsFieldKind.Count, field => value < 0 || value > field.Max
            ? throw Refused(key, $"a count of {value} is outside 0..{field.Max}")
            : JsonValue.Create(value));
        return this;
    }

    /// <summary>How long something took, kept in whole seconds.</summary>
    public AnalyticsFieldSet Duration(string key, TimeSpan value)
    {
        var seconds = (long)Math.Round(value.TotalSeconds, MidpointRounding.AwayFromZero);
        Set(key, AnalyticsFieldKind.Duration, field => seconds < 0 || seconds > field.Max
            ? throw Refused(key, $"a duration of {seconds}s is outside 0..{field.Max}s")
            : JsonValue.Create(seconds));
        return this;
    }

    /// <summary>Yes or no.</summary>
    public AnalyticsFieldSet Flag(string key, bool value)
    {
        Set(key, AnalyticsFieldKind.Flag, _ => JsonValue.Create(value));
        return this;
    }

    /// <summary>One of the values the catalogue declares for this field, and nothing else.</summary>
    public AnalyticsFieldSet Choice(string key, string value)
    {
        Set(key, AnalyticsFieldKind.Choice, field => !field.Values.Contains(value, StringComparer.Ordinal)
            ? throw Refused(key, $"{Describe(value)} is not one of its declared values ({string.Join(", ", field.Values)})")
            : JsonValue.Create(value));
        return this;
    }

    /// <summary>A configured lower-case token: an experiment's key, a variant's name.</summary>
    public AnalyticsFieldSet Token(string key, string value)
    {
        Set(key, AnalyticsFieldKind.Token, _ => !AnalyticsPolicy.IsToken(value)
            ? throw Refused(key, $"{Describe(value)} is not a token of at most {AnalyticsPolicy.TokenMaxLength} lower-case letters, digits and hyphens")
            : JsonValue.Create(value));
        return this;
    }

    /// <summary>The fields as the row stores them, in the catalogue's order. Refuses a missing required field.</summary>
    internal string ToJson()
    {
        var missing = definition.Fields
            .Where(field => field.Required && !values.ContainsKey(field.Key))
            .Select(field => field.Key)
            .ToList();

        if (missing.Count > 0)
        {
            throw new AnalyticsContractException(
                $"{definition.Name} requires {string.Join(", ", missing)}, which the call did not set.");
        }

        var document = new JsonObject();
        foreach (var field in definition.Fields.Where(field => values.ContainsKey(field.Key)))
        {
            document[field.Key] = values[field.Key];
        }

        var json = document.ToJsonString(JsonOptions);
        return json.Length <= AnalyticsPolicy.FieldsMaxLength
            ? json
            : throw new AnalyticsContractException(
                $"{definition.Name}'s fields are {json.Length} characters, past the {AnalyticsPolicy.FieldsMaxLength} one row may hold.");
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private void Set(string key, AnalyticsFieldKind kind, Func<AnalyticsField, JsonNode?> value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var field = definition.Field(key)
            ?? throw new AnalyticsContractException(
                $"{definition.Name} declares no field \"{key}\". Its fields are: {string.Join(", ", definition.Fields.Select(declared => declared.Key))}.");

        if (field.Kind != kind)
        {
            throw Refused(key, $"it is declared as {field.Kind}, not {kind}");
        }

        if (!values.TryAdd(key, value(field)))
        {
            throw Refused(key, "it was already set");
        }
    }

    private AnalyticsContractException Refused(string key, string why) =>
        new($"{definition.Name}.{key} was refused: {why}.");

    /// <summary>
    /// A refused value in words safe to throw: itself when it is a harmless token, otherwise its length alone. A
    /// value the catalogue refused may be the very free text no event may carry, so it is never echoed.
    /// </summary>
    private static string Describe(string value) =>
        AnalyticsPolicy.IsToken(value) ? '"' + value + '"' : $"a value of {value.Length} characters";
}
