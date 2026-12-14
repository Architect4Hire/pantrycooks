using PantryCooks.Ai.Domain.Managers.Prompts;
using PantryCooks.Ai.Tests.Support;

namespace PantryCooks.Ai.Tests.Prompts;

/// <summary>
/// The prompt templates: what the loader accepts, what it refuses, and what a rendered body may contain (RP.3.3).
/// </summary>
/// <remarks>
/// Every refusal here is one a host must fail on at startup rather than discover inside a cook's request. The sound
/// cases run against real embedded resources, because that is what a host will actually read.
/// </remarks>
public class PromptTemplateTests
{
    [Fact]
    public void The_embedded_templates_load()
    {
        var store = TestTemplates.Sound;

        Assert.NotEmpty(store.All);
        Assert.All(store.All, template => Assert.NotEqual(PromptSafetyClass.Unspecified, template.SafetyClass));
    }

    [Fact]
    public void Several_versions_of_one_id_coexist_and_the_highest_is_the_default()
    {
        var highest = TestTemplates.Sound.Get(TestTemplates.GuardrailCheck);
        var exact = TestTemplates.Sound.Get(TestTemplates.GuardrailCheck, new PromptTemplateVersion(1, 0, 0));

        Assert.Equal(new PromptTemplateVersion(1, 1, 0), highest.Version);
        Assert.Equal(new PromptTemplateVersion(1, 0, 0), exact.Version);

        // The exact version matters because a stored task records one: a template that was bumped must still be
        // readable at the version that produced an earlier answer, or that answer becomes unexplainable.
        Assert.NotEqual(highest.BodyChecksum, exact.BodyChecksum);
    }

