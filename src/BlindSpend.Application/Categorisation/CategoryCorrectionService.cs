using BlindSpend.Application.Persistence;
using BlindSpend.Domain.Categories;

namespace BlindSpend.Application.Categorisation;

// The user corrects a transaction's category:
// 1. the category becomes User, which is final;
// 2. a rule is created (or updated) from the label, so the same merchant is recognised next time;
// 3. transactions guessed by a weaker level (ML.NET, AI) or by a rule are re-checked against the rules:
//    a user rule ranks above ML.NET and the AI in the chain, so it now wins;
// 4. the chain runs again, so similar uncategorised transactions benefit right away.
public class CategoryCorrectionService(
    ITransactionRepository transactions,
    ICategoryRepository categories,
    ICategoryRuleRepository rules,
    ICategorisationDataRepository categorisationData,
    IUnitOfWork unitOfWork,
    CategorisationService categorisation)
{
    // Rule-based categories are included: when a rule changes category, its transactions follow it.
    private static readonly CategorySource[] Reconsidered = [CategorySource.Rule, CategorySource.ML, CategorySource.AI];

    public async Task<CategoryCorrectionResult> CorrectAsync(
        Guid transactionId, Guid categoryId, CancellationToken cancellationToken)
    {
        var transaction = await transactions.GetByIdAsync(transactionId, cancellationToken);
        if (transaction is null)
        {
            return CategoryCorrectionResult.TransactionNotFound;
        }

        if (!await categories.ExistsAsync(categoryId, cancellationToken))
        {
            return CategoryCorrectionResult.CategoryNotFound;
        }

        transaction.SetUserCategory(categoryId);

        var ruleCreated = false;
        CategoryRule? rule = null;
        var pattern = RulePattern.From(transaction.RawLabel, transaction.Merchant);
        if (pattern is not null)
        {
            rule = await rules.GetByPatternAsync(pattern, cancellationToken);
            if (rule is null)
            {
                rule = new CategoryRule(pattern, categoryId);
                rules.Add(rule);
                ruleCreated = true;
            }
            else
            {
                rule.ChangeCategory(categoryId);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        var recategorised = rule is null ? 0 : await ApplyRulesToGuessesAsync(rule, cancellationToken);
        var rerun = await categorisation.CategoriseAsync(cancellationToken);

        return new CategoryCorrectionResult(
            CorrectionOutcome.Corrected, ruleCreated, recategorised + rerun.TransactionsCategorised);
    }

    // Transactions the new rule matches are re-evaluated with all the rules (the longest pattern wins).
    private async Task<int> ApplyRulesToGuessesAsync(CategoryRule rule, CancellationToken cancellationToken)
    {
        var candidates = await transactions.GetByCategorySourcesAsync(Reconsidered, cancellationToken);
        var data = await categorisationData.LoadAsync(cancellationToken);
        var ruleStep = new RuleStep();

        var changed = 0;
        foreach (var candidate in candidates.Where(t => rule.Matches(t.RawLabel)))
        {
            var categoryId = ruleStep.FindCategory(candidate, data);
            if (categoryId is null
                || (candidate.CategoryId == categoryId && candidate.CategorySource == CategorySource.Rule))
            {
                continue;
            }

            candidate.AssignCategory(categoryId.Value, CategorySource.Rule);
            changed++;
        }

        if (changed > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return changed;
    }
}
