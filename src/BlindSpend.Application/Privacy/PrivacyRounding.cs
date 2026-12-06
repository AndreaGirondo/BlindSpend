namespace BlindSpend.Application.Privacy;

// Amounts are rounded before the AI sees them: the coarser the amount, the coarser the step.
// 312.40 -> 310, 47.60 -> 50, 1 098.27 -> 1 100. Exact figures never leave the server.
public static class PrivacyRounding
{
    // Below this, a "total" is one or two transactions in disguise: only an upper bound is shared.
    public const int MinTransactionsForTotal = 3;

    private static readonly decimal[] Bounds = [10m, 25m, 50m, 100m, 250m, 500m, 1000m, 2500m, 5000m, 10000m];

    public static decimal Round(decimal amount)
    {
        var magnitude = Math.Abs(amount);
        var step = magnitude switch
        {
            < 100m => 5m,
            < 1000m => 10m,
            _ => 50m,
        };

        var rounded = Math.Round(magnitude / step, MidpointRounding.AwayFromZero) * step;
        return amount < 0 ? -rounded : rounded;
    }

    // The first bound strictly above the amount: 34.51 -> 50, 112.48 -> 250, 23 000 -> 30 000.
    public static decimal UpperBound(decimal amount)
    {
        var magnitude = Math.Abs(amount);
        foreach (var bound in Bounds)
        {
            if (magnitude < bound)
            {
                return bound;
            }
        }

        return (Math.Floor(magnitude / 10000m) + 1) * 10000m;
    }
}
