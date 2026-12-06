using BlindSpend.Api.Contracts;
using BlindSpend.Api.Controllers;
using BlindSpend.Application.Assistant;
using BlindSpend.Application.Categorisation;
using BlindSpend.Application.Persistence;
using BlindSpend.Application.Privacy;
using BlindSpend.Domain.Categories;
using BlindSpend.Infrastructure.Ai;
using BlindSpend.UnitTests.TestDoubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BlindSpend.UnitTests.Api.Controllers;

public class QuestionsControllerTests
{
    private static QuestionsController CreateController(IChatClient chatClient)
    {
        var categorisationData = new Mock<ICategorisationDataRepository>();
        categorisationData
            .Setup(r => r.LoadAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CategorisationData([new Category("Restaurants")], [], []));

        var time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
        var logger = new TransparencyLogger(new Mock<IAiExchangeLogRepository>().Object, new Mock<IUnitOfWork>().Object, time);
        var assistant = new AssistantService(
            new PrivacyFilter(chatClient, logger, time, NullLogger<PrivacyFilter>.Instance),
            new BudgetFunctions(categorisationData.Object, new Mock<IBudgetQueries>().Object),
            categorisationData.Object);

        return new QuestionsController(assistant);
    }

    [Fact]
    public async Task Ask_ModelAnswers_ReturnsOkWithAnswerAndLogIds()
    {
        // Arrange
        var controller = CreateController(new FakeChatClient().RespondsWith("About 310 €."));

        // Act
        var response = await controller.Ask(new AskQuestionRequest("Restaurants this month?"), CancellationToken.None);

        // Assert
        var ok = Assert.IsType<OkObjectResult>(response.Result);
        var body = Assert.IsType<AskQuestionResponse>(ok.Value);
        Assert.Equal("About 310 €.", body.Answer);
        Assert.Single(body.TransparencyLogIds);
    }

    [Fact]
    public void AskQuestionRequest_Validation_IsDeclaredOnTheConstructorParameter()
    {
        // Arrange: on a record, MVC only accepts validation attributes on the constructor parameter
        // and throws at runtime if they are on the property (found by a live test).
        var parameter = typeof(AskQuestionRequest).GetConstructors().Single().GetParameters().Single();

        // Act
        var length = parameter.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.StringLengthAttribute), false)
            .Cast<System.ComponentModel.DataAnnotations.StringLengthAttribute>().SingleOrDefault();
        var propertyAttributes = typeof(AskQuestionRequest).GetProperty(nameof(AskQuestionRequest.Question))!
            .GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.ValidationAttribute), false);

        // Assert
        Assert.NotNull(length);
        Assert.Equal(AssistantService.MaxQuestionLength, length.MaximumLength);
        Assert.Empty(propertyAttributes);
    }

    [Fact]
    public async Task Ask_NoAiConfigured_Returns503()
    {
        // Arrange
        var controller = CreateController(new UnavailableChatClient());

        // Act
        var response = await controller.Ask(new AskQuestionRequest("Restaurants this month?"), CancellationToken.None);

        // Assert
        var result = Assert.IsType<ObjectResult>(response.Result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, result.StatusCode);
        Assert.IsType<ProblemDetails>(result.Value);
    }
}
