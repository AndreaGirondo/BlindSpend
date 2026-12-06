using System.ComponentModel;
using BlindSpend.Application.Common;
using BlindSpend.Application.Persistence;
using BlindSpend.Domain.Categories;
using Microsoft.Extensions.AI;

namespace BlindSpend.Application.Assistant;

// The only actions the AI model may trigger: typed C# functions, executed by the API.
// The model never writes SQL and never sees the exact results (PrivacyFilter rounds them).
public class BudgetFunctions(ICategorisationDataRepository categorisationData, IBudgetQueries queries)
{
    public const string GetSpending = nameof(GetSpending);
    public const string GetMonthlyMargin = nameof(GetMonthlyMargin);

    // Declarations only (name, description, parameters): the model sees them, PrivacyFilter dispatches the calls.
    public static readonly IReadOnlyList<AITool> Declarations =
    [
        AIFunctionFactory.Create(
            ([Description("One of the user's category names, e.g. Restaurants")] string category,
             [Description("Month, formatted yyyy-MM, e.g. 2026-11")] string period) => "",
            GetSpending,
            "Total the user spent in one category during one month."),
        AIFunctionFactory.Create(
            ([Description("Month, formatted yyyy-MM, e.g. 2026-11")] string period) => "",
            GetMonthlyMargin,
            "What is left in one month after expenses: income minus spending. Use it for 'can I afford' questions."),
    ];

    public Task<BudgetResult> ExecuteAsync(FunctionCall call, CancellationToken cancellationToken) => call.Name switch
    {
        GetSpending => GetSpendingAsync(call.Argument("category"), call.Argument("period"), cancellationToken),
        GetMonthlyMargin => GetMonthlyMarginAsync(call.Argument("period"), cancellationToken),
        _ => Task.FromResult<BudgetResult>(new FunctionError("Unknown function.")),
    };

    private async Task<BudgetResult> GetSpendingAsync(string? categoryName, string? period, CancellationToken cancellationToken)
    {
        if (!MonthPeriod.TryParse(period, out var month))
        {
            return new FunctionError("Period must be a month formatted yyyy-MM.");
        }

        var categories = (await categorisationData.LoadAsync(cancellationToken)).Categories;
        var category = categories.FirstOrDefault(c =>
            string.Equals(c.Name, categoryName?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (category is null)
        {
            return new FunctionError("Unknown category. Use one of the user's category names.");
        }

        var spending = await queries.GetSpendingAsync(
            WithSubCategories(category, categories), month.From, month.To, cancellationToken);
        if (spending.Currencies.Count > 1)
        {
            return MixedCurrencies;
        }

        return new SpendingResult(
            category.Name, month.ToString(), spending.Total, spending.TransactionCount, spending.Currencies.FirstOrDefault());
    }

    private async Task<BudgetResult> GetMonthlyMarginAsync(string? period, CancellationToken cancellationToken)
    {
        if (!MonthPeriod.TryParse(period, out var month))
        {
            return new FunctionError("Period must be a month formatted yyyy-MM.");
        }

        var net = await queries.GetNetAmountAsync(month.From, month.To, cancellationToken);
        return net.Currencies.Count > 1
            ? MixedCurrencies
            : new MarginResult(month.ToString(), net.Total, net.Currencies.FirstOrDefault());
    }

    // No conversion in V1: adding euros and francs would give a meaningless number.
    private static readonly FunctionError MixedCurrencies =
        new("Transactions are in several currencies: totals across currencies are not supported yet.");

    // "Transport" includes its sub-category "Fuel", at any depth.
    private static List<Guid> WithSubCategories(Category root, IReadOnlyList<Category> all)
    {
        var ids = new List<Guid> { root.Id };
        for (var i = 0; i < ids.Count; i++)
        {
            ids.AddRange(all.Where(c => c.ParentId == ids[i] && !ids.Contains(c.Id)).Select(c => c.Id));
        }

        return ids;
    }
}
