using System.Globalization;
using MarketEra.Economy.Trading;

namespace MarketEra.Api.Services;

public sealed record AdminRuleCommand(
    string Table,
    string? Key,
    string? Parent,
    bool Adding,
    bool Deleting,
    IReadOnlyDictionary<string, string?> Fields);

public static class AdminRuleCommands
{
    public static LivingRules Apply(LivingRules rules, AdminRuleCommand command)
    {
        var table = command.Table;
        if (command.Adding != (command.Key is null) ||
            (table == "inputs" && command.Key is not null && command.Parent is null) ||
            (table != "inputs" && command.Parent is not null))
            throw Invalid("The command target is inconsistent.");
        if (command.Deleting)
        {
            if (table != "inputs" || command.Key is null || command.Parent is null || command.Adding)
                throw Invalid("Invalid delete command.");
            var recipe = rules.Recipes.SingleOrDefault(item => item.Item == command.Parent &&
                item.Inputs.Any(input => input.Item == command.Key)) ?? throw Invalid("The input does not exist.");
            return rules with
            {
                Recipes = rules.Recipes.Select(item => item == recipe
                    ? item with { Inputs = item.Inputs.Where(input => input.Item != command.Key).ToArray() } : item).ToArray(),
            };
        }

        string Required(string name)
        {
            var value = command.Fields.GetValueOrDefault(name)?.Trim();
            if (string.IsNullOrEmpty(value)) throw Invalid($"Missing field: {name}.");
            return value;
        }
        string? Optional(string name) => command.Fields.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim() : null;
        int Number(string name) => int.TryParse(Required(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value : throw Invalid($"Invalid integer: {name}.");
        long Long(string name) => long.TryParse(Required(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value : throw Invalid($"Invalid integer: {name}.");
        LivingIngredient[] FirstInput() => Optional("ingredient") is { } item ? [new(item, Number("inputQuantity"))] : [];
        LivingRecipe Recipe(string output, LivingIngredient[] inputs) => new(output, Number("output"), Number("hours"),
            Long("fee"), inputs, Optional("tool"), Optional("toolHours") is null ? null : Number("toolHours"));

        switch (table)
        {
            case "catalog":
                var id = command.Key ?? Required("item");
                if (command.Key is not null && !rules.Catalog.Any(item => item.Id == id))
                    throw Invalid("The item does not exist.");
                var kind = command.Key is null
                    ? Enum.TryParse<LivingItemKind>(Required("kind"), out var parsed) ? parsed : throw Invalid("Invalid item kind.")
                    : rules.Catalog.SingleOrDefault(item => item.Id == id)?.Kind ?? throw Invalid("The item does not exist.");
                var durability = Number("durability");
                var tier = command.Key is null ? Number("tier") :
                    rules.Catalog.Single(item => item.Id == id).Tier;
                var item = new LivingItem(id, Required("name"), kind, Long("price"),
                    kind == LivingItemKind.Luxury && durability == 0 ? LivingRules.DefaultLuxuryDurabilityHours : durability, tier);
                if (command.Key is not null)
                    return rules with { Catalog = rules.Catalog.Select(old => old.Id == id ? item : old).ToArray() };
                var addRecipe = kind == LivingItemKind.Luxury || command.Fields.GetValueOrDefault("withRecipe") == "1";
                return rules with
                {
                    Catalog = [.. rules.Catalog, item],
                    Recipes = addRecipe ? [.. rules.Recipes, Recipe(id, FirstInput())] : rules.Recipes,
                };
            case "recipes":
                var output = command.Key ?? Required("item");
                if (command.Key is not null && rules.Recipes.All(recipe => recipe.Item != output))
                    throw Invalid("The recipe does not exist.");
                if (command.Key is null)
                    return rules with { Recipes = [.. rules.Recipes, Recipe(output, FirstInput())] };
                return rules with { Recipes = rules.Recipes.Select(old =>
                    old.Item == output ? Recipe(output, old.Inputs) : old).ToArray() };
            case "inputs":
                var parent = command.Key is null ? Required("recipe") : command.Parent;
                if (string.IsNullOrEmpty(parent)) throw Invalid("A recipe is required.");
                var targetRecipe = rules.Recipes.SingleOrDefault(recipe => recipe.Item == parent)
                    ?? throw Invalid("The recipe does not exist.");
                if (command.Key is not null && targetRecipe.Inputs.All(input => input.Item != command.Key))
                    throw Invalid("The input does not exist.");
                if (command.Parent is not null && Required("recipe") != command.Parent)
                    throw Invalid("The input command cannot change its target recipe.");
                var ingredient = new LivingIngredient(Required("item"), Number("quantity"));
                return rules with
                {
                    Recipes = rules.Recipes.Select(recipe => recipe.Item != parent ? recipe : recipe with
                    {
                        Inputs = command.Key is null
                            ? [.. recipe.Inputs, ingredient]
                            : recipe.Inputs.Select(old => old.Item == command.Key ? ingredient : old).ToArray(),
                    }).ToArray(),
                };
            case "housing":
                var defaults = rules.Housing ?? HousingConfig.Defaults(32_500, 325_000);
                return rules with { Housing = defaults with { DaysPerMonth = Number("month") } };
            default: throw Invalid("Unknown configuration table.");
        }
    }

    private static TradingException Invalid(string message) => new("invalid_admin_row", message);
}
