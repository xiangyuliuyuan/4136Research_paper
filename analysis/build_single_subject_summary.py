# -*- coding: utf-8 -*-
"""Step 7: consolidate all scene features, build a single-participant (wide-format) comprehensive summary, and provide a reusable attention-covariate function.

Output features/single_subject_summary.csv: one row per participant, containing:
  basic information, SART raw metrics, Stroop ΔRT, per-document eye-movement features for Scene 4,
  per-query retrieval/fixation features for Scene 5, retrieval evaluation summary (baseline vs boost), and attention indices.

Attention covariates:
  - Stroop: stroop_index_raw = -interferenceRT (larger ΔRT means stronger interference, negated so higher is better), computable for a single participant;
  - The SART composite index requires z-standardization across multiple participants (N>=2); for a single participant sart_index_z is NaN and only raw components are output.
"""
import os
import sys

import numpy as np
import pandas as pd

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
CLEAN = os.path.join(BASE, "cleaned_data")
FEAT = os.path.join(BASE, "features")
METRICS = os.path.join(BASE, "metrics")
OUT_PATH = os.path.join(FEAT, "single_subject_summary.csv")


def _z(s):
    """Robust z-standardization: N<2 or std=0 returns NaN / 0 respectively, avoiding (x-mean)/0 contaminating the composite index."""
    s = pd.Series(s, dtype=float).reset_index(drop=True)
    if len(s) < 2:
        return pd.Series(np.nan, index=s.index)
    sd = float(s.std(ddof=0))
    if sd == 0 or np.isnan(sd):
        return pd.Series(0.0, index=s.index)
    return (s - s.mean()) / sd


def compute_stroop_index(stroop):
    """Return a copy with columns stroop_index_raw (always computable) and stroop_index_z (when N>=2)."""
    df = stroop.copy()
    df["stroop_index_raw"] = -df["interferenceRT"].astype(float)
    df["stroop_index_z"] = -_z(df["interferenceRT"])
    return df


def compute_sart_index(sart):
    """SART composite index: higher noGoCorrectRate is better; lower goRTMean / goRTCV / omission / commission is better.
    Component z-scores are combined by sign (z-scores are dimensionless and can be summed across components). N<2 -> NaN."""
    df = sart.copy()
    df["noGoCorrectRate"] = df["noGoCorrectCount"].astype(float) / df["noGoCount"]
    df["sart_index_z"] = (_z(df["noGoCorrectRate"])
                          - _z(df["goReactionTimeMean"])
                          - _z(df["goReactionTimeCV"])
                          - _z(df["goOmissionCount"])
                          - _z(df["noGoCommissionCount"]))
    return df


