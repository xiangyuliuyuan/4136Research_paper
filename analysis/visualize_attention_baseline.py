# -*- coding: utf-8 -*-
"""Cross-cultural visualization of the attention baseline (SART / Stroop): box plots by group.

Input: Raw_data1/sart_summary.csv + stroop_summary.csv + participants.csv
Output: report/attention_baseline.png
"""
import os
import sys

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import pandas as pd

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
OUT = os.path.join(BASE, "report")
os.makedirs(OUT, exist_ok=True)

GROUP_COLORS = {"CHN": "#0072B2", "GBR": "#D55E00", "ID": "#009E73", "MYS": "#CC79A7"}
GROUPS = ["CHN", "GBR", "ID", "MYS"]


def main():
    part = pd.read_csv(os.path.join(BASE, "Raw_data1", "participants.csv"), encoding="utf-8-sig")[["participantID", "cultureGroup"]]
    sart = pd.read_csv(os.path.join(BASE, "Raw_data1", "sart_summary.csv"), encoding="utf-8-sig")
    stroop = pd.read_csv(os.path.join(BASE, "Raw_data1", "stroop_summary.csv"), encoding="utf-8-sig")

    sart = sart.merge(part, on="participantID")
    stroop = stroop.merge(part, on="participantID")

    # SART no-go accuracy and Stroop interference score
    sart["noGoCorrectRate"] = sart["noGoCorrectCount"] / sart["noGoCount"]
    sart["group"] = pd.Categorical(sart["cultureGroup"], categories=GROUPS, ordered=True)
    stroop["group"] = pd.Categorical(stroop["cultureGroup"], categories=GROUPS, ordered=True)

    fig, axes = plt.subplots(1, 3, figsize=(12, 4.2))

    # SART no-go accuracy
    ax = axes[0]
    data = [sart[sart["group"] == g]["noGoCorrectRate"].dropna() for g in GROUPS]
    bp = ax.boxplot(data, patch_artist=True, widths=0.6)
    for patch, g in zip(bp["boxes"], GROUPS):
        patch.set_facecolor(GROUP_COLORS[g])
        patch.set_alpha(0.75)
    ax.set_xticklabels(GROUPS)
    ax.set_ylabel("SART no-go accuracy")
    ax.set_title("Sustained attention (inhibition)")
    for s in ["top", "right"]:
        ax.spines[s].set_visible(False)
    ax.grid(axis="y", color="#eeeeee", zorder=0)

    # SART go RT
    ax = axes[1]
    data = [sart[sart["group"] == g]["goReactionTimeMean"].dropna() for g in GROUPS]
    bp = ax.boxplot(data, patch_artist=True, widths=0.6)
    for patch, g in zip(bp["boxes"], GROUPS):
        patch.set_facecolor(GROUP_COLORS[g])
        patch.set_alpha(0.75)
    ax.set_xticklabels(GROUPS)
    ax.set_ylabel("Go reaction time (ms)")
    ax.set_title("SART go RT")
    for s in ["top", "right"]:
        ax.spines[s].set_visible(False)
    ax.grid(axis="y", color="#eeeeee", zorder=0)

    # Stroop interference score
    ax = axes[2]
    data = [stroop[stroop["group"] == g]["interferenceRT"].dropna() for g in GROUPS]
    bp = ax.boxplot(data, patch_artist=True, widths=0.6)
    for patch, g in zip(bp["boxes"], GROUPS):
        patch.set_facecolor(GROUP_COLORS[g])
        patch.set_alpha(0.75)
    ax.set_xticklabels(GROUPS)
    ax.set_ylabel("Interference RT (ms)")
    ax.set_title("Stroop interference")
    ax.axhline(0, color="#999999", lw=0.8, ls="--")
    for s in ["top", "right"]:
        ax.spines[s].set_visible(False)
    ax.grid(axis="y", color="#eeeeee", zorder=0)

    fig.suptitle("Attention baselines across cultural groups", fontsize=13, y=1.02)
    plt.tight_layout()
    plt.savefig(os.path.join(OUT, "attention_baseline.png"), dpi=200, bbox_inches="tight")
    plt.close()

    print("已输出:", os.path.join(OUT, "attention_baseline.png"))


if __name__ == "__main__":
    main()
