using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using PantryCooks.Commerce.Domain.Facade;
using PantryCooks.Commerce.Domain.Managers.Ads;
using PantryCooks.Commerce.Tests.Support;

namespace PantryCooks.Commerce.Tests.Ads;

/// <summary>Where ads may be, how many, and what the frame is told (MN-01, RP.4.7).</summary>
public sealed class AdSlotTests
{
    private const string Frame = "https://ads.example.com/frame.html?network=42";

    private static async Task<BuildingBlocks.Results.OperationResult<AdSlotsServiceModel>> AskAsync(string? page, string? frame)
    {
        await using var commerce = await CommerceHost.CreateAsync(ads => ads.FrameUrl = frame);
        return await commerce.Host.InScopeAsync(provider =>
            Task.FromResult(provider.GetRequiredService<IAdSlotFacade>().ForPage(page)));
    }

    [Fact]
    public async Task A_recipe_has_two_slots_and_an_article_one_and_each_frame_is_told_its_slot_and_nothing_else()
    {
        var recipe = await AskAsync(AdPages.Recipe, Frame);
        var article = await AskAsync(AdPages.Article, "https://ads.example.com/frame.html");

        Assert.Equal(
            [
                new AdSlotServiceModel("recipe-middle", $"{Frame}&slot=recipe-middle"),
                new AdSlotServiceModel("recipe-end", $"{Frame}&slot=recipe-end"),
            ],
            recipe.Value!.Slots);
        Assert.Equal([new AdSlotServiceModel("article-end", "https://ads.example.com/frame.html?slot=article-end")], article.Value!.Slots);
    }

    [Fact]
    public void No_page_carries_more_than_the_budget_and_no_slot_is_in_two_places()
    {
        Assert.All(AdSlots.ByPage.Values, slots => Assert.InRange(slots.Count, 1, AdSlots.MaxPerPage));

        var every = AdSlots.ByPage.Values.SelectMany(slots => slots).ToList();
        Assert.Equal(every.Count, every.Distinct().Count());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("http://ads.example.com/frame.html")]
    [InlineData("ads.example.com/frame.html")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://someone:secret@ads.example.com/")]
    public async Task A_deployment_with_no_usable_address_has_no_ads_and_no_error(string? frame)
    {
        var answer = await AskAsync(AdPages.Recipe, frame);

        Assert.True(answer.Succeeded);
        Assert.Empty(answer.Value!.Slots);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("cook")]
    [InlineData("search")]
    [InlineData("pantry")]
    public async Task A_page_that_carries_no_ads_is_refused(string? page) =>
        CommerceHost.Refused(await AskAsync(page, Frame), AdErrorCodes.PageInvalid, "page");

    [Fact]
    public void The_read_takes_the_page_alone_so_nothing_about_a_reader_can_reach_an_ad()
    {
        // The facade has one input and is given no caller: there is no diet, allergen or account for it to pass on.
        var read = Assert.Single(typeof(IAdSlotFacade).GetMethods());
        Assert.Equal(["page"], read.GetParameters().Select(parameter => parameter.Name));

        var facade = typeof(IAdSlotFacade).Assembly.GetTypes().Single(type => type is { IsClass: true } && typeof(IAdSlotFacade).IsAssignableFrom(type));
        Assert.Equal(["IAdSlotBusiness"], facade.GetConstructors().Single().GetParameters().Select(parameter => parameter.ParameterType.Name));

        var business = typeof(IAdSlotFacade).Assembly.GetTypes().Single(type => type.Name == "AdSlotBusiness");
        Assert.DoesNotContain(
            business.GetConstructors().Single().GetParameters(),
            parameter => parameter.ParameterType.Name.Contains("Caller", StringComparison.Ordinal));
    }
}