    [Fact]
    public void A_template_whose_body_does_not_match_its_checksum_is_refused()
    {
        var failure = Assert.Throws<PromptTemplateException>(TestTemplates.LoadBroken);

        // The message states what the body actually hashes to, which is how the checksum is obtained in the first
        // place: write it wrong, read the right value out of the failure.
        Assert.Contains("bodyChecksum", failure.Message, StringComparison.Ordinal);
        Assert.Contains("sha256:", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("no front matter at all", "front-matter fence")]
    [InlineData("---\n{}\nthe fence never closes", "never closed")]
    public void A_malformed_file_is_refused(string content, string expected) =>
        Assert.Contains(
            expected,
            Assert.Throws<PromptTemplateException>(() => PromptTemplateFile.Parse("x-1.0.0.prompt.md", content)).Message,
            StringComparison.Ordinal);

    [Fact]
    public void A_manifest_with_no_safety_class_is_refused()
    {
        var body = "Say something about {{recipeTitle}}.";
        var content = $$"""
            ---
            {
              "id": "test.no-class",
              "version": "1.0.0",
              "outputSchemaVersion": "test.no-class.v1",
              "inputs": [{ "name": "recipeTitle", "required": true, "description": "x" }],
              "bodyChecksum": "{{PromptTemplateFile.ComputeChecksum(body)}}"
            }
            ---
            {{body}}
            """;

        // No default: the safety class decides the food-domain caution the model is given, so a template that omits
        // it would otherwise be handed the shortest policy in the list.
        Assert.Contains(
            "'safetyClass' is required",
            Assert.Throws<PromptTemplateException>(
                () => PromptTemplateFile.Parse("test.no-class-1.0.0.prompt.md", content)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_mistyped_manifest_property_is_refused()
    {
        var body = "Say something.";
        var content = $$"""
            ---
            {
              "id": "test.typo",
              "version": "1.0.0",
              "outputSchemaVersion": "test.typo.v1",
              "safteyClass": "None",
              "inputs": [],
              "bodyChecksum": "{{PromptTemplateFile.ComputeChecksum(body)}}"
            }
            ---
            {{body}}
            """;

        // Without this the typo is ignored, safetyClass stays Unspecified, and the failure reads as a missing
        // declaration rather than the typo in front of the reader.
        Assert.Contains(
            "not valid manifest JSON",
            Assert.Throws<PromptTemplateException>(
                () => PromptTemplateFile.Parse("test.typo-1.0.0.prompt.md", content)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_placeholder_no_input_declares_and_an_input_the_body_never_uses_are_both_refused()
    {
        Assert.Contains(
            "placeholder(s) no input declares",
            Parse("test.undeclared", "Say something about {{recipeTitle}}.", inputs: "[]").Message,
            StringComparison.Ordinal);

        Assert.Contains(
            "declared but never used",
            Parse(
                "test.unused",
                "Say something.",
                inputs: """[{ "name": "recipeTitle", "required": true, "description": "x" }]""").Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void An_unclosed_or_whitespaced_placeholder_is_refused()
    {
        Assert.Contains(
            "never closed",
            Parse("test.unclosed", "Say something about {{recipeTitle.", inputs: "[]").Message,
            StringComparison.Ordinal);

        Assert.Contains(
            "not a camelCase name",
            Parse("test.spaced", "Say something about {{ recipeTitle }}.", inputs: "[]").Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_name_that_disagrees_with_its_manifest_is_refused()
    {
        var body = "Say something.";
        var content = $$"""
            ---
            {
              "id": "test.renamed",
              "version": "2.0.0",
              "outputSchemaVersion": "test.renamed.v1",
              "safetyClass": "None",
              "inputs": [],
              "bodyChecksum": "{{PromptTemplateFile.ComputeChecksum(body)}}"
            }
            ---
            {{body}}
            """;

        // A file copied for a new version with its manifest left behind would otherwise load quietly under the wrong
        // identity, and a stored task would name a prompt that never produced it.
        Assert.Contains(
            "must end with 'test.renamed-2.0.0.prompt.md'",
            Assert.Throws<PromptTemplateException>(
                () => PromptTemplateFile.Parse("test.renamed-1.0.0.prompt.md", content)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Rendering_substitutes_once_so_a_value_cannot_carry_a_placeholder()
    {
        var template = TestTemplates.Sound.Get(TestTemplates.GuardrailCheck, new PromptTemplateVersion(1, 0, 0));

        var rendered = template.Render(new Dictionary<string, string>
        {
            ["itemKind"] = "Soup {{itemKind}} again",
        });

        // Replacing in sequence would re-scan what substitution had just inserted and fill the inner placeholder too.
        // One pass copies a value out verbatim and never re-examines it.
        Assert.Contains("Soup {{itemKind}} again", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("Soup Soup", rendered, StringComparison.Ordinal);
    }

    [Fact]
    public void Rendering_refuses_a_missing_required_input_and_an_undeclared_value()
    {
        var template = TestTemplates.Sound.Get(TestTemplates.GuardrailCheck, new PromptTemplateVersion(1, 0, 0));

        Assert.Contains(
            "required input(s) not supplied",
            Assert.Throws<PromptTemplateException>(
                () => template.Render(new Dictionary<string, string>())).Message,
            StringComparison.Ordinal);

        // Almost always a renamed input and a caller that was not updated.
        Assert.Contains(
            "does not declare",
            Assert.Throws<PromptTemplateException>(() => template.Render(new Dictionary<string, string>
            {
                ["itemKind"] = "recipe",
                ["itemKnid"] = "recipe",
            })).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_template_that_is_not_loaded_is_refused_rather_than_guessed_at() =>
        Assert.Contains(
            "no template with that id is loaded",
            Assert.Throws<PromptTemplateException>(() => TestTemplates.Sound.Get("test.never-written")).Message,
            StringComparison.Ordinal);

    private static PromptTemplateException Parse(string id, string body, string inputs)
    {
        var content = $$"""
            ---
            {
              "id": "{{id}}",
              "version": "1.0.0",
              "outputSchemaVersion": "{{id}}.v1",
              "safetyClass": "None",
              "inputs": {{inputs}},
              "bodyChecksum": "{{PromptTemplateFile.ComputeChecksum(body)}}"
            }
            ---
            {{body}}
            """;

        return Assert.Throws<PromptTemplateException>(
            () => PromptTemplateFile.Parse($"{id}-1.0.0.prompt.md", content));
    }
}
