using System.Reflection;
using MarketEra.Economy.Trading;

namespace MarketEra.Economy.Tests;

public class PublicApiTests
{
    [Fact]
    public void PublicApi_MoneySurfaces_UseLongOrIntNotFloatingPoint()
    {
        var assembly = typeof(MoneyMath).Assembly;
        var disallowed = new HashSet<string>
        {
            nameof(Single), nameof(Double), nameof(Decimal)
        };

        foreach (var type in assembly.GetExportedTypes())
        {
            foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            {
                switch (member)
                {
                    // Consumption rates count items per resident, not money, and may be fractional.
                    case PropertyInfo p when disallowed.Contains(p.PropertyType.Name) &&
                        (p.DeclaringType, p.Name) != (typeof(CityConsumptionRule), nameof(CityConsumptionRule.AmountPerResident)):
                        Assert.Fail($"Public property {type.Name}.{p.Name} uses floating currency type {p.PropertyType.Name}");
                        break;
                    case MethodInfo m when m.ReturnType.Name is nameof(Single) or nameof(Double):
                        Assert.Fail($"Public method {type.Name}.{m.Name} returns float");
                        break;
                }
            }
        }
    }
}