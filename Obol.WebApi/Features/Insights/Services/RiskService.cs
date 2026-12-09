using System.Globalization;
using System.Text.Json;
using Obol.Library.Enums;
using Obol.Library.Services;
using Obol.WebApi.Extensions.Globalization;
using Obol.WebApi.Features.Insights.Models.DTOs;
using Obol.WebApi.Features.Portfolio.Services;

namespace Obol.WebApi.Features.Insights.Services;

/// <summary>
/// Insights › Risk: the positions held today, measured over the last year with Obol.Risk (skfolio).
/// </summary>
internal interface IRiskService
{
    /// <summary>How risky the portfolio has been, each position's share of it, and other ways to split it.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The risk.</returns>
    Task<ServiceApiResponse<RiskDTO>> RiskAsync(string userId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Builds the daily prices of the positions held today (in the account currency, weekdays of the last year) and asks
/// Obol.Risk for the numbers. When the service is off or doesn't answer, the screen says so instead of failing.
/// </summary>
/// <param name="loader">Loads an account.</param>
/// <param name="client">Obol.Risk.</param>
/// <param name="globalizationHelper">Messages.</param>
/// <param name="logger">Logger.</param>
internal sealed class RiskService(PortfolioLoader loader, IRiskClient client, IGlobalizationHelper globalizationHelper, ILogger<RiskService> logger) : IRiskService
{
    /// <inheritdoc />
    public async Task<ServiceApiResponse<RiskDTO>> RiskAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParse(userId, out var id))
        {
            return ServiceApiResponse<RiskDTO>.NotFound(await globalizationHelper.TranslateAsync(nameof(TranslationKeys.NoRecordsFound), userId ?? string.Empty));
        }

        var data = await loader.LoadAsync(id);
        var result = new RiskDTO { Currency = data.Currency };
        if (!client.Enabled)
        {
            result.Message = "The risk service is off. Set Obol__RiskUrl (the risk container in docker-compose.yml) to turn it on.";
            return ServiceApiResponse<RiskDTO>.Success(result);
        }

        var (request, names) = Build(data);
        if (request.Symbols.Count == 0)
        {
            result.Message = "No positions with a price history yet.";
            return ServiceApiResponse<RiskDTO>.Success(result);
        }

        RiskAnswer answer;
        try
        {
            answer = await client.AnalyseAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(exception, "Obol.Risk didn't answer");
            result.Message = "The risk service didn't answer. Check that the obol-risk container is running.";
            return ServiceApiResponse<RiskDTO>.Success(result);
        }

        return ServiceApiResponse<RiskDTO>.Success(Map(answer, names, result));
    }

    /// <summary>
    /// The request for Obol.Risk: every position held today with a price history, its weight by value, and its price
    /// on each weekday of the last year in the account currency (null before its first known price).
    /// </summary>
    /// <param name="data">The account.</param>
    /// <returns>The request, and each symbol's instrument name.</returns>
    internal static (RiskRequest Request, Dictionary<string, string> Names) Build(PortfolioData data)
    {
        var request = new RiskRequest();
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var positions = PortfolioMath.Positions(data).Where(static position => position.Value > 0).ToList();
        var invested = positions.Sum(static position => position.Value);
        if (invested <= 0)
        {
            return (request, names);
        }

        var days = new List<DateOnly>();
        for (var day = data.Today.AddYears(-1); day <= data.Today; day = day.AddDays(1))
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                days.Add(day);
            }
        }

        var columns = new List<double?[]>();
        foreach (var position in positions)
        {
            var instrument = position.Instrument;
            var series = data.Prices.Series(instrument.InstrumentID);
            if (series.Count == 0)
            {
                continue;
            }

            var first = series[0].Key;
            var column = days.Select(day => day < first
                ? (double?)null
                : data.Prices.PriceOn(instrument.InstrumentID, day) is { } price
                    ? (double?)(double)(price * data.Prices.FxOn(instrument.Currency, day))
                    : (double?)null).ToArray();

            var symbol = string.IsNullOrWhiteSpace(instrument.DisplaySymbol) ? instrument.Ticker : instrument.DisplaySymbol;
            if (names.ContainsKey(symbol))
            {
                symbol = $"{symbol} ({instrument.InstrumentID.ToString(CultureInfo.InvariantCulture)})";
            }

            names[symbol] = instrument.Name;
            request.Symbols.Add(symbol);
            request.Weights.Add((double)(position.Value / invested));
            columns.Add(column);
        }

        request.Days = days.Select(static day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();
        for (var row = 0; row < days.Count; row++)
        {
            request.Prices.Add(columns.Select(column => column[row]).ToList());
        }

        return (request, names);
    }

    /// <summary>Turns Obol.Risk's answer into the screen's data.</summary>
    /// <param name="answer">The answer.</param>
    /// <param name="names">Each symbol's instrument name.</param>
    /// <param name="result">The screen's data so far.</param>
    /// <returns>The screen's data.</returns>
    internal static RiskDTO Map(RiskAnswer answer, IReadOnlyDictionary<string, string> names, RiskDTO result)
    {
        result.Days = answer.Days;
        result.Dropped = answer.Dropped.Select(symbol => names.TryGetValue(symbol, out var name) ? name : symbol).ToList();
        if (!answer.Available || answer.Current is null)
        {
            result.Message = answer.Reason ?? "Not enough price history yet.";
            return result;
        }

        result.Available = true;
        result.From = Day(answer.From);
        result.To = Day(answer.To);
        result.Current = Measures(answer.Current);
        result.Contributions = answer.Contributions
            .Select(contribution => new RiskContributionDTO
            {
                Symbol = contribution.Symbol,
                Name = names.TryGetValue(contribution.Symbol, out var name) ? name : contribution.Symbol,
                Weight = Number(contribution.Weight) ?? 0m,
                Risk = Number(contribution.Risk) ?? 0m,
            })
            .OrderByDescending(static contribution => contribution.Risk)
            .ToList();
        result.Alternatives = answer.Alternatives.Select(static alternative => new RiskAlternativeDTO
        {
            Key = alternative.Key,
            Label = alternative.Label,
            Measures = Measures(alternative),
            Weights = alternative.Weights
                .Select(static weight => new RiskWeightDTO { Symbol = weight.Symbol, Weight = Number(weight.Weight) ?? 0m })
                .OrderByDescending(static weight => weight.Weight)
                .ToList(),
        }).ToList();
        return result;
    }

    private static RiskMeasuresDTO Measures(RiskAnswerMeasures measures) => new()
    {
        AnnualReturn = Number(measures.AnnualReturn),
        Volatility = Number(measures.Volatility),
        MaxDrawdown = Number(measures.MaxDrawdown),
        Sharpe = Number(measures.Sharpe),
        Cvar95 = Number(measures.Cvar95),
    };

    private static decimal? Number(double? value) =>
        value is { } number && double.IsFinite(number) && Math.Abs(number) < 1e12 ? Math.Round((decimal)number, 6) : null;

    private static DateOnly? Day(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
}
