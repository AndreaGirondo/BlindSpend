using BlindSpend.Application.BankData;
using BlindSpend.Application.Persistence;
using BlindSpend.Application.Sync;
using BlindSpend.Domain.Accounts;
using BlindSpend.Domain.Transactions;
using Moq;

namespace BlindSpend.UnitTests.Application.Sync;

public class SyncServiceTests
{
    private const string ProviderName = "Fake";
    private const string BankAccountId = "acc-1";

    private static readonly DateOnly From = new(2026, 9, 1);
    private static readonly DateOnly To = new(2026, 11, 30);

    // What the bank returns.
    private readonly List<ProviderAccount> _bankAccounts = [];
    private readonly Dictionary<string, IReadOnlyList<ProviderTransaction>> _bankTransactions = [];

    // What is already in the database before the sync.
    private readonly List<Account> _storedAccounts = [];
    private readonly List<Transaction> _storedTransactions = [];

    // What the sync asked the repositories to do.
    private readonly List<Account> _addedAccounts = [];
    private readonly List<Transaction> _addedTransactions = [];
    private readonly List<Transaction> _removedTransactions = [];

    private readonly Mock<IBankDataProvider> _provider = new();
    private readonly Mock<IAccountRepository> _accounts = new();
    private readonly Mock<ITransactionRepository> _transactions = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    public SyncServiceTests()
    {
        _provider.SetupGet(p => p.Name).Returns(ProviderName);
        _provider
            .Setup(p => p.GetAccountsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _bankAccounts);
        _provider
            .Setup(p => p.GetTransactionsAsync(It.IsAny<string>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string accountId, DateOnly _, DateOnly _, CancellationToken _) =>
                _bankTransactions.GetValueOrDefault(accountId, []));

        _accounts
            .Setup(r => r.GetByExternalIdAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string provider, string externalId, CancellationToken _) =>
                _storedAccounts.FirstOrDefault(a => a.Provider == provider && a.ExternalId == externalId));
        _accounts.Setup(r => r.Add(It.IsAny<Account>())).Callback<Account>(_addedAccounts.Add);

