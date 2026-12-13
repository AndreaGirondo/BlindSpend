using BlindSpend.Application.BankData;
using BlindSpend.Application.Persistence;
using BlindSpend.Domain.Accounts;
using BlindSpend.Domain.Transactions;

namespace BlindSpend.Application.Sync;

// Imports accounts and transactions from the bank into our database.
// Deduplicates on (Provider, ExternalId), books confirmed pending transactions
// and removes pending ones the bank cancelled. Everything is saved once, at the end.
public class SyncService(
    IBankDataProvider provider,
    IAccountRepository accounts,
    ITransactionRepository transactions,
    IUnitOfWork unitOfWork)
{
    public async Task<SyncResult> SyncAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        if (from > to)
        {
            throw new ArgumentException("Start date must be on or before end date.", nameof(from));
        }

        var accountsAdded = 0;
        var transactionsAdded = 0;
        var transactionsBooked = 0;
        var transactionsRemoved = 0;

        foreach (var bankAccount in await provider.GetAccountsAsync(cancellationToken))
        {
            var account = await accounts.GetByExternalIdAsync(provider.Name, bankAccount.ExternalId, cancellationToken);
            if (account is null)
            {
                account = new Account(
                    provider.Name, bankAccount.ExternalId, bankAccount.Name, bankAccount.IbanMasked, bankAccount.Currency);
                accounts.Add(account);
                accountsAdded++;
            }

            var bankTransactions = await provider.GetTransactionsAsync(bankAccount.ExternalId, from, to, cancellationToken);
            var stored = (await transactions.GetByAccountAsync(account.Id, from, to, cancellationToken))
                .ToDictionary(t => t.ExternalId);
            var seen = new HashSet<string>();

            foreach (var bankTransaction in bankTransactions)
            {
                if (!seen.Add(bankTransaction.ExternalId))
                {
                    continue; // same transaction twice in one batch
                }

                if (stored.TryGetValue(bankTransaction.ExternalId, out var existing))
                {
                    if (existing.Status == TransactionStatus.Pending && bankTransaction.Status == TransactionStatus.Booked)
                    {
                        existing.Book(bankTransaction.Amount, bankTransaction.ValueDate);
                        transactionsBooked++;
                    }

                    continue; // already imported
                }

                transactions.Add(ToTransaction(account.Id, bankTransaction));
                transactionsAdded++;
            }

            // A pending transaction the bank no longer returns was cancelled. Booked ones are final.
            foreach (var cancelled in stored.Values.Where(t => t.Status == TransactionStatus.Pending && !seen.Contains(t.ExternalId)))
            {
                transactions.Remove(cancelled);
                transactionsRemoved++;
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SyncResult(accountsAdded, transactionsAdded, transactionsBooked, transactionsRemoved);
    }

    private Transaction ToTransaction(Guid accountId, ProviderTransaction source) =>
        new(
            accountId,
            provider.Name,
            source.ExternalId,
            source.Amount,
            source.Currency,
            source.BookingDate,
            source.ValueDate,
            source.RawLabel,
            source.Merchant,
            source.Mcc,
            source.ProviderCategory,
            source.Status);
}
