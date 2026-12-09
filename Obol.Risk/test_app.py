"""Run with: python -m pytest Obol.Risk (or python Obol.Risk/test_app.py)."""

import numpy as np
from fastapi.testclient import TestClient

from app import MIN_DAYS, app

client = TestClient(app)


def _request(days: int = 260):
    rng = np.random.default_rng(7)
    steps = rng.normal(0.0004, [0.01, 0.02, 0.004], (days, 3))
    prices = (100 * np.exp(np.cumsum(steps, axis=0))).round(4).tolist()
    import pandas as pd
    dates = [d.date().isoformat() for d in pd.bdate_range("2025-12-01", periods=days)]
    return {"symbols": ["VWCE", "NVDA", "AGGH"], "weights": [0.55, 0.2, 0.25], "days": dates, "prices": prices}


def test_health():
    assert client.get("/health").json() == {"status": "ok"}


def test_risk_has_measures_contributions_and_alternatives():
    body = client.post("/risk", json=_request()).json()
    assert body["available"] is True
    assert body["current"]["volatility"] > 0
    assert body["current"]["maxDrawdown"] <= 0
    assert abs(sum(c["risk"] for c in body["contributions"]) - 1) < 1e-6
    assert {a["key"] for a in body["alternatives"]} == {"equal", "min-cvar", "hrp"}
    for alternative in body["alternatives"]:
        assert abs(sum(w["weight"] for w in alternative["weights"]) - 1) < 1e-4


def test_too_few_days_is_not_an_error():
    body = client.post("/risk", json=_request(MIN_DAYS - 10)).json()
    assert body["available"] is False


def test_a_symbol_without_prices_is_dropped():
    request = _request()
    for row in request["prices"]:
        row[1] = None
    body = client.post("/risk", json=request).json()
    assert body["dropped"] == ["NVDA"]
    assert body["available"] is True


def test_mismatched_weights_are_rejected():
    request = _request()
    request["weights"] = [1.0]
    assert client.post("/risk", json=request).status_code == 400


if __name__ == "__main__":
    for name, test in list(globals().items()):
        if name.startswith("test_"):
            test()
            print("ok", name)
