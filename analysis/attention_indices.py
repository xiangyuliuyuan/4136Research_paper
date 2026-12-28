# -*- coding: utf-8 -*-
"""Step 8: whole-sample standardization of baseline attention covariates.

compute_standardized_indices(sart, stroop, participants):
  Apply z-standardization across all participants and output SART_index_z / Stroop_index_z / age_z and each component z-score.
  - N < 2: z is NaN (a single participant cannot estimate standard deviation).
  - Zero variance for a component across participants: z is 0 (no information; avoid (x-mean)/0 = NaN contaminating the composite index).

Output: features/attention_indices.csv (one row of covariates per participant).
"""
import os
import sys

import numpy as np
import pandas as pd

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
CLEAN = os.path.join(BASE, "cleaned_data")
OUT_PATH = os.path.join(BASE, "features", "attention_indices.csv")


def zscore(s):
    """Robust z-standardization: N<2 -> NaN; std=0 -> 0."""
    s = pd.Series(s, dtype=float).reset_index(drop=True)
    if len(s) < 2:
        return pd.Series(np.nan, index=s.index)
    sd = float(s.std(ddof=0))
    if sd == 0 or np.isnan(sd):
        return pd.Series(0.0, index=s.index)
    return (s - s.mean()) / sd


def compute_standardized_indices(sart, stroop, participants):
    s = sart.copy()
    st = stroop.copy()
    p = participants.copy()

    s["noGoCorrectRate"] = s["noGoCorrectCount"].astype(float) / s["noGoCount"]
    s["omissionRate"] = s["goOmissionCount"].astype(float) / s["goCount"]
    s["commissionRate"] = s["noGoCommissionCount"].astype(float) / s["noGoCount"]

    # SART composite index (higher is better): correct-inhibition rate +, RT mean / RT variability / omission / commission −
    s["SART_index_z"] = (zscore(s["noGoCorrectRate"])
                         - zscore(s["goReactionTimeMean"])
                         - zscore(s["goReactionTimeCV"])
                         - zscore(s["omissionRate"])
                         - zscore(s["commissionRate"]))

    # Stroop index: larger interference RT is worse, so negate it so that higher is better
    st["Stroop_index_raw"] = -st["interferenceRT"].astype(float)
    st["Stroop_index_z"] = -zscore(st["interferenceRT"])

    # Per-component z-scores (for interaction terms / diagnostics)
    s["noGoCorrectRate_z"] = zscore(s["noGoCorrectRate"])
    s["goRTMean_z"] = zscore(s["goReactionTimeMean"])
    s["goRTCV_z"] = zscore(s["goReactionTimeCV"])
    s["omission_z"] = zscore(s["omissionRate"])
    s["commission_z"] = zscore(s["commissionRate"])
    st["interferenceRT_z"] = zscore(st["interferenceRT"])

    # age_z
    p["age_z"] = zscore(p["age"])

    out = s[["participantID", "noGoCorrectRate", "SART_index_z", "noGoCorrectRate_z",
             "goRTMean_z", "goRTCV_z", "omission_z", "commission_z"]].merge(
        st[["participantID", "Stroop_index_raw", "Stroop_index_z", "interferenceRT_z"]],
        on="participantID", how="left",
    ).merge(p[["participantID", "age_z"]], on="participantID", how="left")
    return out


def main():
    sart = pd.read_csv(os.path.join(CLEAN, "sart_summary.csv"), encoding="utf-8-sig")
    stroop = pd.read_csv(os.path.join(CLEAN, "stroop_summary.csv"), encoding="utf-8-sig")
    participants = pd.read_csv(os.path.join(CLEAN, "participants.csv"), encoding="utf-8-sig")

    out = compute_standardized_indices(sart, stroop, participants)
    os.makedirs(os.path.dirname(OUT_PATH), exist_ok=True)
    out.to_csv(OUT_PATH, index=False, encoding="utf-8-sig")
    print(f"已输出: {OUT_PATH}\n")
    print(out.to_string(index=False))
    print("\n注：单被试（N=1）时 z 分数全为 NaN，属预期；多样本后自动计算全样本 z。")


if __name__ == "__main__":
    main()
