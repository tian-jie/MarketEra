using System.Globalization;
using MarketEra.Economy.Trading;

namespace MarketEra.Api.Admin;

public sealed record AdminOptionDto(string Value, string Label);
public sealed record AdminFieldDto(string Name, string Label, string Value, bool Numeric, bool Optional,
    AdminOptionDto[] Options, bool Locked);
public sealed record AdminTableRowDto(string Key, string[] Cells, string? Parent);
public sealed record AdminTableGroupDto(string Key, string Label, bool HasRecipe, bool CanAdd,
    AdminTableRowDto[] Rows);
public sealed record AdminTableDto(string Id, string Title, string Description, string[] Headers,
    AdminTableRowDto[] Rows, string? AddLabel, AdminTableGroupDto[] Groups);
public sealed record AdminEditorDto(string Table, string? Key, string? Parent, bool Adding, AdminFieldDto[] Fields);

public static class EconomyAdminSchema
{
    public static AdminTableDto[] Tables(LivingRules rules) =>
        EconomyAdminTables.Sections.Where(section => section.Id != "housing" || rules.Housing is not null)
            .Select(section => Table(section.Id, rules)).ToArray();

    public static AdminTableDto Table(string table, LivingRules rules)
    {
        if (table == "housing" && rules.Housing is null)
            throw new TradingException("invalid_admin_row", "Housing administration is unavailable.");
        var section = EconomyAdminTables.Sections.SingleOrDefault(item => item.Id == table);
        if (section.Id is null)
            throw new TradingException("invalid_admin_row", "Unknown administration table.");
        var model = EconomyAdminTables.Describe(table, rules);
        var rows = model.Rows.Select(row => new AdminTableRowDto(row.Key, row.Cells, row.Parent)).ToArray();
        var groups = table == "inputs"
            ? rules.Catalog.Select(item =>
            {
                var recipe = rules.Recipes.FirstOrDefault(entry => entry.Item == item.Id);
                return new AdminTableGroupDto(item.Id, $"{item.Name} · {item.Id}", recipe is not null,
                    recipe is not null && item.Kind != LivingItemKind.Raw,
                    rows.Where(row => row.Parent == item.Id).ToArray());
            }).ToArray()
            : [];
        return new(section.Id, section.Title, section.Description, model.Headers, rows, model.AddLabel, groups);
    }

    public static AdminEditorDto Editor(string table, LivingRules rules, string? key, string? parent)
    {
        var adding = key is null;
        var fields = EconomyAdminTables.Editor(table, rules, key, parent);
        return new(table, key, parent, adding, fields.Select(field => new AdminFieldDto(
            field.Name, field.Label, field.Value, field.Numeric, field.Optional,
            field.Options?.Select(option => new AdminOptionDto(option.Value, option.Label)).ToArray() ?? [],
            field.Locked)).ToArray());
    }
}
