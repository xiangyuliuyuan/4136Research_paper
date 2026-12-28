# -*- coding: utf-8 -*-
"""Personal-memory effect visualized by group: proportion judged relevant for read vs unread same-topic documents, annotated with the difference + p value.

Input: Raw_data1/search_results_judgments.csv + participants.csv
Output: report/h2_familiarity_by_group.png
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
GROUPS = ["CHN", "GBR", "ID", "MYS"]


def main():
    jud = pd.read_csv(os.path.join(BASE, "Raw_data1", "search_results_judgments.csv"), encoding="utf-8-sig")
    part = pd.read_csv(os.path.join(BASE, "Raw_data1", "participants.csv"), encoding="utf-8-sig")[["participantID", "cultureGroup"]]
    j = jud.merge(part, on="participantID")
    j = j[(j["participantJudgment"].isin([0, 1])) & (j["queryId"].isin(["Q1", "Q2"]))].copy()

    read_rates, unread_rates, deltas, pvals = [], [], [], []
    for g in GROUPS:
        sub = j[j["cultureGroup"] == g]
        read = sub[sub["fromPersonalMemory"]]["participantJudgment"]
        unread = sub[(~sub["fromPersonalMemory"]) & (sub["standardRelevance"] == 1)]["participantJudgment"]
        r = read.mean()
        u = unread.mean()
        tbl = [[read.sum(), len(read) - read.sum()],
               [unread.sum(), len(unread) - unread.sum()]]
        _, p, _, _ = stats.chi2_contingency(tbl, correction=False)
        read_rates.append(r * 100)
        unread_rates.append(u * 100)
        deltas.append((r - u) * 100)
        pvals.append(p)

    x = np.arange(len(GROUPS))
    width = 0.34
    fig, ax = plt.subplots(figsize=(6.6, 4.8))
    ax.bar(x - width / 2, read_rates, width, label="Read documents", color=READ_COLOR,
           edgecolor="white", linewidth=0.6, zorder=3)
    ax.bar(x + width / 2, unread_rates, width, label="Unread same-topic documents",
           color=UNREAD_COLOR, edgecolor="white", linewidth=0.6, zorder=3)

    for xi, r, u, d, p in zip(x, read_rates, unread_rates, deltas, pvals):
        top = max(r, u)
        # put the value inside the bar
        ax.text(xi - width / 2, r - 4, f"{r:.0f}%", ha="center", va="top", fontsize=9, color="white")
        ax.text(xi + width / 2, u - 4, f"{u:.0f}%", ha="center", va="top", fontsize=9, color="#333333")
        # merge difference + p value into one line
        ax.plot([xi - width / 2, xi - width / 2, xi + width / 2, xi + width / 2],
                [top + 2, top + 6, top + 6, top + 2], color="#333333", lw=1)
        ax.text(xi, top + 8, f"Δ+{d:.1f}  p={p:.3f}", ha="center", va="bottom", fontsize=9, fontweight="bold")

    ax.set_xticks(x)
    ax.set_xticklabels(GROUPS)
    ax.set_xlabel("Cultural group")
    ax.set_ylabel("Proportion judged relevant (%)")
    ax.set_ylim(0, 122)
    ax.set_title("Personal memory effect across cultural groups")
    ax.legend(frameon=False, loc="upper center", bbox_to_anchor=(0.5, -0.12), ncol=2)
    ax.grid(axis="y", color="#eeeeee", zorder=0)
    for s in ["top", "right"]:
        ax.spines[s].set_visible(False)
    plt.tight_layout()
    plt.savefig(os.path.join(OUT, "h2_familiarity_by_group.png"), dpi=200, bbox_inches="tight")
    plt.close()

    print("已输出:", os.path.join(OUT, "h2_familiarity_by_group.png"))
    for g, r, u, d, p in zip(GROUPS, read_rates, unread_rates, deltas, pvals):
        print(f"  {g}: read={r:.1f}% unread={u:.1f}% Δ=+{d:.1f} p={p:.3f}")


if __name__ == "__main__":
    main()
