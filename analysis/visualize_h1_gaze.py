# -*- coding: utf-8 -*-
"""Cross-cultural gaze-allocation visualization: grouped bar chart of d_c across four groups x culture paragraphs (* marks own-culture paragraphs).

Input: features/reading_culture_density.csv + participants.csv
Output: report/h1_cross_cultural_gaze.png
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
GROUPS = ["CHN", "GBR", "ID", "MYS"]
CULTURES = ["CN", "UK", "MY", "ID"]
SELF = {"CHN": "CN", "GBR": "UK", "ID": "ID", "MYS": "MY"}


def main():
    dens = pd.read_csv(os.path.join(BASE, "features", "reading_culture_density.csv"), encoding="utf-8-sig")
    part = pd.read_csv(os.path.join(BASE, "Raw_data1", "participants.csv"), encoding="utf-8-sig")[["participantID", "cultureGroup"]]
    m = dens.merge(part, on="participantID")

    pivot = m.pivot_table(index="cultureGroup", columns="culture", values="d_c", aggfunc="mean")
    pivot = pivot.reindex(columns=CULTURES + ["General"])

    x = np.arange(len(CULTURES))
    width = 0.19
    fig, ax = plt.subplots(figsize=(8.2, 5.2))
    for i, g in enumerate(GROUPS):
        vals = [pivot.loc[g, c] for c in CULTURES]
        ax.bar(x + (i - 1.5) * width, vals, width, label=g,
               color=GROUP_COLORS[g], edgecolor="white", linewidth=0.6, zorder=3)

    # add an asterisk to own-culture paragraphs
    for i, g in enumerate(GROUPS):
        self_idx = CULTURES.index(SELF[g])
        ax.text(x[self_idx] + (i - 1.5) * width, -0.03, "*", ha="center", va="top",
                fontsize=13, color="#555555")

    ax.set_xticks(x)
    ax.set_xticklabels(CULTURES)
    ax.set_xlabel("Cultural paragraph ( * = own culture )")
    ax.set_ylabel("Per-word fixation density ($d_c$)")
    ax.set_ylim(0, 1.35)
    ax.set_title("Cross-cultural gaze allocation during reading")
    ax.legend(frameon=False, loc="upper center", bbox_to_anchor=(0.5, -0.12), ncol=4)
    ax.grid(axis="y", color="#eeeeee", zorder=0)
    for s in ["top", "right"]:
        ax.spines[s].set_visible(False)
    plt.tight_layout()
    plt.savefig(os.path.join(OUT, "h1_cross_cultural_gaze.png"), dpi=200, bbox_inches="tight")
    plt.close()

    print("已输出:", os.path.join(OUT, "h1_cross_cultural_gaze.png"))
    print("各文化段落平均 d_c（四组）:")
    for c in CULTURES + ["General"]:
        print(f"  {c}: " + ", ".join(f"{g}={pivot.loc[g, c]:.3f}" for g in GROUPS))


if __name__ == "__main__":
    main()
