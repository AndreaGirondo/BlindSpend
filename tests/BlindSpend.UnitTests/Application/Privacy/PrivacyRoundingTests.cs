using BlindSpend.Application.Privacy;

namespace BlindSpend.UnitTests.Application.Privacy;

public class PrivacyRoundingTests
{
    [Theory]
    [InlineData("0", "0")]
    [InlineData("2.40", "0")]          // below 100: nearest 5
    [InlineData("2.50", "5")]
    [InlineData("47.60", "50")]
    [InlineData("97.49", "95")]
    [InlineData("312.40", "310")]      // 100 to 999: nearest 10
    [InlineData("315.00", "320")]
    [InlineData("999.99", "1000")]
    [InlineData("1098.27", "1100")]    // 1 000 and above: nearest 50
    [InlineData("2850.00", "2850")]
    [InlineData("-312.40", "-310")]    // sign kept
    public void Round_Amount_RoundsToTheStepOfItsMagnitude(string amountText, string expectedText)
    {
        // Arrange
        var amount = decimal.Parse(amountText, System.Globalization.CultureInfo.InvariantCulture);
        var expected = decimal.Parse(expectedText, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var rounded = PrivacyRounding.Round(amount);

        // Assert
        Assert.Equal(expected, rounded);
    }

    [Theory]
    [InlineData("312.40")]
    [InlineData("47.63")]
    [InlineData("1234.56")]
    public void Round_AnyAmount_NeverReturnsTheExactCents(string amountText)
    {
        // Arrange
        var amount = decimal.Parse(amountText, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var rounded = PrivacyRounding.Round(amount);

        // Assert: the exact figure cannot be recovered from what the AI sees.
        Assert.NotEqual(amount, rounded);
        Assert.Equal(decimal.Truncate(rounded), rounded);
    }

    [Theory]
    [InlineData("4.88", "10")]
    [InlineData("10.00", "25")]        // strictly above: never equal to the amount
    [InlineData("34.51", "50")]
    [InlineData("112.48", "250")]
    [InlineData("2850.00", "5000")]
    [InlineData("23000.00", "30000")]  // beyond the last bound: next ten thousand
    [InlineData("-34.51", "50")]       // a bound is always positive
    public void UpperBound_Amount_ReturnsTheNextBoundAbove(string amountText, string expectedText)
    {
        // Arrange
        var amount = decimal.Parse(amountText, System.Globalization.CultureInfo.InvariantCulture);
        var expected = decimal.Parse(expectedText, System.Globalization.CultureInfo.InvariantCulture);

        // Act
        var bound = PrivacyRounding.UpperBound(amount);

        // Assert
        Assert.Equal(expected, bound);
    }
}
