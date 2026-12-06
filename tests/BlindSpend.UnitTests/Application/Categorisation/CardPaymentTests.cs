using BlindSpend.Application.Categorisation;
using static BlindSpend.UnitTests.Application.Categorisation.CategorisationTestData;

namespace BlindSpend.UnitTests.Application.Categorisation;

public class CardPaymentTests
{
    [Theory]
    [InlineData("CB SQ *MARCHE BIO 20/11", null)]       // French card prefix
    [InlineData("  cb paypal *onlineshop 01/12", null)] // case and spaces
    [InlineData("SUMUP *CAFE DU PORT", "5814")]         // MCC set by the card network
    public void Is_CardPayment_ReturnsTrue(string rawLabel, string? mcc)
    {
        // Act & Assert
        Assert.True(CardPayment.Is(Transaction(rawLabel, mcc)));
    }

    [Theory]
    [InlineData("VIR SEPA JEAN DUPONT")]          // a transfer: the "merchant" is a person
    [InlineData("PRLV SEPA LOYER SCI DUPONT")]    // a direct debit to a private landlord
    [InlineData("VIR INSTANTANE DE MARIE MARTIN")]
    [InlineData("CBX LIMITED SUBSCRIPTION")]      // starts with "CB" but is not the card prefix
    public void Is_NotACardPayment_ReturnsFalse(string rawLabel)
    {
        // Act & Assert
        Assert.False(CardPayment.Is(Transaction(rawLabel)));
    }
}
