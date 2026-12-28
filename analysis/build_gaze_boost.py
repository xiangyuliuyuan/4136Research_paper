# -*- coding: utf-8 -*-
"""Step 4 (new): build cross-cultural gaze-boost weights (personalized retrieval re-ranking).

The input per-culture per-word fixation density d_c comes from the output of
"paragraph-level eye-movement feature extraction"
(features/reading_culture_density.csv, based on I-VT fixations + paragraph AOI mapping,
rather than raw frame counts). This script computes:

  w_c = d_c / max(d_CN, d_UK, d_MY, d_ID)
  b_c = 1 + alpha * w_c          (alpha=0.7, range 1.0~1.7)
  finalScore = bm25Score * b_c   (document culture label match c; General/unlabeled fixed at 1.0)

Input:
  features/reading_culture_density.csv          (participantID, culture, d_c)
  Raw_data1/Static metadata/document_metadata.csv (documentID -> culture)
  Raw_data1/search_results_judgments.csv          (docId + bm25Score)
Output:
  features/gaze_boost_scores.csv (original fields + boost + finalScore)
"""
import os
import sys

import pandas as pd

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
RAW = os.path.join(BASE, "Raw_data1")
SM = os.path.join(RAW, "Static metadata")
DENSITY = os.path.join(BASE, "features", "reading_culture_density.csv")
DOC_META = os.path.join(SM, "document_metadata.csv")
JUDGMENTS = os.path.join(RAW, "search_results_judgments.csv")
OUT_DIR = os.path.join(BASE, "features")
OUT_PATH = os.path.join(OUT_DIR, "gaze_boost_scores.csv")

ALPHA = 0.7


def main():
    density = pd.read_csv(DENSITY, encoding="utf-8-sig")
    doc_meta = pd.read_csv(DOC_META, encoding="utf-8-sig")
    judgments = pd.read_csv(JUDGMENTS, encoding="utf-8-sig")

    docid_to_culture = dict(zip(doc_meta["documentID"].astype(str), doc_meta["culture"].astype(str)))

    # Per participant: culture -> d_c
    density_map = {}
    for pid, g in density.groupby("participantID"):
        density_map[pid] = dict(zip(g["culture"], g["d_c"]))

    results = []
    for pid, group in judgments.groupby("participantID"):
        d = {c: density_map.get(pid, {}).get(c, 0.0) for c in ["CN", "UK", "MY", "ID"]}
        dmax = max(d.values())
        w = {c: (d[c] / dmax) if dmax > 0 else 0.0 for c in d}
        b = {c: 1.0 + ALPHA * w[c] for c in d}
        print(f"[{pid}] d={ {k: round(v,3) for k,v in d.items()} }  "
              f"b={ {k: round(v,3) for k,v in b.items()} }")

        g = group.copy()
        g["boost"] = g["docId"].apply(lambda did: b.get(docid_to_culture.get(did, ""), 1.0))
        g["finalScore"] = g["bm25Score"] * g["boost"]
        results.append(g)

    merged = pd.concat(results, ignore_index=True)
    merged["boost"] = merged["boost"].round(4)
    merged["finalScore"] = merged["finalScore"].round(4)

    os.makedirs(OUT_DIR, exist_ok=True)
    merged.to_csv(OUT_PATH, index=False, encoding="utf-8-sig")
    print(f"\n已输出: {OUT_PATH}（共 {len(merged)} 行）\n")

    print("=== boost 分布 describe() ===")
    print(merged["boost"].describe().to_string())
    print()
    print(f"校验：boost 范围应 [1.0, 1.7]；实际 min={merged['boost'].min():.3f} max={merged['boost'].max():.3f}。")
    print(f"缺失/异常：boost NaN {merged['boost'].isna().sum()} 条，finalScore NaN {merged['finalScore'].isna().sum()} 条。")


if __name__ == "__main__":
    main()
