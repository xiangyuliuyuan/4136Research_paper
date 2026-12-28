# -*- coding: utf-8 -*-
"""Step 5: retrieval evaluation (MRR / MAP / Hits@1/3/5), multi-participant version.
Baseline: ascending by rank (original BM25 ordering, fixed).
gaze boost: re-ranked by finalScore descending.
Each "participant × query" is computed separately, then aggregated per participant and overall.

Input:
  cleaned_data/search_results_judgments.csv   (contains participantID, queryId, rank, standardRelevance, bm25Score)
  features/gaze_boost_scores.csv              (Step 4 output, contains participantID, finalScore)
Output:
  metrics/retrieval_metrics.csv                 (long format: RR/AP/Hits@K per participantID × queryId × method)
  metrics/retrieval_participant_summary.csv     (MRR/MAP/Hits@K summary per participant × method)
"""
import os
import sys

import pandas as pd

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
BASELINE = os.path.join(BASE, "cleaned_data", "search_results_judgments.csv")
BOOSTED = os.path.join(BASE, "features", "gaze_boost_scores.csv")
OUT_DIR = os.path.join(BASE, "metrics")

K_LIST = [1, 3, 5]


def rank_by(df, score_col):
    """Sort by score and return the re-ranked relevance list rel (1 relevant, 0 not relevant)."""
    if score_col == "rank":
        s = df.sort_values("rank", ascending=True).reset_index(drop=True)
    else:
        s = df.sort_values([score_col, "rank"], ascending=[False, True]).reset_index(drop=True)
    return s["standardRelevance"].astype(int).tolist()


def query_metrics(rel):
    """Compute RR, AP, Hits@K from the relevance list."""
    rr = 0.0
    for i, r in enumerate(rel, start=1):
        if r == 1:
            rr = 1.0 / i
            break

    num_rel = sum(rel)
    if num_rel == 0:
        ap = 0.0
    else:
        correct = 0
        ap_sum = 0.0
        for i, r in enumerate(rel, start=1):
            if r == 1:
                correct += 1
                ap_sum += correct / i
        ap = ap_sum / num_rel

    hits = {f"Hits@{K}": (1 if any(r == 1 for r in rel[:K]) else 0) for K in K_LIST}
    return {"RR": rr, "AP": ap, **hits}


def evaluate(df, score_col):
    """Return (per_query_df, participant_summary_df, overall_dict)."""
    rows = []
    for (pid, qid), group in df.groupby(["participantID", "queryId"]):
        m = query_metrics(rank_by(group, score_col))
        m["participantID"] = pid
        m["queryId"] = qid
        rows.append(m)

    per = pd.DataFrame(rows)[["participantID", "queryId", "RR", "AP"] + [f"Hits@{K}" for K in K_LIST]]
    part = per.groupby("participantID").agg(
        MRR=("RR", "mean"),
        MAP=("AP", "mean"),
        **{f"Hits{K}": (f"Hits@{K}", "mean") for K in K_LIST},
    ).reset_index()
    overall = {
        "MRR": per["RR"].mean(),
        "MAP": per["AP"].mean(),
        **{f"Hits@{K}": per[f"Hits@{K}"].mean() for K in K_LIST},
    }
    return per, part, overall


def main():
    baseline = pd.read_csv(BASELINE, encoding="utf-8-sig")
    boosted = pd.read_csv(BOOSTED, encoding="utf-8-sig")

    base_per, base_part, base_sum = evaluate(baseline, "rank")
    boost_per, boost_part, boost_sum = evaluate(boosted, "finalScore")

    print("=== 基线 BM25 每查询 ===")
    print(base_per.to_string(index=False))
    print("=== 基线每参与者汇总 ===")
    print(base_part.to_string(index=False))
    print("基线总体:", {k: round(v, 4) for k, v in base_sum.items()})
    print()

    print("=== BM25 + gaze boost 每查询 ===")
    print(boost_per.to_string(index=False))
    print("=== boost 每参与者汇总 ===")
    print(boost_part.to_string(index=False))
    print("boost 总体:", {k: round(v, 4) for k, v in boost_sum.items()})
    print()

    print("=== 总体对比 ===")
    for k in ["MRR", "MAP", "Hits@1", "Hits@3", "Hits@5"]:
        b, bo = base_sum[k], boost_sum[k]
        print(f"  {k}: {b:.4f} -> {bo:.4f}  (Δ {bo - b:+.4f})")

    os.makedirs(OUT_DIR, exist_ok=True)
    long_rows = []
    for per, method in [(base_per, "baseline"), (boost_per, "boost")]:
        for _, r in per.iterrows():
            long_rows.append({"method": method, **r.to_dict()})
    long_df = pd.DataFrame(long_rows)
    long_df.to_csv(os.path.join(OUT_DIR, "retrieval_metrics.csv"), index=False, encoding="utf-8-sig")

    part_rows = []
    for part, method in [(base_part, "baseline"), (boost_part, "boost")]:
        p = part.copy()
        p["method"] = method
        part_rows.append(p)
    part_df = pd.concat(part_rows, ignore_index=True)
    part_df.to_csv(os.path.join(OUT_DIR, "retrieval_participant_summary.csv"), index=False, encoding="utf-8-sig")

    print(f"\n已输出: {os.path.join(OUT_DIR, 'retrieval_metrics.csv')}")
    print(f"已输出: {os.path.join(OUT_DIR, 'retrieval_participant_summary.csv')}")


if __name__ == "__main__":
    main()