def main():
    participants = pd.read_csv(os.path.join(CLEAN, "participants.csv"), encoding="utf-8-sig")
    participants["age_z"] = _z(participants["age"].astype(float)).values  # whole-sample age z-standardization
    sart = pd.read_csv(os.path.join(CLEAN, "sart_summary.csv"), encoding="utf-8-sig")
    stroop = pd.read_csv(os.path.join(CLEAN, "stroop_summary.csv"), encoding="utf-8-sig")
    reading = pd.read_csv(os.path.join(FEAT, "reading_gaze_features.csv"), encoding="utf-8-sig")
    search_aoi = pd.read_csv(os.path.join(FEAT, "search_aoi_features.csv"), encoding="utf-8-sig")
    queries = pd.read_csv(os.path.join(CLEAN, "search_queries.csv"), encoding="utf-8-sig")
    judgments = pd.read_csv(os.path.join(CLEAN, "search_results_judgments.csv"), encoding="utf-8-sig")
    ret_part = pd.read_csv(os.path.join(METRICS, "retrieval_participant_summary.csv"), encoding="utf-8-sig")

    # Attention indices
    sart = compute_sart_index(sart)
    stroop = compute_stroop_index(stroop)

    # Scene 5 per query: queryDuration + correct judgment count + total entry fixation
    search_query = queries[["participantID", "queryId", "queryDuration"]].copy()
    jc = judgments.groupby(["participantID", "queryId"]).agg(
        judgmentCorrectCount=("judgmentCorrect", lambda s: int(s.astype(bool).sum()))
    ).reset_index()
    fa = search_aoi.groupby(["participantID", "queryId"]).agg(
        entryFixationDuration_ms=("entryFixationDuration_ms", "sum"),
        entryFixationCount=("entryFixationCount", "sum"),
    ).reset_index()
    search_query = search_query.merge(jc, on=["participantID", "queryId"], how="left")
    search_query = search_query.merge(fa, on=["participantID", "queryId"], how="left")

    rows = []
    for _, p in participants.iterrows():
        pid = p["participantID"]
        row = {
            "participantID": pid,
            "cultureGroup": p["cultureGroup"],
            "age": p["age"],
            "age_z": p["age_z"],
            "educationLevel": p["educationLevel"],
            "vrExperience": p["vrExperience"],
            "englishProficiency": p["englishProficiency"],
        }

        # SART / Stroop
        s = sart[sart["participantID"] == pid]
        if not s.empty:
            s = s.iloc[0]
            row.update({
                "sart_noGoCount": int(s["noGoCount"]),
                "sart_noGoCorrectCount": int(s["noGoCorrectCount"]),
                "sart_noGoCorrectRate": round(float(s["noGoCorrectRate"]), 4),
                "sart_goRTMean": round(float(s["goReactionTimeMean"]), 2),
                "sart_goRTCV": round(float(s["goReactionTimeCV"]), 4),
                "sart_goOmissionCount": int(s["goOmissionCount"]),
                "sart_noGoCommissionCount": int(s["noGoCommissionCount"]),
                "sart_index_z": round(float(s["sart_index_z"]), 4) if not pd.isna(s["sart_index_z"]) else np.nan,
            })
        st = stroop[stroop["participantID"] == pid]
        if not st.empty:
            st = st.iloc[0]
            row.update({
                "stroop_congruentRTMean": round(float(st["congruentRTMean"]), 2),
                "stroop_incongruentRTMean": round(float(st["incongruentRTMean"]), 2),
                "stroop_interferenceRT": round(float(st["interferenceRT"]), 2),
                "stroop_accuracyRate": round(float(st["accuracyRate"]), 4),
                "stroop_index_raw": round(float(st["stroop_index_raw"]), 4),
                "stroop_index_z": round(float(st["stroop_index_z"]), 4) if not pd.isna(st["stroop_index_z"]) else np.nan,
            })

        # Scene 4: per-document features (wide format)
        r = reading[reading["participantID"] == pid]
        for _, rr in r.iterrows():
            d = rr["documentID"]
            row[f"read_{d}_T_total_sec"] = round(float(rr["T_total_sec"]), 3)
            row[f"read_{d}_N_fix"] = int(rr["N_fix"])
            row[f"read_{d}_R_reg"] = int(rr["R_reg"])
            row[f"read_{d}_reading_intensity"] = round(float(rr["reading_intensity"]), 4)
            row[f"read_{d}_reading_velocity"] = round(float(rr["reading_velocity"]), 3)

        # Scene 5: per-query features (wide format)
        sq = search_query[search_query["participantID"] == pid]
        for _, q in sq.iterrows():
            qid = q["queryId"]
            row[f"search_{qid}_queryDuration"] = round(float(q["queryDuration"]), 2)
            row[f"search_{qid}_judgmentCorrectCount"] = int(q["judgmentCorrectCount"])
            row[f"search_{qid}_entryFixationDuration_ms"] = round(float(q["entryFixationDuration_ms"]), 1)
            row[f"search_{qid}_entryFixationCount"] = int(q["entryFixationCount"])

        # Retrieval evaluation summary (each participant's own MRR/MAP/Hits@K)
        rp = ret_part[ret_part["participantID"] == pid]
        for _, m in rp.iterrows():
            label = "base" if m["method"] == "baseline" else "boost"
            row[f"ret_MRR_{label}"] = round(float(m["MRR"]), 4)
            row[f"ret_MAP_{label}"] = round(float(m["MAP"]), 4)
            row[f"ret_Hits1_{label}"] = round(float(m["Hits1"]), 4)
            row[f"ret_Hits3_{label}"] = round(float(m["Hits3"]), 4)
            row[f"ret_Hits5_{label}"] = round(float(m["Hits5"]), 4)

        rows.append(row)

    summary = pd.DataFrame(rows)
    os.makedirs(FEAT, exist_ok=True)
    summary.to_csv(OUT_PATH, index=False, encoding="utf-8-sig")
    print(f"已输出: {OUT_PATH}（{len(summary)} 行 × {summary.shape[1]} 列）\n")

    # Descriptive statistics (single participant: mean=single value, std meaningless -> NaN, range=[value,value])
    numeric = summary.select_dtypes(include=[np.number])
    desc = numeric.agg(["mean", "std", "min", "max", "count"]).T
    desc.columns = ["mean", "std", "min", "max", "count"]
    print("=== 关键变量描述性统计（单被试，std 无意义）===")
    keep = [c for c in numeric.columns if any(k in c for k in
            ["sart_", "stroop_", "reading_intensity", "reading_velocity", "queryDuration",
             "entryFixationDuration_ms", "ret_MRR", "ret_MAP"])]
    print(desc.loc[keep].round(3).to_string())
    print()

    print("=== 单行预览（关键字段）===")
    cols = ["participantID", "cultureGroup", "age", "vrExperience", "englishProficiency",
            "sart_noGoCorrectRate", "sart_goRTMean", "sart_goRTCV", "sart_goOmissionCount",
            "sart_noGoCommissionCount", "stroop_interferenceRT", "stroop_index_raw",
            "read_DOC001_reading_intensity", "read_DOC002_reading_intensity", "read_DOC003_reading_intensity",
            "ret_MRR_base", "ret_MRR_boost"]
    cols = [c for c in cols if c in summary.columns]
    print(summary[cols].to_string(index=False))


if __name__ == "__main__":
    main()
