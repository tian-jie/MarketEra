using Microsoft.AspNetCore.StaticFiles;

namespace MarketEra.Api.Admin;

internal static class AdminVueAssets
{
    private static readonly FileExtensionContentTypeProvider Types = new();

    internal static bool IsAvailable(HttpContext context) => File.Exists(IndexPath(context));

    internal static Task<IResult> IndexOrNotFoundAsync(HttpContext context) =>
        Task.FromResult(IsAvailable(context) ? FileResult(IndexPath(context), "text/html; charset=utf-8") : Results.NotFound());

    internal static IResult Asset(HttpContext context, string path)
    {
        if (!IsAvailable(context) || string.IsNullOrWhiteSpace(path) ||
            path.Split('/', StringSplitOptions.RemoveEmptyEntries).Any(part => part is "." or ".."))
            return Results.NotFound();
        var file = Path.GetFullPath(Path.Combine(RootPath(context), "assets", path));
        var assets = Path.GetFullPath(Path.Combine(RootPath(context), "assets")) + Path.DirectorySeparatorChar;
        if (!file.StartsWith(assets, StringComparison.Ordinal) || !File.Exists(file))
            return Results.NotFound();
        return FileResult(file, Types.TryGetContentType(file, out var type) ? type : "application/octet-stream");
    }

    private static IResult FileResult(string path, string contentType) => Results.File(path, contentType);
    private static string RootPath(HttpContext context)
    {
        var environment = context.RequestServices.GetRequiredService<IWebHostEnvironment>();
        return string.IsNullOrWhiteSpace(environment.WebRootPath)
            ? Path.Combine(environment.ContentRootPath, "wwwroot")
            : environment.WebRootPath;
    }
    private static string IndexPath(HttpContext context) => Path.Combine(RootPath(context), "index.html");
}
