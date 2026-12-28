# -*- coding: utf-8 -*-
"""Data-quality visualization: horizontal bar chart of each participant's reading engagement (inAOI ratio), colored by cultural group.

Input: Raw_data1/eye_reading.csv + reading_summary.csv + participants.csv
Output: report/data_quality.png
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

GROUP_COLORS = {"CHN": "#0072B2", "GBR": "#D55E00", "ID": "#009E73", "MYS": "#CC79A7"}


def main():
    eye = pd.read_csv(os.path.join(BASE, "Raw_data1", "eye_reading.csv"), encoding="utf-8-sig")
    part = pd.read_csv(os.path.join(BASE, "Raw_data1", "participants.csv"), encoding="utf-8-sig")[["participantID", "cultureGroup"]]

    rows = []
    for pid, g in eye.groupby("participantID"):
        pid = str(pid)
        valid = g[(g["gazeLocalX"] != -9999) & (g["gazeLocalY"] != -9999)]
        inaoi = valid["inAOI"].astype(str).str.lower().map({"true": 1, "false": 0}).mean()
        rows.append({"participantID": pid, "inAOI": float(inaoi)})
    dq = pd.DataFrame(rows).merge(part, on="participantID")
    dq = dq.sort_values("inAOI").reset_index(drop=True)

    fig, ax = plt.subplots(figsize=(7, 6.2))
    colors = [GROUP_COLORS[g] for g in dq["cultureGroup"]]
    y = np.arange(len(dq))
    ax.barh(y, dq["inAOI"], color=colors, edgecolor="white", linewidth=0.6, zorder=3)
    ax.set_yticks(y)
    ax.set_yticklabels(dq["participantID"], fontsize=9)
    ax.set_xlabel("Proportion of reading frames inside a paragraph AOI")
    ax.set_title("Reading engagement by participant")
    ax.axvline(0.5, color="#999999", lw=1, ls="--")
    ax.text(0.5, len(dq) - 0.5, " 0.5 threshold", va="top", fontsize=8, color="#555555")

    # legend (by group)
    from matplotlib.patches import Patch
    handles = [Patch(color=GROUP_COLORS[g], label=g) for g in ["CHN", "GBR", "ID", "MYS"]]
    ax.legend(handles=handles, frameon=False, loc="lower right")

    ax.set_xlim(0, 1.05)
    ax.grid(axis="x", color="#eeeeee", zorder=0)
    for s in ["top", "right"]:
        ax.spines[s].set_visible(False)
    plt.tight_layout()
    plt.savefig(os.path.join(OUT, "data_quality.png"), dpi=200)
    plt.close()

    print("已输出:", os.path.join(OUT, "data_quality.png"))


if __name__ == "__main__":
    main()
