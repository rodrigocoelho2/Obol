using Obol.WebApi.Features.Insights.Models.DTOs;
using Obol.WebApi.Features.Insights.Services;

namespace Obol.UnitTest.Insights;

/// <summary>
/// Insights › Risk on the WebApi side: what is sent to Obol.Risk and how its answer becomes the screen.
/// (The skfolio numbers themselves are tested in Obol.Risk/test_app.py.)
/// </summary>
public sealed class RiskTests
{
    [Fact]
    public async Task TheRequestHasOneRowPerWeekdayAndWeightsThatAddUp()
    {
        var app = new TestApp(demo: true);
        var userId = await app.CreateUserAsync("demo");
        var data = await app.Loader.LoadAsync(Guid.Parse(userId));

        var (request, names) = RiskService.Build(data);

        Assert.NotEmpty(request.Symbols);
        Assert.Equal(request.Symbols.Count, request.Weights.Count);
        Assert.Equal(request.Days.Count, request.Prices.Count);
        Assert.All(request.Prices, row => Assert.Equal(request.Symbols.Count, row.Count));
        Assert.InRange(request.Weights.Sum(), 0.999, 1.001);
        Assert.All(request.Symbols, symbol => Assert.True(names.ContainsKey(symbol)));
        Assert.DoesNotContain(request.Days, static day => DateOnly.Parse(day).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
    }

    [Fact]
    public void TheAnswerBecomesTheScreenWithTheBiggestRiskFirst()
    {
        var answer = new RiskAnswer
        {
            Available = true,
            Days = 250,
            From = "2025-12-09",
            To = "2026-12-09",
            Dropped = ["NEW"],
            Current = new RiskAnswerMeasures { Volatility = 0.142, MaxDrawdown = -0.186, Sharpe = 0.92, Cvar95 = -0.021, AnnualReturn = 0.08 },
            Contributions =
            [
                new RiskAnswerContribution { Symbol = "VWCE", Weight = 0.55, Risk = 0.61 },
                new RiskAnswerContribution { Symbol = "NVDA", Weight = 0.12, Risk = 0.27 },
                new RiskAnswerContribution { Symbol = "AGGH", Weight = 0.33, Risk = 0.12 },
            ],
            Alternatives =
            [
                new RiskAnswerAlternative
                {
                    Key = "hrp", Label = "Risk parity (HRP)", Volatility = 0.106, MaxDrawdown = -0.13, Sharpe = 0.8,
                    Weights = [new RiskAnswerContribution { Symbol = "AGGH", Weight = 0.7 }, new RiskAnswerContribution { Symbol = "VWCE", Weight = 0.3 }],
                },
            ],
        };
        var names = new Dictionary<string, string> { ["VWCE"] = "Vanguard FTSE All-World", ["NVDA"] = "NVIDIA", ["AGGH"] = "Global Aggregate Bond", ["NEW"] = "New listing" };

        var result = RiskService.Map(answer, names, new RiskDTO { Currency = "EUR" });

        Assert.True(result.Available);
        Assert.Equal(new DateOnly(2025, 12, 9), result.From);
        Assert.Equal(0.142m, result.Current!.Volatility);
        Assert.Equal(["VWCE", "NVDA", "AGGH"], result.Contributions.Select(static c => c.Symbol));
        Assert.Equal("NVIDIA", result.Contributions[1].Name);
        Assert.Equal(["New listing"], result.Dropped);
        Assert.Equal("AGGH", result.Alternatives.Single().Weights[0].Symbol);
    }

    [Fact]
    public void AnAnswerWithoutNumbersKeepsTheReason()
    {
        var answer = new RiskAnswer { Available = false, Days = 30, Reason = "Needs at least 60 days of prices." };

        var result = RiskService.Map(answer, new Dictionary<string, string>(), new RiskDTO { Currency = "EUR" });

        Assert.False(result.Available);
        Assert.Equal("Needs at least 60 days of prices.", result.Message);
    }
}
