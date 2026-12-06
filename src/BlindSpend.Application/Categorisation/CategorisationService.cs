using BlindSpend.Application.Persistence;
using BlindSpend.Domain.Categories;
using BlindSpend.Domain.Transactions;

namespace BlindSpend.Application.Categorisation;

// Runs the categorisation chain on every uncategorised transaction: the first level that answers wins.
public class CategorisationService(
    ITransactionRepository transactions,
    ICategorisationDataRepository categorisationData,
    ICategoryClassifier classifier,
    IAiCategorySuggester aiSuggester,
    IUnitOfWork unitOfWork)
{
    // Keeps a sync fast: other merchants are tried on the next run.
    public const int MaxAiMerchantsPerRun = 20;

    // Levels 1 to 4, in order: aggregator -> MCC -> user rules -> ML.NET.
    private readonly IReadOnlyList<ICategorisationStep> _chain =
    [
        new ProviderCategoryStep(),
        new MccStep(),
        new RuleStep(),
        new MlStep(classifier),
    ];

    public async Task<CategorisationResult> CategoriseAsync(CancellationToken cancellationToken)
    {
        var uncategorised = await transactions.GetUncategorisedAsync(cancellationToken);

        if (uncategorised.Count > 0)
        {
            var data = await categorisationData.LoadAsync(cancellationToken);

            // Retrained on every run, so the latest user corrections are taken into account.
            var trainingSet = await transactions.GetTrainingSetAsync(cancellationToken);
            classifier.Train(trainingSet.Select(TrainingExample.From).ToList());

            foreach (var transaction in uncategorised)
            {
                foreach (var step in _chain)
                {
                    var categoryId = step.FindCategory(transaction, data);
                    if (categoryId is not null)
                    {
                        transaction.AssignCategory(categoryId.Value, step.Source);
                        break;
                    }
                }
            }

            await AskAiAsync(uncategorised, data.Categories, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        var categorised = uncategorised.Count(t => t.CategorySource is not null);
        return new CategorisationResult(categorised, uncategorised.Count - categorised);
    }

    // Level 5, last resort: the AI gets the merchant name alone, once per merchant.
    // Only card payments with a merchant name are sent: never a transfer or a direct debit.
    private async Task AskAiAsync(
        IReadOnlyList<Transaction> transactions, IReadOnlyList<Category> categories, CancellationToken cancellationToken)
    {
        var byMerchant = transactions
            .Where(t => t.CategorySource is null && !string.IsNullOrWhiteSpace(t.Merchant) && CardPayment.Is(t))
            .GroupBy(t => t.Merchant!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Take(MaxAiMerchantsPerRun);

        foreach (var merchant in byMerchant)
        {
            var categoryId = await aiSuggester.SuggestCategoryAsync(merchant.Key, categories, cancellationToken);
            if (categoryId is null)
            {
                continue;
            }

            foreach (var transaction in merchant)
            {
                transaction.AssignCategory(categoryId.Value, CategorySource.AI);
            }
        }
    }
}
