using BlindSpend.Domain.Categories;
using BlindSpend.Domain.Common;

namespace BlindSpend.Domain.Transactions;

// A bank transaction imported from a data provider.
// Setters are private: state only changes through the constructor and domain methods.
public class Transaction
{
    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }

    // (Provider, ExternalId) is unique: used to deduplicate on sync.
    public string Provider { get; private set; }
    public string ExternalId { get; private set; }

    // Negative = expense, positive = income. Always decimal for money, never double.
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } // ISO 4217, e.g. "EUR"

    public DateOnly BookingDate { get; private set; }
    public DateOnly? ValueDate { get; private set; }

    // Sensitive: never log these, never put them in exception messages.
    public string RawLabel { get; private set; }
    public string? Merchant { get; private set; }

    public string? Mcc { get; private set; } // 4 digits
    public string? ProviderCategory { get; private set; }

    public TransactionStatus Status { get; private set; }

    // Both null while the transaction is not categorised yet.
    public Guid? CategoryId { get; private set; }
    public CategorySource? CategorySource { get; private set; }

    public Transaction(
        Guid accountId,
        string provider,
        string externalId,
        decimal amount,
        string currency,
        DateOnly bookingDate,
        DateOnly? valueDate,
        string rawLabel,
        string? merchant,
        string? mcc,
        string? providerCategory,
        TransactionStatus status)
    {
        // Error messages describe the problem, never the received value (privacy).
        if (accountId == Guid.Empty)
        {
            throw new ArgumentException("Account id is required.", nameof(accountId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(externalId);
        ArgumentException.ThrowIfNullOrWhiteSpace(rawLabel);

        if (!DomainRules.IsValidCurrency(currency))
        {
            throw new ArgumentException("Currency must be a three-letter uppercase ISO 4217 code.", nameof(currency));
        }

        if (mcc is not null && !DomainRules.IsValidMcc(mcc))
        {
            throw new ArgumentException("MCC must be exactly four digits.", nameof(mcc));
        }

        // An enum is an int underneath: (TransactionStatus)42 compiles, so check it.
        if (!Enum.IsDefined(status))
        {
            throw new ArgumentOutOfRangeException(nameof(status), "Unknown transaction status.");
        }

        Id = Guid.CreateVersion7(); // time-ordered: keeps the database index compact
        AccountId = accountId;
        Provider = provider;
        ExternalId = externalId;
        Amount = amount; // 0 is allowed: banks send zero-amount card checks
        Currency = currency;
        BookingDate = bookingDate;
        ValueDate = valueDate;
        RawLabel = rawLabel;
        Merchant = merchant;
        Mcc = mcc;
        ProviderCategory = providerCategory;
        Status = status;
    }

    // Used by the automatic categorisation chain.
    // Returns false when a user category is already set: it is final.
    public bool AssignCategory(Guid categoryId, CategorySource source)
    {
        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("Category id is required.", nameof(categoryId));
        }

        if (!Enum.IsDefined(source))
        {
            throw new ArgumentOutOfRangeException(nameof(source), "Unknown category source.");
        }

        if (source == Categories.CategorySource.User)
        {
            throw new ArgumentException("Use SetUserCategory for user categories.", nameof(source));
        }

        if (CategorySource == Categories.CategorySource.User)
        {
            return false;
        }

        CategoryId = categoryId;
        CategorySource = source;
        return true;
    }

    // Manual correction by the user: always wins.
    public void SetUserCategory(Guid categoryId)
    {
        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("Category id is required.", nameof(categoryId));
        }

        CategoryId = categoryId;
        CategorySource = Categories.CategorySource.User;
    }

    // The bank confirms a pending transaction with its final amount (a tip, a currency conversion
    // can change it) and its value date. A booked transaction is final: booking it again changes nothing,
    // since sync may receive the same booked transaction several times.
    public void Book(decimal finalAmount, DateOnly? valueDate)
    {
        if (Status == TransactionStatus.Booked)
        {
            return;
        }

        Amount = finalAmount;
        ValueDate = valueDate;
        Status = TransactionStatus.Booked;
    }
}
