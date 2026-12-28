# -*- coding: utf-8 -*-
"""Personal-memory effect visualization: proportion judged relevant for read vs unread same-topic documents, split by query, annotated with the difference and significance.

Input: Raw_data1/search_results_judgments.csv
Output: report/h2_familiarity_effect.png
"""
import os
import sys

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
import pandas as pd
from scipy import stats

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
OUT = os.path.join(BASE, "report")
os.makedirs(OUT, exist_ok=True)

READ_COLOR = "#0072B2"    # blue: read
UNREAD_COLOR = "#b0b0b0"  # gray: unread same-topic


def sig(p):
    if p < 0.001:
        return "***"
    if p < 0.01:
        return "**"
    if p < 0.05:
        return "*"
    return "ns"


def main():
    jud = pd.read_csv(os.path.join(BASE, "Raw_data1", "search_results_judgments.csv"), encoding="utf-8-sig")
    j = jud[jud["participantJudgment"].isin([0, 1])].copy()

    queries = ["Q1", "Q2", "Q3"]
    read_rates, unread_rates, deltas, pvals = [], [], [], []
    for qid in queries:
        sub = j[j["queryId"] == qid]
        read = sub[sub["fromPersonalMemory"] & (sub["standardRelevance"] == 1)]
        unread = sub[(~sub["fromPersonalMemory"]) & (sub["standardRelevance"] == 1)]
        r = read["participantJudgment"].mean()
        u = unread["participantJudgment"].mean()
        tbl = [[read["participantJudgment"].sum(), len(read) - read["participantJudgment"].sum()],
               [unread["participantJudgment"].sum(), len(unread) - unread["participantJudgment"].sum()]]
        _, p, _, _ = stats.chi2_contingency(tbl, correction=False)
        read_rates.append(r * 100)
        unread_rates.append(u * 100)
        deltas.append((r - u) * 100)
        pvals.append(p)

    x = np.arange(len(queries))
    width = 0.34
    fig, ax = plt.subplots(figsize=(6.6, 4.8))
    ax.bar(x - width / 2, read_rates, width, label="Read documents", color=READ_COLOR,
           edgecolor="white", linewidth=0.6, zorder=3)
    ax.bar(x + width / 2, unread_rates, width, label="Unread same-topic documents",
           color=UNREAD_COLOR, edgecolor="white", linewidth=0.6, zorder=3)

    for xi, r, u, d, p in zip(x, read_rates, unread_rates, deltas, pvals):
        top = max(r, u)
        # put the value inside the bar, to avoid overlapping the annotation above
        ax.text(xi - width / 2, r - 5, f"{r:.1f}%", ha="center", va="top", fontsize=9, color="white")
        ax.text(xi + width / 2, u - 5, f"{u:.1f}%", ha="center", va="top", fontsize=9, color="#333333")
        # merge difference + significance into one line
        ax.plot([xi - width / 2, xi - width / 2, xi + width / 2, xi + width / 2],
                [top + 2, top + 6, top + 6, top + 2], color="#333333", lw=1)
        ax.text(xi, top + 8, f"Δ+{d:.1f}  p={p:.3f}", ha="center", va="bottom", fontsize=9, fontweight="bold")

    ax.set_xticks(x)
    ax.set_xticklabels(["Q1", "Q2", "Q3"])
    ax.set_xlabel("Query")
    ax.set_ylabel("Proportion judged relevant (%)")
    ax.set_ylim(0, 120)
    ax.set_title("Personal memory effect by query")
    ax.legend(frameon=False, loc="upper center", bbox_to_anchor=(0.5, -0.12), ncol=2)
    ax.grid(axis="y", color="#eeeeee", zorder=0)
    for s in ["top", "right"]:
        ax.spines[s].set_visible(False)
    plt.tight_layout()
    plt.savefig(os.path.join(OUT, "h2_familiarity_effect.png"), dpi=200, bbox_inches="tight")
    plt.close()

    print("已输出:", os.path.join(OUT, "h2_familiarity_effect.png"))
    for qid, r, u, d, p in zip(queries, read_rates, unread_rates, deltas, pvals):
        print(f"  {qid}: read={r:.1f}% unread={u:.1f}% Δ=+{d:.1f}pp p={p:.4f} {sig(p)}")


if __name__ == "__main__":
    main()
