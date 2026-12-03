using System.Text.Json.Nodes;
using System.Xml.Linq;
using static PantryCooks.Catalog.Tests.FamilySchema.FamilySchemaFiles;

namespace PantryCooks.Catalog.Tests.FamilySchema;

/// <summary>
/// The shared schema carries no account data (RP.0.10's restriction): no object accepts a property it does not name,
/// and no property it names is about a person.
/// </summary>
public class FamilySchemaPrivacyTests
{
    /// <summary>
    /// Words no property of the shared schema may contain. A person's identity, contact, credentials, household, or
    /// authorship: attribution, when it comes, is PC-39's own contract, shown to the person when they link.
    /// </summary>
    private static readonly string[] PersonalWords =
        ["account", "user", "email", "mail", "household", "member", "person", "profile", "author", "owner", "creator",
         "password", "token", "secret", "phone", "address", "birth", "consent", "preference", "editor"];

    public static TheoryData<int, string> Files
    {
        get
        {
            var files = new TheoryData<int, string>();
            foreach (var major in ShippedMajors())
            {
                foreach (var file in new[] { Recipe, Ingredient, VocabularySchema })
                {
                    files.Add(major, file);
                }
            }

            return files;
        }
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Every_object_refuses_properties_it_does_not_name(int major, string file)
    {
        var open = new List<string>();
        Walk(Parse(Read(major, file)), "#", (path, schema) =>
        {
            if ((schema["properties"] is not null || (string?)schema["type"] == "object")
                && !(schema["additionalProperties"] is JsonValue value && value.TryGetValue<bool>(out var allowed) && !allowed))
            {
                open.Add(path);
            }
        });

        Assert.Empty(open);
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void No_property_is_about_a_person(int major, string file)
    {
        var personal = new List<string>();
        Walk(Parse(Read(major, file)), "#", (path, schema) =>
        {
            foreach (var (name, _) in schema["properties"] as JsonObject ?? [])
            {
                if (PersonalWords.FirstOrDefault(word => name.Contains(word, StringComparison.OrdinalIgnoreCase)) is { } word)
                {
                    personal.Add($"{path}/properties/{name} ({word})");
                }
            }
        });

        Assert.Empty(personal);
    }

    internal static void Walk(JsonObject schema, string path, Action<string, JsonObject> visit)
    {
        visit(path, schema);

        foreach (var keyword in new[] { "properties", "$defs" })
        {
            foreach (var (name, child) in schema[keyword] as JsonObject ?? [])
            {
                if (child is JsonObject subschema)
                {
                    Walk(subschema, $"{path}/{keyword}/{name}", visit);
                }
            }
        }

        if (schema["items"] is JsonObject items)
        {
            Walk(items, $"{path}/items", visit);
        }

        var index = 0;
        foreach (var branch in schema["oneOf"] as JsonArray ?? [])
        {
            Walk((JsonObject)branch!, $"{path}/oneOf/{index++}", visit);
        }
    }
}

/// <summary>
/// The shared schema is versioned (PC-70): the package's version follows its frozen releases, every document names
/// the version it is written to, and the schemas use only what the compatibility check can judge.
/// </summary>
public class FamilySchemaVersionTests
{
    private static readonly ContractVersion Now = FamilySchemaFiles.Version;

    [Fact]
    public void The_package_version_follows_the_released_contracts()
    {
        FreezeIfAsked();
        var shipped = ShippedMajors().ToDictionary(major => major, FamilySchemaFiles.Current);

        Assert.Empty(ContractReleases.Problems(Now, shipped, Releases()));
    }

    [Fact]
    public void The_current_version_is_released()
    {
        FreezeIfAsked();

        // A contract is frozen in the change that ships it, so another product can pin it.
        Assert.True(
            Releases().ContainsKey(Now),
            $"{Now} has no frozen release in FamilySchema/Released. Freeze it with {ReleaseVariable}=1 and commit the folder.");
    }

    /// <summary>With <c>RELEASE_FAMILY_SCHEMA=1</c>, freezes the current version first; a frozen release is never rewritten.</summary>
    private static void FreezeIfAsked()
    {
        if (Environment.GetEnvironmentVariable(ReleaseVariable) == "1")
        {
            lock (ReleaseLock)
            {
                FreezeRelease(Now);
            }
        }
    }

    private static readonly Lock ReleaseLock = new();

    [Theory]
    [InlineData(Recipe)]
    [InlineData(Ingredient)]
    [InlineData(VocabularySchema)]
    public void Every_schema_takes_only_its_own_major(string file)
    {
        var pattern = (string?)Parse(Read(Now.Major, file))["properties"]!["schemaVersion"]!["pattern"];

        Assert.Equal($"^{Now.Major}\\.(0|[1-9][0-9]*)$", pattern);
    }

    [Fact]
    public void Every_published_document_names_the_current_version()
    {
        var documents = Directory.GetFiles(ExamplesDirectory(Now.Major)).Append(Path.Combine(MajorDirectory(Now.Major), Vocabulary));

        Assert.All(documents, path => Assert.Equal(Now.DocumentVersion, (string?)Parse(File.ReadAllText(path))["schemaVersion"]));
    }

    [Theory]
    [InlineData(Recipe)]
    [InlineData(Ingredient)]
    [InlineData(VocabularySchema)]
    public void Every_schema_uses_only_keywords_the_compatibility_check_judges(string file)
    {
        // The shipped files and every frozen release: a release is what the next version is compared with.
        var schemas = ShippedMajors().Select(major => Parse(Read(major, file)))
            .Concat(Releases().Values.Select(release => release[file]));

        Assert.All(schemas, schema => Assert.Empty(SchemaCompatibility.UnsupportedKeywords(schema)));
    }

    [Fact]
    public void No_vocabulary_key_is_listed_twice()
    {
        var vocabulary = Parse(Read(Now.Major, Vocabulary));

        Assert.Empty(SchemaCompatibility.CompareVocabulary(vocabulary, vocabulary));
    }

    [Fact]
    public void The_package_is_the_schemas_and_no_code()
    {
        var project = XDocument.Load(ProjectFile);
        string? Property(string name) => project.Descendants(name).SingleOrDefault()?.Value;

        Assert.Equal("PantryCooks.Schema", Property("PackageId"));
        Assert.Equal("false", Property("IncludeBuildOutput"));
        Assert.Equal("false", Property("EnableDefaultCompileItems"));
        Assert.Empty(project.Descendants("ProjectReference"));
        Assert.Empty(project.Descendants("PackageReference"));
        Assert.DoesNotContain(
            Directory.GetFiles(PackageDirectory, "*.cs", SearchOption.AllDirectories),
            path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        Assert.Contains(project.Descendants("None"), item => (string?)item.Attribute("Include") == @"schemas\**\*.json" && (string?)item.Attribute("Pack") == "true");
    }
}
