using Catalog.Api.Data;
using Catalog.Api.Domain;
using Catalog.Api.Features.Products;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Storefront.ServiceDefaults.Http;
using Storefront.ServiceDefaults.Security;

namespace Catalog.Api.Features.Categories;

public static class GetCategories
{
    public sealed record CategoryResponse(Guid Id, string Name, string Slug);

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/categories", HandleAsync)
            .WithName("GetCategories")
            .AllowAnonymous();

    internal static async Task<Ok<List<CategoryResponse>>> HandleAsync(CatalogDbContext db, CancellationToken cancellationToken) =>
        TypedResults.Ok(await db.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryResponse(c.Id, c.Name, c.Slug))
            .ToListAsync(cancellationToken));
}

public static class CreateCategory
{
    public sealed record Request(string Name, string Slug);

    public sealed record Response(Guid Id);

    internal sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(r => r.Name).NotEmpty().MaximumLength(Category.NameMaxLength);
            RuleFor(r => r.Slug)
                .NotEmpty()
                .MaximumLength(Category.SlugMaxLength)
                .Matches("^[a-z0-9]+(?:-[a-z0-9]+)*$")
                .WithMessage("Slug must be lowercase letters and digits separated by single hyphens.");
        }
    }

    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/categories", HandleAsync)
            .WithName("CreateCategory")
            .WithValidation<Request>()
            .RequireAuthorization(Policies.Admin);

    internal static async Task<Results<Created<Response>, ProblemHttpResult>> HandleAsync(
        Request request,
        CatalogDbContext db,
        CancellationToken cancellationToken)
    {
        if (await db.Categories.AnyAsync(c => c.Slug == request.Slug, cancellationToken))
        {
            return CatalogErrors.SlugTaken(request.Slug).ToProblem();
        }

        var category = Category.Create(request.Name.Trim(), request.Slug);
        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.Created($"/api/catalog/categories/{category.Id}", new Response(category.Id));
    }
}
