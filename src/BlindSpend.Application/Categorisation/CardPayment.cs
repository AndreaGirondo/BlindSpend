using BlindSpend.Domain.Transactions;

namespace BlindSpend.Application.Categorisation;

// Only card payments may reach the AI (merchant name only). For a transfer or a direct debit,
// the "merchant" given by the bank can be a person's name (a friend, a private landlord).
public static class CardPayment
{
    // A card network sets an MCC; French banks also prefix card payments with "CB".
    public static bool Is(Transaction transaction) =>
        transaction.Mcc is not null
        || transaction.RawLabel.TrimStart().StartsWith("CB ", StringComparison.OrdinalIgnoreCase);
}
