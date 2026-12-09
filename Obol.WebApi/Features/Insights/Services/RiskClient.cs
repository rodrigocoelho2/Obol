using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Obol.WebApi.Features.Insights.Services;

/// <summary>Asks Obol.Risk (the skfolio service next to the WebApi) for the numbers of Insights › Risk.</summary>
internal interface IRiskClient
{
    /// <summary>Gets a value indicating whether the service's address is set (Obol:RiskUrl).</summary>
    bool Enabled { get; }

    /// <summary>Sends the prices and weights, and gets the numbers back.</summary>
    /// <param name="request">The positions, their weights and their daily prices.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The answer.</returns>
    Task<RiskAnswer> AnalyseAsync(RiskRequest request, CancellationToken cancellationToken);
}

/// <summary>Calls POST {RiskUrl}/risk.</summary>
/// <param name="httpClientFactory">Makes the HTTP clients.</param>
/// <param name="options">The options (the service's address).</param>
internal sealed class RiskClient(IHttpClientFactory httpClientFactory, IOptions<ObolOptions> options) : IRiskClient
{
    /// <summary>The name of the HTTP client.</summary>
    public const string HttpClientName = "obol-risk";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <inheritdoc />
    public bool Enabled => Uri.TryCreate(options.Value.RiskUrl, UriKind.Absolute, out _);

    /// <inheritdoc />
    public async Task<RiskAnswer> AnalyseAsync(RiskRequest request, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(HttpClientName);
        var url = new Uri(new Uri(options.Value.RiskUrl.TrimEnd('/') + "/"), "risk");
        using var response = await client.PostAsJsonAsync(url, request, Json, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RiskAnswer>(Json, cancellationToken)
            ?? throw new JsonException("Obol.Risk sent an empty answer.");
    }
}

/// <summary>What Obol.Risk is sent: one row of prices per day, one column per symbol, in the account currency.</summary>
internal sealed class RiskRequest
{
    /// <summary>Gets or sets the symbols.</summary>
    public List<string> Symbols { get; set; } = [];

    /// <summary>Gets or sets the weights, in the same order.</summary>
    public List<double> Weights { get; set; } = [];

    /// <summary>Gets or sets the days (yyyy-MM-dd).</summary>
    public List<string> Days { get; set; } = [];

    /// <summary>Gets or sets the prices (null: none known yet that day).</summary>
    public List<List<double?>> Prices { get; set; } = [];
}

/// <summary>What Obol.Risk answers.</summary>
internal sealed class RiskAnswer
{
    /// <summary>Gets or sets the days measured.</summary>
    public int Days { get; set; }

    /// <summary>Gets or sets the symbols measured.</summary>
    public List<string> Symbols { get; set; } = [];

    /// <summary>Gets or sets the symbols left out.</summary>
    public List<string> Dropped { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether there are numbers.</summary>
    public bool Available { get; set; }

    /// <summary>Gets or sets why not.</summary>
    public string? Reason { get; set; }

    /// <summary>Gets or sets the first day measured.</summary>
    public string? From { get; set; }

    /// <summary>Gets or sets the last day measured.</summary>
    public string? To { get; set; }

    /// <summary>Gets or sets the portfolio as it is.</summary>
    public RiskAnswerMeasures? Current { get; set; }

    /// <summary>Gets or sets each symbol's weight and share of the risk.</summary>
    public List<RiskAnswerContribution> Contributions { get; set; } = [];

    /// <summary>Gets or sets the other ways to split it.</summary>
    public List<RiskAnswerAlternative> Alternatives { get; set; } = [];
}

/// <summary>The numbers of a portfolio, as Obol.Risk sends them.</summary>
internal class RiskAnswerMeasures
{
    /// <summary>Gets or sets the average yearly return.</summary>
    public double? AnnualReturn { get; set; }

    /// <summary>Gets or sets the yearly volatility.</summary>
    public double? Volatility { get; set; }

    /// <summary>Gets or sets the worst fall from a peak.</summary>
    public double? MaxDrawdown { get; set; }

    /// <summary>Gets or sets the Sharpe ratio.</summary>
    public double? Sharpe { get; set; }

    /// <summary>Gets or sets the CVaR at 95%.</summary>
    public double? Cvar95 { get; set; }
}

/// <summary>A symbol's weight and share of the risk.</summary>
internal sealed class RiskAnswerContribution
{
    /// <summary>Gets or sets the symbol.</summary>
    public string Symbol { get; set; } = string.Empty;

    /// <summary>Gets or sets the weight.</summary>
    public double? Weight { get; set; }

    /// <summary>Gets or sets the share of the risk.</summary>
    public double? Risk { get; set; }
}

/// <summary>Another way to split the positions, with its numbers and weights.</summary>
internal sealed class RiskAnswerAlternative : RiskAnswerMeasures
{
    /// <summary>Gets or sets the key.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Gets or sets the name.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Gets or sets the weights.</summary>
    public List<RiskAnswerContribution> Weights { get; set; } = [];
}
