# -*- coding: utf-8 -*-
"""Gaze re-ranking comparison visualization: bar chart of MRR/MAP for the BM25 baseline vs gaze re-ranking.

Input: metrics/retrieval_participant_summary.csv
Output: report/h3_boost_null.png
"""
import os
import sys

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
import pandas as pd

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
OUT = os.path.join(BASE, "report")
os.makedirs(OUT, exist_ok=True)

BASE_COLOR = "#b0b0b0"   # gray: BM25 baseline
BOOST_COLOR = "#D55E00"  # orange: gaze re-ranking


def main():
    df = pd.read_csv(os.path.join(BASE, "metrics", "retrieval_participant_summary.csv"), encoding="utf-8-sig")

    def mean(col, method):
        return df[df["method"] == method][col].mean()

    metrics = ["MRR", "MAP"]
    base_vals = [mean(m, "baseline") for m in metrics]
    boost_vals = [mean(m, "boost") for m in metrics]

    x = np.arange(len(metrics))
    width = 0.34
    fig, ax = plt.subplots(figsize=(5.6, 4.6))
    ax.bar(x - width / 2, base_vals, width, label="BM25 baseline", color=BASE_COLOR,
           edgecolor="white", linewidth=0.6, zorder=3)
    ax.bar(x + width / 2, boost_vals, width, label="Gaze re-ranking", color=BOOST_COLOR,
           edgecolor="white", linewidth=0.6, zorder=3)

    for xi, b, bo in zip(x, base_vals, boost_vals):
        ax.text(xi - width / 2, b - 0.02, f"{b:.3f}", ha="center", va="top", fontsize=9, color="#333333")
        ax.text(xi + width / 2, bo - 0.02, f"{bo:.3f}", ha="center", va="top", fontsize=9, color="white")
        ax.annotate("", xy=(xi + width / 2, bo + 0.005), xytext=(xi + width / 2, b + 0.005),
                    arrowprops=dict(arrowstyle="-|>", color="#8c1f1f", lw=1.4))

    ax.set_xticks(x)
    ax.set_xticklabels(metrics)
    ax.set_ylabel("Score")
    ax.set_ylim(0, 0.9)
    ax.set_title("Gaze re-ranking vs. BM25 baseline")
    ax.legend(frameon=False, loc="upper center", bbox_to_anchor=(0.5, -0.12), ncol=2)
    ax.grid(axis="y", color="#eeeeee", zorder=0)
    for s in ["top", "right"]:
        ax.spines[s].set_visible(False)
    plt.tight_layout()
    plt.savefig(os.path.join(OUT, "h3_boost_null.png"), dpi=200, bbox_inches="tight")
    plt.close()

    print("已输出:", os.path.join(OUT, "h3_boost_null.png"))
    for m, b, bo in zip(metrics, base_vals, boost_vals):
        print(f"  {m}: baseline={b:.4f} -> boost={bo:.4f}  (Δ {bo-b:+.4f})")


if __name__ == "__main__":
    main()
