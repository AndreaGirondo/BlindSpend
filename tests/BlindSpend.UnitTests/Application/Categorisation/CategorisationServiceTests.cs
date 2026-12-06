using BlindSpend.Application.Categorisation;
using BlindSpend.Application.Persistence;
using BlindSpend.Domain.Categories;
using BlindSpend.Domain.Transactions;
using Moq;
using static BlindSpend.UnitTests.Application.Categorisation.CategorisationTestData;

namespace BlindSpend.UnitTests.Application.Categorisation;

public class CategorisationServiceTests
{
    private readonly List<Transaction> _uncategorised = [];
    private readonly List<Transaction> _trainingSet = [];
    private CategorisationData _data = Data();

    private readonly Mock<ITransactionRepository> _transactions = new();
    private readonly Mock<ICategorisationDataRepository> _categorisationData = new();
    private readonly Mock<ICategoryClassifier> _classifier = new();
    private readonly Mock<IAiCategorySuggester> _ai = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    public CategorisationServiceTests()
    {
        _transactions.Setup(r => r.GetUncategorisedAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _uncategorised);
        _transactions.Setup(r => r.GetTrainingSetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _trainingSet);
        _categorisationData.Setup(r => r.LoadAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _data);
        _ai.Setup(a => a.SuggestCategoryAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<Category>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid?)null);
    }

    private Task<CategorisationResult> CategoriseAsync(CancellationToken cancellationToken = default) =>
        new CategorisationService(_transactions.Object, _categorisationData.Object, _classifier.Object, _ai.Object, _unitOfWork.Object)
            .CategoriseAsync(cancellationToken);

    private void AiSuggests(string merchant, Guid categoryId) =>
        _ai.Setup(a => a.SuggestCategoryAsync(merchant, It.IsAny<IReadOnlyList<Category>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(categoryId);

    private void ClassifierPredicts(Guid categoryId, float confidence) =>
        _classifier
            .Setup(c => c.Predict(It.IsAny<Transaction>()))
            .Returns(new CategoryPrediction(categoryId, confidence));

    private Transaction Uncategorised(
        string rawLabel = "CB SOMEWHERE 20/11", string? mcc = null, string? providerCategory = null, string? merchant = null)
    {
        var transaction = Transaction(rawLabel, mcc, providerCategory, merchant);
        _uncategorised.Add(transaction);
        return transaction;
    }

    // ---- Chain order: the first level that answers wins ----

    [Fact]
    public async Task CategoriseAsync_ProviderCategoryAvailable_WinsOverMccAndRules()
    {
        // Arrange: all three levels could answer, each with a different category.
        _data = Data(
            mccMappings: [new MccMapping("5812", Restaurants.Id)],
            rules: [new CategoryRule("CARREFOUR", Housing.Id)]);
        var transaction = Uncategorised("CB CARREFOUR 20/11", mcc: "5812", providerCategory: "Groceries");

        // Act
        await CategoriseAsync();

        // Assert
        Assert.Equal(Groceries.Id, transaction.CategoryId);
        Assert.Equal(CategorySource.Provider, transaction.CategorySource);
    }

    [Fact]
    public async Task CategoriseAsync_NoProviderCategory_MccWinsOverRules()
    {
        // Arrange
        _data = Data(
            mccMappings: [new MccMapping("5812", Restaurants.Id)],
            rules: [new CategoryRule("CARREFOUR", Housing.Id)]);
        var transaction = Uncategorised("CB CARREFOUR 20/11", mcc: "5812");

        // Act
        await CategoriseAsync();

        // Assert
        Assert.Equal(Restaurants.Id, transaction.CategoryId);
        Assert.Equal(CategorySource.Mcc, transaction.CategorySource);
    }

    [Fact]
    public async Task CategoriseAsync_OnlyRuleMatches_UsesRule()
    {
        // Arrange
        _data = Data(rules: [new CategoryRule("LOYER", Housing.Id)]);
        var transaction = Uncategorised("PRLV SEPA LOYER SCI DUPONT");

        // Act
        await CategoriseAsync();

        // Assert
        Assert.Equal(Housing.Id, transaction.CategoryId);
        Assert.Equal(CategorySource.Rule, transaction.CategorySource);
    }

    [Fact]
    public async Task CategoriseAsync_UnknownProviderCategory_FallsThroughToNextLevel()
    {
        // Arrange
        _data = Data(mccMappings: [new MccMapping("5411", Groceries.Id)]);
        var transaction = Uncategorised(mcc: "5411", providerCategory: "SomethingWeDoNotHave");

        // Act
        await CategoriseAsync();

        // Assert
        Assert.Equal(CategorySource.Mcc, transaction.CategorySource);
    }

    [Fact]
    public async Task CategoriseAsync_NoLevelAnswers_LeavesTransactionUncategorised()
    {
        // Arrange: no rule matches and the classifier has no prediction (left for the AI model, level 5).
        var transaction = Uncategorised("CB SQ *MARCHE BIO 20/11");

        // Act
        await CategoriseAsync();

        // Assert
        Assert.Null(transaction.CategoryId);
        Assert.Null(transaction.CategorySource);
    }

    // ---- Result, saving, cancellation ----

    [Fact]
    public async Task CategoriseAsync_MixedTransactions_ReturnsCounts()
    {
        // Arrange
        _data = Data(mccMappings: [new MccMapping("5411", Groceries.Id)]);
        Uncategorised(providerCategory: "Restaurants");
        Uncategorised(mcc: "5411");
        Uncategorised("CB UNKNOWN SHOP");

        // Act
        var result = await CategoriseAsync();

        // Assert
        Assert.Equal(new CategorisationResult(TransactionsCategorised: 2, StillUncategorised: 1), result);
    }

    [Fact]
    public async Task CategoriseAsync_NothingToCategorise_ReturnsZeros()
    {
        // Act
        var result = await CategoriseAsync();

        // Assert
        Assert.Equal(new CategorisationResult(0, 0), result);
    }

    [Fact]
    public async Task CategoriseAsync_Always_SavesOnceWithTheGivenToken()
    {
        // Arrange
        Uncategorised(providerCategory: "Groceries");
        using var cts = new CancellationTokenSource();

        // Act
        await CategoriseAsync(cts.Token);

        // Assert
        _categorisationData.Verify(r => r.LoadAsync(cts.Token), Times.Once);
        _transactions.Verify(r => r.GetUncategorisedAsync(cts.Token), Times.Once);
        _unitOfWork.Verify(u => u.SaveChangesAsync(cts.Token), Times.Once);
    }

    // ---- Level 4: ML.NET ----

    [Fact]
    public async Task CategoriseAsync_NoRuleButConfidentPrediction_UsesMl()
    {
        // Arrange
        ClassifierPredicts(Groceries.Id, confidence: 0.92f);
        var transaction = Uncategorised("CB SQ *MARCHE BIO 20/11");

        // Act
        await CategoriseAsync();

        // Assert
        Assert.Equal(Groceries.Id, transaction.CategoryId);
        Assert.Equal(CategorySource.ML, transaction.CategorySource);
    }

    [Fact]
    public async Task CategoriseAsync_RuleMatches_WinsOverMl()
    {
        // Arrange
        _data = Data(rules: [new CategoryRule("MARCHE BIO", Housing.Id)]);
        ClassifierPredicts(Groceries.Id, confidence: 0.99f);
        var transaction = Uncategorised("CB SQ *MARCHE BIO 20/11");

        // Act
        await CategoriseAsync();

        // Assert: ML is only asked when levels 1 to 3 cannot decide.
        Assert.Equal(CategorySource.Rule, transaction.CategorySource);
        _classifier.Verify(c => c.Predict(It.IsAny<Transaction>()), Times.Never);
    }

    [Fact]
    public async Task CategoriseAsync_LowConfidencePrediction_LeavesTransactionUncategorised()
    {
        // Arrange
        ClassifierPredicts(Groceries.Id, confidence: 0.40f);
        var transaction = Uncategorised("CB SQ *MARCHE BIO 20/11");

        // Act
        var result = await CategoriseAsync();

        // Assert
        Assert.Null(transaction.CategorySource);
        Assert.Equal(new CategorisationResult(0, 1), result);
    }

    [Fact]
    public async Task CategoriseAsync_UncategorisedTransactions_TrainsOnTrustedTransactionsFirst()
    {
        // Arrange
        var corrected = Transaction("CB SQ *MARCHE BIO 13/11");
        corrected.SetUserCategory(Groceries.Id);
        _trainingSet.Add(corrected);
        Uncategorised("CB SQ *MARCHE BIO 20/11");
        IReadOnlyList<TrainingExample>? trainedWith = null;
        _classifier
            .Setup(c => c.Train(It.IsAny<IReadOnlyList<TrainingExample>>()))
            .Callback<IReadOnlyList<TrainingExample>>(examples => trainedWith = examples);

        // Act
        await CategoriseAsync();

        // Assert: user corrections feed the model before it predicts.
        Assert.NotNull(trainedWith);
        var example = Assert.Single(trainedWith);
        Assert.Equal(Groceries.Id, example.CategoryId);
        Assert.Equal("CB SQ *MARCHE BIO 13/11", example.RawLabel);
    }

    [Fact]
    public async Task CategoriseAsync_NothingToCategorise_DoesNotTrain()
    {
        // Act
        await CategoriseAsync();

        // Assert: training costs time, skip it when there is nothing to predict.
        _classifier.Verify(c => c.Train(It.IsAny<IReadOnlyList<TrainingExample>>()), Times.Never);
    }

    // ---- Level 5: AI model, merchant name only ----

    [Fact]
    public async Task CategoriseAsync_AiKnowsTheMerchant_AssignsAiCategory()
    {
        // Arrange
        AiSuggests("Marche Bio", Groceries.Id);
        var transaction = Uncategorised("CB SQ *MARCHE BIO 20/11", merchant: "Marche Bio");

        // Act
        await CategoriseAsync();

        // Assert
        Assert.Equal(Groceries.Id, transaction.CategoryId);
        Assert.Equal(CategorySource.AI, transaction.CategorySource);
    }

    [Fact]
    public async Task CategoriseAsync_SameMerchantSeveralTimes_AsksTheAiOnceAndCategorisesAll()
    {
        // Arrange
        AiSuggests("Marche Bio", Groceries.Id);
        var first = Uncategorised("CB SQ *MARCHE BIO 20/11", merchant: "Marche Bio");
        var second = Uncategorised("CB SQ *MARCHE BIO 27/11", merchant: "  marche bio ");

        // Act
        await CategoriseAsync();

        // Assert
        _ai.Verify(a => a.SuggestCategoryAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<Category>>(), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal(CategorySource.AI, first.CategorySource);
        Assert.Equal(CategorySource.AI, second.CategorySource);
    }

    [Fact]
    public async Task CategoriseAsync_NoMerchantName_IsNeverSentToTheAi()
    {
        // Arrange: a private landlord has no merchant name; the label would reveal a person's name.
        Uncategorised("PRLV SEPA LOYER SCI DUPONT", merchant: null);

        // Act
        await CategoriseAsync();

        // Assert
        _ai.Verify(a => a.SuggestCategoryAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<Category>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("VIR SEPA JEAN DUPONT", "Jean Dupont")]                 // transfer to a friend
    [InlineData("PRLV SEPA LOYER SCI DUPONT", "SCI Dupont")]           // direct debit to a landlord
    public async Task CategoriseAsync_TransferOrDirectDebitWithAMerchantName_IsNeverSentToTheAi(string rawLabel, string merchant)
    {
        // Arrange: for these, the bank's "merchant" can be a person's name.
        Uncategorised(rawLabel, merchant: merchant);

        // Act
        await CategoriseAsync();

        // Assert
        _ai.Verify(a => a.SuggestCategoryAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<Category>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CategoriseAsync_EarlierLevelAnswers_IsNotSentToTheAi()
    {
        // Arrange
        Uncategorised("CB CARREFOUR 20/11", providerCategory: "Groceries", merchant: "Carrefour");

        // Act
        await CategoriseAsync();

        // Assert: the AI is the last resort.
        _ai.Verify(a => a.SuggestCategoryAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<Category>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CategoriseAsync_Always_SendsTheMerchantNameAloneToTheAi()
    {
        // Arrange
        Uncategorised("CB SQ *MARCHE BIO 20/11", merchant: "Marche Bio");

        // Act
        await CategoriseAsync();

        // Assert: the only transaction data in the call is the trimmed merchant name.
        _ai.Verify(a => a.SuggestCategoryAsync("Marche Bio", It.IsAny<IReadOnlyList<Category>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CategoriseAsync_AiDoesNotKnow_LeavesTransactionUncategorised()
    {
        // Arrange
        var transaction = Uncategorised("CB SQ *MARCHE BIO 20/11", merchant: "Marche Bio");

        // Act
        var result = await CategoriseAsync();

        // Assert
        Assert.Null(transaction.CategorySource);
        Assert.Equal(new CategorisationResult(0, 1), result);
    }

    [Fact]
    public async Task CategoriseAsync_ManyUnknownMerchants_AsksTheAiAtMostTheLimitPerRun()
    {
        // Arrange
        for (var i = 0; i < CategorisationService.MaxAiMerchantsPerRun + 5; i++)
        {
            Uncategorised($"CB SHOP {i} 20/11", merchant: $"Shop {i}");
        }

        // Act
        await CategoriseAsync();

        // Assert: keeps a sync fast; the others are tried on the next run.
        _ai.Verify(
            a => a.SuggestCategoryAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<Category>>(), It.IsAny<CancellationToken>()),
            Times.Exactly(CategorisationService.MaxAiMerchantsPerRun));
    }
}
