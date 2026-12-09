namespace Obol.WebApi.Features.Insights.Models.DTOs;

/// <summary>Insights › Risk: how risky the portfolio has been over the last year, and other ways to split it.</summary>
public sealed class RiskDTO
{
    /// <summary>Gets or sets the account currency.</summary>
    public string Currency { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether there are numbers to show.</summary>
    public bool Available { get; set; }

    /// <summary>Gets or sets why there are none (service off, too little history…).</summary>
    public string? Message { get; set; }

    /// <summary>Gets or sets the first day measured.</summary>
    public DateOnly? From { get; set; }

    /// <summary>Gets or sets the last day measured.</summary>
    public DateOnly? To { get; set; }

    /// <summary>Gets or sets how many days were measured.</summary>
    public int Days { get; set; }

    /// <summary>Gets or sets the positions left out for lack of price history.</summary>
    public List<string> Dropped { get; set; } = [];

    /// <summary>Gets or sets the portfolio as it is today.</summary>
    public RiskMeasuresDTO? Current { get; set; }

    /// <summary>Gets or sets each position's weight and its share of the risk, the biggest risk first.</summary>
    public List<RiskContributionDTO> Contributions { get; set; } = [];

    /// <summary>Gets or sets other ways to split the same positions, measured over the same days.</summary>
    public List<RiskAlternativeDTO> Alternatives { get; set; } = [];
}

/// <summary>The risk numbers of a portfolio (fractions: 0.12 = 12%).</summary>
public sealed class RiskMeasuresDTO
{
    /// <summary>Gets or sets the average yearly return.</summary>
    public decimal? AnnualReturn { get; set; }

    /// <summary>Gets or sets the yearly volatility (standard deviation).</summary>
    public decimal? Volatility { get; set; }

    /// <summary>Gets or sets the worst fall from a peak (negative).</summary>
    public decimal? MaxDrawdown { get; set; }

    /// <summary>Gets or sets the yearly Sharpe ratio (no risk-free rate).</summary>
    public decimal? Sharpe { get; set; }

    /// <summary>Gets or sets the average of the worst 5% of days (negative).</summary>
    public decimal? Cvar95 { get; set; }
}

/// <summary>A position's weight against its share of the portfolio's risk.</summary>
public sealed class RiskContributionDTO
{
    /// <summary>Gets or sets the symbol.</summary>
    public string Symbol { get; set; } = string.Empty;

    /// <summary>Gets or sets the instrument's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets its weight among the positions measured.</summary>
    public decimal Weight { get; set; }

    /// <summary>Gets or sets its share of the portfolio's volatility.</summary>
    public decimal Risk { get; set; }
}

/// <summary>Another way to split the same positions.</summary>
public sealed class RiskAlternativeDTO
{
    /// <summary>Gets or sets the key: equal, min-cvar or hrp.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Gets or sets the name shown.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Gets or sets its numbers over the same days.</summary>
    public RiskMeasuresDTO Measures { get; set; } = new();

    /// <summary>Gets or sets the weights it would use.</summary>
    public List<RiskWeightDTO> Weights { get; set; } = [];
}

/// <summary>A symbol and its weight.</summary>
public sealed class RiskWeightDTO
{
    /// <summary>Gets or sets the symbol.</summary>
    public string Symbol { get; set; } = string.Empty;

    /// <summary>Gets or sets the weight.</summary>
    public decimal Weight { get; set; }
}
