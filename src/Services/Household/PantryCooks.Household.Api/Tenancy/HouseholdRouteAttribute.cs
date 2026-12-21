using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using PantryCooks.BuildingBlocks.Problems;
using PantryCooks.Household.Domain.Facade;

namespace PantryCooks.Household.Api.Tenancy;

/// <summary>
/// A household's own routes, <c>/api/v1/households/{householdSlug}/…</c>: every one enters the household before its body
/// is read, and a caller who is not in it is answered 404 whatever they sent. <c>HouseholdRouteTests</c> fails on an
/// action whose route names a household and that does not carry this.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class HouseholdRouteAttribute() : TypeFilterAttribute(typeof(EnterHousehold))
{
    /// <summary>The route parameter that names the household.</summary>
    public const string SlugParameter = "householdSlug";

    /// <summary>What every household route begins with.</summary>
    public const string Prefix = "api/v1/households/{" + SlugParameter + "}";

    private sealed class EnterHousehold(IHouseholdAccessFacade access) : IAsyncResourceFilter
    {
        public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(next);

            var entered = await access.EnterAsync(
                context.RouteData.Values[SlugParameter] as string, context.HttpContext.RequestAborted);
            if (!entered.Succeeded)
            {
                context.Result = ProblemResults.ProblemFor(context.HttpContext, entered.Error);
                return;
            }

            await next();
        }
    }
}
