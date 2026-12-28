# -*- coding: utf-8 -*-
"""Step 3 (paragraph level): extract paragraph-level eye-movement features for Scene 4, then aggregate to culture-level per-word fixation density.

Workflow (corresponding to the paper's "paragraph-level eye-movement feature extraction"):
  1. Read the fixation event table fixations/fixations_reading.csv (startUnixMs/endUnixMs/duration_ms/
     mean_gazeLocalX/Y/n_frames/inAOI_ratio/documentID);
  2. Read the paragraph AOI metadata Raw_data1/reading_aoi_metadata.csv (documentID/paragraphIndex/culture/minX/maxX/minY/maxY);
  3. Map fixations to paragraphs: mean_gazeLocalX/Y falls inside the paragraph AOI rectangle and inAOI_ratio >= 0.5;
  4. Paragraph level: F_p (fixation count), T_p (total fixation duration in seconds), d_p = F_p / wordCount_p;
  5. Culture level: d_c = sum(F_p) / sum(wordCount_p) (weighted, to avoid paragraph word-count bias).

Output:
  features/reading_paragraph_features.csv  (paragraph level, one row per participant per paragraph)
  features/reading_culture_density.csv     (culture level, one row per participant per culture, for gaze boost)
"""
import os
import sys

import pandas as pd

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
FIX_PATH = os.path.join(BASE, "fixations", "fixations_reading.csv")
AOI_PATH = os.path.join(BASE, "Raw_data1", "reading_aoi_metadata.csv")
OUT_DIR = os.path.join(BASE, "features")

AOI_RATIO_THRESHOLD = 0.5

# Body text of the 9 paragraphs (M1-M3, three per document), used to compute wordCount_p
PARAGRAPHS = {
    "M1": [
        ("CN", "Chinese social interaction is shaped by the long-standing value of interpersonal harmony and the concept of face. People tend to avoid direct confrontation and prefer tactful, indirect expressions to protect the dignity of all parties. These unwritten social norms still guide daily communication in both urban and rural communities."),
        ("UK", "In the United Kingdom, social harmony relies heavily on implicit politeness and respect for personal privacy. Widely accepted behaviours such as orderly queuing reflect the expectation that individuals should maintain comfortable boundaries. This quiet restraint helps strangers coexist without unnecessary conflict in public spaces."),
        ("MY", "Malaysia's multi-ethnic society builds social harmony through mutual respect across diverse ethnic and religious groups. Local people are mindful of different customs and beliefs, choosing careful wording to avoid causing offence. This shared awareness helps sustain peaceful daily interaction in mixed neighbourhoods."),
    ],
    "M2": [
        ("ID", "Festive customs across Indonesia vary widely from island to island, yet most celebrations prioritise community involvement. Rituals may blend ancestral beliefs with Islamic, Hindu or local folk traditions. Communal dances and shared feasts often bring large groups of residents together for collective celebration."),
        ("CN", "For many Chinese families, the Lunar New Year remains the most meaningful festival. Its core is family reunion: relatives travel long distances to gather, share meals and exchange good wishes. Red decorations and festive couplets carry traditional symbolic hopes for health and prosperity."),
        ("UK", "British traditional festivals are usually low-key and flexible, without rigid formal ceremonies. Events including Bonfire Night and local village fairs combine inherited folk customs with casual leisure. Many people separate public community activities from quiet private family time."),
    ],
    "M3": [
        ("MY", "Malaysian school education places strong emphasis on racial and religious harmony. Teachers encourage students to respect peers from different cultural backgrounds and learn to cooperate thoughtfully. This multicultural awareness is embedded in regular classroom activities."),
        ("ID", "Indonesian education balances respect for instructors, group collaboration and cultural diversity. School curricula introduce students to local languages and regional traditions. Peer assistance is promoted as an essential social skill alongside academic knowledge."),
        ("General", "Across many modern societies, education serves not only to transfer knowledge but also to pass on shared social values. While specific rules and customs differ, most systems aim to prepare young people to communicate politely and cooperate well within their communities."),
    ],
}


def _wc(text):
    return len(text.split())


def main():
    fix = pd.read_csv(FIX_PATH, encoding="utf-8-sig")

    # AOI bounds of the 3 paragraphs (fixed, identical across participants): same x, y split into three bands
    # bodyText anchoredPosition (-293.3, 243.1), sizeDelta (2400, 1300), each band 433.3 tall
    X_MIN, X_MAX = -1493.3, 906.7
    PARA_Y = [
        (459.7666, 893.1),     # paragraph 1 (top)
        (26.4333, 459.7667),   # paragraph 2 (middle)
        (-406.9, 26.4333),     # paragraph 3 (bottom)
    ]

    rows = []
    for (pid, doc), df in fix.groupby(["participantID", "documentID"]):
        for pidx in range(3):
            culture, text = PARAGRAPHS[doc][pidx]
            w = _wc(text)
            minY, maxY = PARA_Y[pidx]
            in_para = (
                (df["mean_gazeLocalX"].astype(float) >= X_MIN) &
                (df["mean_gazeLocalX"].astype(float) <= X_MAX) &
                (df["mean_gazeLocalY"].astype(float) >= minY) &
                (df["mean_gazeLocalY"].astype(float) <= maxY) &
                (df["inAOI_ratio"].astype(float) >= AOI_RATIO_THRESHOLD)
            )
            pfix = df[in_para]
            F_p = len(pfix)
            T_p = pfix["duration_ms"].sum() / 1000.0
            d_p = F_p / w if w > 0 else 0.0
            rows.append({
                "participantID": pid, "documentID": doc, "paragraphIndex": pidx, "culture": culture,
                "wordCount": w, "F_p": F_p, "T_p_sec": round(T_p, 3),
                "d_p": round(d_p, 4),
            })

    para = pd.DataFrame(rows)
    os.makedirs(OUT_DIR, exist_ok=True)
    para.to_csv(os.path.join(OUT_DIR, "reading_paragraph_features.csv"), index=False, encoding="utf-8-sig")
    print(f"已输出段落级: features/reading_paragraph_features.csv（{len(para)} 行）\n")

    # Culture level: d_c = sum(F_p) / sum(wordCount_p)
    if para.empty:
        print("无段落级特征")
        return
    cult = para.groupby(["participantID", "culture"]).agg(
        F_c=("F_p", "sum"), wordCount_c=("wordCount", "sum"), T_c_sec=("T_p_sec", "sum")).reset_index()
    cult["d_c"] = cult["F_c"] / cult["wordCount_c"]
    cult["d_c"] = cult["d_c"].round(4)
    cult.to_csv(os.path.join(OUT_DIR, "reading_culture_density.csv"), index=False, encoding="utf-8-sig")
    print(f"已输出文化级: features/reading_culture_density.csv（{len(cult)} 行）\n")
    print(cult.to_string(index=False))


if __name__ == "__main__":
    main()