        _transactions
            .Setup(r => r.GetByAccountAsync(It.IsAny<Guid>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid accountId, DateOnly from, DateOnly to, CancellationToken _) =>
                _storedTransactions
                    .Where(t => t.AccountId == accountId && t.BookingDate >= from && t.BookingDate <= to)
                    .ToList());
        _transactions.Setup(r => r.Add(It.IsAny<Transaction>())).Callback<Transaction>(_addedTransactions.Add);
        _transactions.Setup(r => r.Remove(It.IsAny<Transaction>())).Callback<Transaction>(_removedTransactions.Add);
    }

    private SyncService CreateService() =>
        new(_provider.Object, _accounts.Object, _transactions.Object, _unitOfWork.Object);

    private Task<SyncResult> SyncAsync() => CreateService().SyncAsync(From, To, CancellationToken.None);

    // ---- Builders ----

    private void BankHasAccount(string externalId = BankAccountId) =>
        _bankAccounts.Add(new ProviderAccount(externalId, "Current account", "FR76 •••• 0189", "EUR"));

    private void BankHasTransactions(string accountExternalId, params ProviderTransaction[] transactions) =>
        _bankTransactions[accountExternalId] = transactions;

    private static ProviderTransaction BankTransaction(
        string externalId,
        TransactionStatus status = TransactionStatus.Booked,
        decimal amount = -42.50m) =>
        new(
            externalId,
            amount,
            "EUR",
            new DateOnly(2026, 11, 20),
            status == TransactionStatus.Booked ? new DateOnly(2026, 11, 20) : null,
            "CB CARREFOUR 20/11",
            "Carrefour",
            "5411",
            "Groceries",
            status);

    private Account StoredAccount(string externalId = BankAccountId)
    {
        var account = new Account(ProviderName, externalId, "Current account", "FR76 •••• 0189", "EUR");
        _storedAccounts.Add(account);
        return account;
    }

    private Transaction StoredTransaction(Account account, string externalId, TransactionStatus status)
    {
        var transaction = new Transaction(
            account.Id, ProviderName, externalId, -42.50m, "EUR",
            new DateOnly(2026, 11, 20), null, "CB CARREFOUR 20/11", "Carrefour", "5411", "Groceries", status);
        _storedTransactions.Add(transaction);
        return transaction;
    }

    // ---- Accounts ----

    [Fact]
    public async Task SyncAsync_NewBankAccount_AddsAccount()
    {
        // Arrange
        BankHasAccount();

        // Act
        await SyncAsync();

        // Assert
        var account = Assert.Single(_addedAccounts);
        Assert.Equal(ProviderName, account.Provider);
        Assert.Equal(BankAccountId, account.ExternalId);
        Assert.Equal("Current account", account.Name);
        Assert.Equal("FR76 •••• 0189", account.IbanMasked);
        Assert.Equal("EUR", account.Currency);
    }

    [Fact]
    public async Task SyncAsync_KnownBankAccount_DoesNotAddItAgain()
    {
        // Arrange
        BankHasAccount();
        StoredAccount();

        // Act
        await SyncAsync();

        // Assert
        Assert.Empty(_addedAccounts);
    }

    // ---- New transactions ----

    [Fact]
    public async Task SyncAsync_NewTransaction_AddsItLinkedToTheAccount()
    {
        // Arrange
        BankHasAccount();
        var account = StoredAccount();
        BankHasTransactions(BankAccountId, BankTransaction("tx-1", amount: -12.34m));

        // Act
        await SyncAsync();

        // Assert
        var transaction = Assert.Single(_addedTransactions);
        Assert.Equal(account.Id, transaction.AccountId);
        Assert.Equal(ProviderName, transaction.Provider);
        Assert.Equal("tx-1", transaction.ExternalId);
        Assert.Equal(-12.34m, transaction.Amount);
        Assert.Equal("EUR", transaction.Currency);
        Assert.Equal(new DateOnly(2026, 11, 20), transaction.BookingDate);
        Assert.Equal("CB CARREFOUR 20/11", transaction.RawLabel);
        Assert.Equal("5411", transaction.Mcc);
        Assert.Equal(TransactionStatus.Booked, transaction.Status);
    }

    [Fact]
    public async Task SyncAsync_NewBankAccountWithTransactions_LinksTransactionsToTheNewAccount()
    {
        // Arrange
        BankHasAccount();
        BankHasTransactions(BankAccountId, BankTransaction("tx-1"));

        // Act
        await SyncAsync();

        // Assert
        var account = Assert.Single(_addedAccounts);
        var transaction = Assert.Single(_addedTransactions);
        Assert.Equal(account.Id, transaction.AccountId);
    }

    [Fact]
    public async Task SyncAsync_TwoBankAccounts_ImportsTransactionsOfEach()
    {
        // Arrange
        BankHasAccount("acc-1");
        BankHasAccount("acc-2");
        BankHasTransactions("acc-1", BankTransaction("tx-1"));
        BankHasTransactions("acc-2", BankTransaction("tx-2"), BankTransaction("tx-3"));

        // Act
        await SyncAsync();

        // Assert
        Assert.Equal(2, _addedAccounts.Count);
        Assert.Equal(new[] { "tx-1", "tx-2", "tx-3" }, _addedTransactions.Select(t => t.ExternalId).Order());
    }

    // ---- Deduplication ----

    [Fact]
    public async Task SyncAsync_TransactionAlreadyImported_IsNotAddedAgain()
    {
        // Arrange
        BankHasAccount();
        var account = StoredAccount();
        StoredTransaction(account, "tx-1", TransactionStatus.Booked);
        BankHasTransactions(BankAccountId, BankTransaction("tx-1"));

        // Act
        await SyncAsync();

        // Assert
        Assert.Empty(_addedTransactions);
    }

    [Fact]
    public async Task SyncAsync_SameTransactionTwiceInOneBatch_AddsItOnce()
    {
        // Arrange
        BankHasAccount();
        StoredAccount();
        BankHasTransactions(BankAccountId, BankTransaction("tx-1"), BankTransaction("tx-1"));

        // Act
        await SyncAsync();

        // Assert
        Assert.Single(_addedTransactions);
    }

    [Fact]
    public async Task SyncAsync_RunTwiceWithSameData_SecondRunAddsNothing()
    {
        // Arrange
        BankHasAccount();
        BankHasTransactions(BankAccountId, BankTransaction("tx-1"), BankTransaction("tx-2"));
        await SyncAsync();
        _storedAccounts.AddRange(_addedAccounts);       // simulate the first run being saved
        _storedTransactions.AddRange(_addedTransactions);
        _addedAccounts.Clear();
        _addedTransactions.Clear();

        // Act
        var result = await SyncAsync();

        // Assert
        Assert.Empty(_addedAccounts);
        Assert.Empty(_addedTransactions);
        Assert.Equal(new SyncResult(0, 0, 0, 0), result);
    }

    // ---- Bank status: Pending -> Booked, or removed ----

    [Fact]
    public async Task SyncAsync_PendingNowBooked_MarksStoredTransactionAsBooked()
    {
        // Arrange
        BankHasAccount();
        var account = StoredAccount();
        var stored = StoredTransaction(account, "tx-1", TransactionStatus.Pending);
        BankHasTransactions(BankAccountId, BankTransaction("tx-1", TransactionStatus.Booked));

        // Act
        await SyncAsync();

        // Assert
        Assert.Equal(TransactionStatus.Booked, stored.Status);
        Assert.Empty(_addedTransactions);
    }

    [Fact]
    public async Task SyncAsync_PendingNowBookedWithAnotherAmount_TakesTheBanksFinalAmountAndValueDate()
    {
        // Arrange: stored as pending at -42.50, the bank books it at -46.75 (tip added).
        BankHasAccount();
        var account = StoredAccount();
        var stored = StoredTransaction(account, "tx-1", TransactionStatus.Pending);
        BankHasTransactions(BankAccountId, BankTransaction("tx-1", TransactionStatus.Booked, amount: -46.75m));

        // Act
        await SyncAsync();

        // Assert
        Assert.Equal(-46.75m, stored.Amount);
        Assert.Equal(new DateOnly(2026, 11, 20), stored.ValueDate);
    }

    [Fact]
    public async Task SyncAsync_PendingStillPending_StaysPending()
    {
        // Arrange
        BankHasAccount();
        var account = StoredAccount();
        var stored = StoredTransaction(account, "tx-1", TransactionStatus.Pending);
        BankHasTransactions(BankAccountId, BankTransaction("tx-1", TransactionStatus.Pending));

        // Act
        await SyncAsync();

        // Assert
        Assert.Equal(TransactionStatus.Pending, stored.Status);
        Assert.Empty(_removedTransactions);
    }

    [Fact]
    public async Task SyncAsync_PendingNoLongerReturnedByBank_IsRemoved()
    {
        // Arrange: the bank cancelled the pending payment, so it disappears from its data.
        BankHasAccount();
        var account = StoredAccount();
        var cancelled = StoredTransaction(account, "tx-1", TransactionStatus.Pending);
        BankHasTransactions(BankAccountId);

        // Act
        await SyncAsync();

        // Assert
        Assert.Same(cancelled, Assert.Single(_removedTransactions));
    }

    [Fact]
    public async Task SyncAsync_BookedNoLongerReturnedByBank_IsKept()
    {
        // Arrange: a booked transaction is final, even if the bank stops returning it.
        BankHasAccount();
        var account = StoredAccount();
        StoredTransaction(account, "tx-1", TransactionStatus.Booked);
        BankHasTransactions(BankAccountId);

        // Act
        await SyncAsync();

        // Assert
        Assert.Empty(_removedTransactions);
    }

    // ---- Result ----

    [Fact]
    public async Task SyncAsync_MixedChanges_ReturnsCountOfEachChange()
    {
        // Arrange
        BankHasAccount("acc-1");
        BankHasAccount("acc-2");                                        // new account
        var account = StoredAccount("acc-1");
        StoredTransaction(account, "tx-booked", TransactionStatus.Pending);    // will be booked
        StoredTransaction(account, "tx-cancelled", TransactionStatus.Pending); // will be removed
        StoredTransaction(account, "tx-unchanged", TransactionStatus.Booked);
        BankHasTransactions("acc-1",
            BankTransaction("tx-booked", TransactionStatus.Booked),
            BankTransaction("tx-unchanged"),
            BankTransaction("tx-new-1"));
        BankHasTransactions("acc-2", BankTransaction("tx-new-2"));

        // Act
        var result = await SyncAsync();

        // Assert
        Assert.Equal(new SyncResult(AccountsAdded: 1, TransactionsAdded: 2, TransactionsBooked: 1, TransactionsRemoved: 1), result);
    }

    [Fact]
    public async Task SyncAsync_NoBankAccounts_ReturnsZeros()
    {
        // Act
        var result = await SyncAsync();

        // Assert
        Assert.Equal(new SyncResult(0, 0, 0, 0), result);
    }

    // ---- Saving and errors ----

    [Fact]
    public async Task SyncAsync_Always_SavesChangesExactlyOnce()
    {
        // Arrange: one save at the end makes the whole sync atomic.
        BankHasAccount();
        BankHasTransactions(BankAccountId, BankTransaction("tx-1"), BankTransaction("tx-2"));

        // Act
        await SyncAsync();

        // Assert
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SyncAsync_ProviderFails_SavesNothing()
    {
        // Arrange
        BankHasAccount();
        _provider
            .Setup(p => p.GetTransactionsAsync(It.IsAny<string>(), It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Bank unavailable"));

        // Act
        var act = () => SyncAsync();

        // Assert
        await Assert.ThrowsAsync<HttpRequestException>(act);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SyncAsync_Always_PassesDateRangeAndTokenToProviderAndRepositories()
    {
        // Arrange
        BankHasAccount();
        StoredAccount();
        using var cts = new CancellationTokenSource();

        // Act
        await CreateService().SyncAsync(From, To, cts.Token);

        // Assert
        _provider.Verify(p => p.GetAccountsAsync(cts.Token), Times.Once);
        _provider.Verify(p => p.GetTransactionsAsync(BankAccountId, From, To, cts.Token), Times.Once);
        _transactions.Verify(r => r.GetByAccountAsync(It.IsAny<Guid>(), From, To, cts.Token), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(cts.Token), Times.Once);
    }

    [Fact]
    public async Task SyncAsync_FromAfterTo_ThrowsArgumentException()
    {
        // Arrange
        var act = () => CreateService().SyncAsync(To, From, CancellationToken.None);

        // Act
        var exception = await Assert.ThrowsAsync<ArgumentException>(act);

        // Assert
        Assert.Equal("from", exception.ParamName);
        _provider.Verify(p => p.GetAccountsAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}
