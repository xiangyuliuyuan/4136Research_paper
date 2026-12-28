# -*- coding: utf-8 -*-
"""Step 8b: cross-cultural statistical tests (one-click runner).

Input: features/single_subject_summary.csv (already contains per-participant features + cultureGroup + SART/Stroop indices + retrieval metrics)
Output (report/):
  cultural_descriptive.csv   descriptive statistics by culture group (n / mean / std)
  cultural_group_tests.csv   between-group tests (ANOVA + Kruskal-Wallis)
  cultural_lmm.csv           LMM main effects + interactions (needs statsmodels; skipped if missing)

Conventions: z-standardization = global (SART_index_z / Stroop_index_z across the whole sample).
Note: when each group has <5 participants, the between-group tests and LMM are exploratory only; do not draw conclusions.
"""
import os
import sys
import warnings

import numpy as np
import pandas as pd
from scipy import stats

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
SUM_PATH = os.path.join(BASE, "features", "single_subject_summary.csv")
OUT_DIR = os.path.join(BASE, "report")

# key outcome variables (Y): Scene 4 reading / Scene 5 entry fixation / retrieval evaluation
KEY_Y = [
    "read_DOC001_reading_velocity", "read_DOC002_reading_velocity", "read_DOC003_reading_velocity",
    "read_DOC001_reading_intensity", "read_DOC002_reading_intensity", "read_DOC003_reading_intensity",
    "search_QA_entryFixationDuration_ms", "search_QB_entryFixationDuration_ms",
    "search_QC_entryFixationDuration_ms", "search_QD_entryFixationDuration_ms",
    "ret_MRR_base", "ret_MAP_base", "ret_MRR_boost", "ret_MAP_boost",
]
COVARIATES = ["SART_index_z", "Stroop_index_z", "age_z"]


def load():
    df = pd.read_csv(SUM_PATH, encoding="utf-8-sig")
    df["cultureGroup"] = df["cultureGroup"].astype(str)
    return df


def descriptive_by_culture(df, out_path):
    cols = KEY_Y + COVARIATES
    cols = [c for c in cols if c in df.columns]
    rows = []
    for cult, g in df.groupby("cultureGroup"):
        for c in cols:
            v = pd.to_numeric(g[c], errors="coerce")
            rows.append({"cultureGroup": cult, "variable": c, "n": int(v.notna().sum()),
                         "mean": round(v.mean(), 4), "std": round(v.std(ddof=1), 4)})
    out = pd.DataFrame(rows)
    os.makedirs(OUT_DIR, exist_ok=True)
    out.to_csv(out_path, index=False, encoding="utf-8-sig")
    return out


def group_tests(df, out_path):
    cultures = sorted(df["cultureGroup"].unique())
    cols = [c for c in KEY_Y if c in df.columns]
    rows = []
    for c in cols:
        groups = [pd.to_numeric(df[df["cultureGroup"] == cu][c], errors="coerce").dropna()
                  for cu in cultures]
        groups = [g for g in groups if len(g) >= 1]
        if len(groups) < 2:
            rows.append({"variable": c, "n_groups": len(groups),
                         "ANOVA_F": np.nan, "ANOVA_p": np.nan,
                         "KW_H": np.nan, "KW_p": np.nan, "note": "文化组<2，跳过"})
            continue
        all_vals = pd.concat(groups)
        if all_vals.nunique() <= 1:
            rows.append({"variable": c, "n_groups": len(groups),
                         "ANOVA_F": np.nan, "ANOVA_p": np.nan,
                         "KW_H": np.nan, "KW_p": np.nan,
                         "note": "全组恒等（无方差），无法检验"})
            continue
        try:
            f, p_a = stats.f_oneway(*groups)
            h, p_k = stats.kruskal(*groups)
        except ValueError:
            f = p_a = h = p_k = np.nan
        rows.append({"variable": c, "n_groups": len(groups),
                     "ANOVA_F": round(f, 3), "ANOVA_p": round(p_a, 4),
                     "KW_H": round(h, 3), "KW_p": round(p_k, 4),
                     "note": f"每组 n = {[len(g) for g in groups]}"})
    out = pd.DataFrame(rows)
    os.makedirs(OUT_DIR, exist_ok=True)
    out.to_csv(out_path, index=False, encoding="utf-8-sig")
    return out


def run_lmm(df, out_path):
    try:
        import statsmodels.formula.api as smf
    except ImportError:
        print("[LMM] statsmodels 未安装，跳过 LMM。安装：pip install statsmodels；"
              "或直接用 R 模板 analysis/lmer_templates.R。")
        return None

    cultures = sorted(df["cultureGroup"].unique())
    if len(cultures) < 2 or len(df) < 3:
        print(f"[LMM] 文化组={len(cultures)}、被试={len(df)}，不足以拟合，跳过。")
        return None

    rows = []
    for y in KEY_Y:
        if y not in df.columns:
            continue
        d = df[[y, "cultureGroup", "SART_index_z", "Stroop_index_z", "age_z", "participantID"]].dropna()
        if len(d) < 3:
            continue
        try:
            # main effects + interactions (cultureGroup expanded with *)
            m = smf.mixedlm(f"{y} ~ C(cultureGroup)*SART_index_z + C(cultureGroup)*Stroop_index_z + age_z",
                            d, groups=d["participantID"]).fit(reml=True)
            # keep only fixed-effect terms related to cultureGroup
            for term, val in m.params.items():
                if "cultureGroup" in term:
                    pval = m.pvalues.get(term, np.nan)
                    rows.append({"Y": y, "term": term, "coef": round(val, 4), "p": round(pval, 4)})
        except Exception as e:
            rows.append({"Y": y, "term": "FIT_ERROR", "coef": np.nan, "p": np.nan,
                         "note": str(e)[:80]})
    out = pd.DataFrame(rows)
    os.makedirs(OUT_DIR, exist_ok=True)
    out.to_csv(out_path, index=False, encoding="utf-8-sig")
    return out


def main():
    df = load()
    print(f"被试总数: {len(df)}，文化组: {sorted(df['cultureGroup'].unique())}")
    print(f"每组人数: {df.groupby('cultureGroup').size().to_dict()}\n")

    d = descriptive_by_culture(df, os.path.join(OUT_DIR, "cultural_descriptive.csv"))
    print("=== 按文化组描述统计（前 10 行预览）===")
    print(d.head(10).to_string(index=False))
    print(f"\n已输出: report/cultural_descriptive.csv\n")

    t = group_tests(df, os.path.join(OUT_DIR, "cultural_group_tests.csv"))
    print("=== 组间检验（ANOVA + Kruskal）===")
    print(t.to_string(index=False))
    print(f"\n已输出: report/cultural_group_tests.csv\n")

    l = run_lmm(df, os.path.join(OUT_DIR, "cultural_lmm.csv"))
    if l is not None:
        print("=== LMM 文化项系数 ===")
        print(l.to_string(index=False))
        print(f"\n已输出: report/cultural_lmm.csv")

    print("\n⚠️ 提醒：若某组人数 <5，上述检验仅供探索，正式结论需每组 ≥10 人。")


if __name__ == "__main__":
    main()
