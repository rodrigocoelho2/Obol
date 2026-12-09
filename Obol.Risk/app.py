"""Obol.Risk: the numbers behind Insights > Risk, worked out with skfolio.

The WebApi sends the daily prices of the positions held today (already in the account currency) and their weights;
this service answers with the portfolio's risk, how much of it each position brings, and what other ways of splitting
the same positions would have done over the same days. It keeps nothing and reaches nothing: prices in, numbers out.
Not financial advice: the alternatives are fitted on the same days they are measured on, so they flatter themselves.
"""

from __future__ import annotations

import math

import numpy as np
import pandas as pd
from fastapi import FastAPI, HTTPException
from pydantic import BaseModel, Field
from skfolio import Portfolio, RiskMeasure
from skfolio.optimization import EqualWeighted, HierarchicalRiskParity, MeanRisk, ObjectiveFunction
from skfolio.preprocessing import prices_to_returns

# Fewer days than this and the numbers say more about noise than about the portfolio.
MIN_DAYS = 60
MAX_ASSETS = 200

app = FastAPI(title="Obol.Risk", version="1.0.0")


class RiskRequest(BaseModel):
    """The positions held today and their daily prices in the account currency."""

    symbols: list[str] = Field(min_length=1, max_length=MAX_ASSETS)
    weights: list[float]
    days: list[str] = Field(min_length=2)
    prices: list[list[float | None]]  # one row per day, one column per symbol


def _num(value: float) -> float | None:
    """A finite float rounded for JSON, or None."""
    value = float(value)
    return round(value, 6) if math.isfinite(value) else None


def _measures(portfolio: Portfolio) -> dict:
    return {
        "annualReturn": _num(portfolio.annualized_mean),
        "volatility": _num(portfolio.annualized_standard_deviation),
        "maxDrawdown": _num(-portfolio.max_drawdown),
        "sharpe": _num(portfolio.annualized_sharpe_ratio),
        "cvar95": _num(-portfolio.cvar),
    }


def analyse(request: RiskRequest) -> dict:
    """Works out the risk of the portfolio as it is, each position's share of it, and the alternatives."""
    n = len(request.symbols)
    if len(request.weights) != n:
        raise ValueError("There must be one weight per symbol.")
    if len(request.prices) != len(request.days) or any(len(row) != n for row in request.prices):
        raise ValueError("Prices must have one row per day and one column per symbol.")

    frame = pd.DataFrame(request.prices, index=pd.to_datetime(request.days), columns=request.symbols, dtype="float64")
    # A position with too little price history is set aside (and named), so it can't empty every other day.
    frame = frame.sort_index().ffill()
    frame = frame.loc[:, frame.notna().sum(axis=0) >= MIN_DAYS]
    frame = frame.dropna(axis=0, how="any")
    frame = frame.loc[:, (frame > 0).all(axis=0)]
    kept = list(frame.columns)
    result: dict = {"days": int(len(frame)), "symbols": kept, "dropped": [s for s in request.symbols if s not in kept]}
    if len(frame) < MIN_DAYS or not kept:
        result["available"] = False
        result["reason"] = f"Needs at least {MIN_DAYS} days of prices for the positions held; found {len(frame)}."
        return result

    weights = np.array([request.weights[request.symbols.index(s)] for s in kept], dtype="float64")
    weights = np.clip(weights, 0, None)
    if weights.sum() <= 0:
        raise ValueError("The weights add up to nothing.")
    weights = weights / weights.sum()

    returns = prices_to_returns(frame)
    current = Portfolio(returns, weights=weights)
    contribution = np.asarray(current.contribution(measure=RiskMeasure.STANDARD_DEVIATION), dtype="float64")
    total = contribution.sum()
    shares = contribution / total if total > 0 else np.zeros_like(contribution)

    result.update({
        "available": True,
        "from": frame.index[0].date().isoformat(),
        "to": frame.index[-1].date().isoformat(),
        "current": _measures(current),
        "contributions": [
            {"symbol": s, "weight": _num(w), "risk": _num(r)} for s, w, r in zip(kept, weights, shares)
        ],
        "alternatives": [],
    })

    if len(kept) >= 2:
        models = [
            ("equal", "Equal weight", EqualWeighted()),
            ("min-cvar", "Min CVaR", MeanRisk(risk_measure=RiskMeasure.CVAR, objective_function=ObjectiveFunction.MINIMIZE_RISK)),
            ("hrp", "Risk parity (HRP)", HierarchicalRiskParity()),
        ]
        for key, label, model in models:
            try:
                fitted = model.fit(returns).predict(returns)
            except Exception:  # an optimiser that can't solve these days is left out, not fatal
                continue
            result["alternatives"].append({
                "key": key,
                "label": label,
                **_measures(fitted),
                "weights": [{"symbol": s, "weight": _num(w)} for s, w in zip(kept, fitted.weights)],
            })
    return result


@app.get("/health")
def health() -> dict:
    return {"status": "ok"}


@app.post("/risk")
def risk(request: RiskRequest) -> dict:
    try:
        return analyse(request)
    except ValueError as error:
        raise HTTPException(status_code=400, detail=str(error)) from error
