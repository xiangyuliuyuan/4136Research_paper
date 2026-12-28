# -*- coding: utf-8 -*-
"""Step 6: extract result-entry-level eye-movement features for Scene 5 (search judgment).
For each result entry (rank 1-10) of each query, compute:
  entryFixationDuration_ms      : total fixation duration (ms) inside the entry's AOI
  entryFixationCount           : number of fixations inside the entry's AOI
  entryMeanFixationDuration_ms : mean fixation duration (ms, 0 when there are no fixations)

Method (consistent with the reading scene):
  1) Slice the query's eye-movement frames by queryStartUnixMs ~ queryEndUnixMs;
  2) I-VT fixation detection: gazeLocalX/Y displacement speed converted to visual angle in deg/s, threshold 30 deg/s, minimum 100 ms;
  3) The fixation centroid (mean_gazeLocalX/Y, excluding -9999) falls inside which entry's rectangle
     [minX,maxX] x [minY,maxY] (from result_aoi_metadata, canvas-local mm, origin at center).

Input:
  cleaned_data/eye_search.csv
  cleaned_data/search_queries.csv
  cleaned_data/result_aoi_metadata.csv
Output:
  features/search_aoi_features.csv
"""
import os
import sys

import numpy as np
import pandas as pd

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
EYE_PATH = os.path.join(BASE, "cleaned_data", "eye_search.csv")
QUERIES_PATH = os.path.join(BASE, "cleaned_data", "search_queries.csv")
AOI_PATH = os.path.join(BASE, "cleaned_data", "result_aoi_metadata.csv")
OUT_DIR = os.path.join(BASE, "features")
OUT_PATH = os.path.join(OUT_DIR, "search_aoi_features.csv")

DISTANCE_MM = 2000.0    # Scene 5 Canvas vertical distance (mm)
SPEED_THRESHOLD = 30.0  # visual-angle speed threshold in deg/s
MIN_DURATION_MS = 100.0  # minimum fixation duration
SMOOTH_WINDOW = 7        # median smoothing window (frames), removes high-frequency jitter on the vertical axis


def smooth_gaze(gx, gy, valid, window=SMOOTH_WINDOW):
    """Apply median smoothing to gazeLocalX/Y of valid frames to remove high-frequency jitter (lens reflection/eyelashes/eyelids, etc.)."""
    if window <= 1:
        return gx, gy
    gx_s = gx.copy()
    gy_s = gy.copy()
    for arr in (gx_s, gy_s):
        v = np.where(valid, arr, np.nan)
        sm = pd.Series(v).rolling(window, center=True, min_periods=1).median().values
        arr[:] = np.where(np.isnan(sm), arr, sm)
    return gx_s, gy_s


def detect_fixations(df):
    """I-VT fixation detection, returning a DataFrame (startUnixMs/endUnixMs/duration_ms/mean_gazeLocalX/Y/n_frames)."""
    if df.empty:
        return pd.DataFrame()

    df = df.sort_values("UnixMs").reset_index(drop=True)
    unix = df["UnixMs"].astype(np.int64).values
    gx = df["gazeLocalX"].astype(float).values
    gy = df["gazeLocalY"].astype(float).values
    n = len(df)
    valid = (gx != -9999.0) & (gy != -9999.0)

    # Smooth to remove high-frequency jitter
    gx, gy = smooth_gaze(gx, gy, valid)

    is_fix = np.zeros(n, dtype=bool)
    is_fix[0] = valid[0]
    if n > 1:
        dt_arr = (unix[1:] - unix[:-1]) / 1000.0
        disp = np.sqrt((gx[1:] - gx[:-1]) ** 2 + (gy[1:] - gy[:-1]) ** 2)
        speed = disp / (np.pi / 180.0 * DISTANCE_MM) / np.maximum(dt_arr, 1e-6)
        is_fix[1:] = valid[1:] & valid[:-1] & (dt_arr > 0) & (speed <= SPEED_THRESHOLD)

    frame_interval = float(np.median(np.diff(unix))) if n > 1 else 20.0

    starts = is_fix & ~np.concatenate([[False], is_fix[:-1]])
    seg = np.cumsum(starts)
    fix_idx = np.where(is_fix)[0]
    if len(fix_idx) == 0:
        return pd.DataFrame()

    sub = pd.DataFrame({
        "seg": seg[is_fix],
        "unix": unix[is_fix],
        "gx": gx[is_fix],
        "gy": gy[is_fix],
    })

    def agg(g):
        nf = len(g)
        vg = (g["gx"] != -9999.0) & (g["gy"] != -9999.0)
        return pd.Series({
            "startUnixMs": int(g["unix"].iloc[0]),
            "endUnixMs": int(g["unix"].iloc[-1]),
            "duration_ms": nf * frame_interval,
            "mean_gazeLocalX": float(g.loc[vg, "gx"].mean()) if vg.any() else -9999.0,
            "mean_gazeLocalY": float(g.loc[vg, "gy"].mean()) if vg.any() else -9999.0,
            "n_frames": nf,
        })

    fixations = sub.groupby("seg", sort=False).apply(agg, include_groups=False).reset_index(drop=True)
    fixations = fixations[fixations["duration_ms"] >= MIN_DURATION_MS].reset_index(drop=True)
    return fixations


def assign_entry(gx, gy, rects):
    """Return which entry rectangle the centroid falls inside. rects: [(rank, docId, minX, maxX, minY, maxY), ...]. Returns (rank, docId) or (None, None)."""
    if gx == -9999.0 or gy == -9999.0:
        return None, None
    for rank, doc_id, min_x, max_x, min_y, max_y in rects:
        if min_x <= gx <= max_x and min_y <= gy <= max_y:
            return rank, doc_id
    return None, None


def main():
    eye = pd.read_csv(EYE_PATH, encoding="utf-8-sig")
    queries = pd.read_csv(QUERIES_PATH, encoding="utf-8-sig")
    aoi = pd.read_csv(AOI_PATH, encoding="utf-8-sig")

    all_rows = []
    for _, q in queries.iterrows():
        pid = q["participantID"]
        qid = q["queryId"]
        start = int(q["queryStartUnixMs"])
        end = int(q["queryEndUnixMs"])

        q_eye = eye[(eye["participantID"] == pid) & (eye["UnixMs"] >= start) & (eye["UnixMs"] <= end)].copy()
        fixations = detect_fixations(q_eye)

        # The 10 entry rectangles for this query (ascending by rank)
        q_aoi = aoi[(aoi["participantID"] == pid) & (aoi["queryId"] == qid)].sort_values("rank")
        rects = [(int(r["rank"]), str(r["docId"]),
                  float(r["minX"]), float(r["maxX"]), float(r["minY"]), float(r["maxY"]))
                 for _, r in q_aoi.iterrows()]

        # Accumulators per rank
        dur = {int(r["rank"]): 0.0 for _, r in q_aoi.iterrows()}
        cnt = {int(r["rank"]): 0 for _, r in q_aoi.iterrows()}
        docid_by_rank = {int(r["rank"]): str(r["docId"]) for _, r in q_aoi.iterrows()}

        n_in = 0
        for _, f in fixations.iterrows():
            rank, _ = assign_entry(f["mean_gazeLocalX"], f["mean_gazeLocalY"], rects)
            if rank is not None and rank in dur:
                dur[rank] += float(f["duration_ms"])
                cnt[rank] += 1
                n_in += 1

        for rank in sorted(dur):
            c = cnt[rank]
            all_rows.append({
                "participantID": pid,
                "queryId": qid,
                "rank": rank,
                "docId": docid_by_rank[rank],
                "entryFixationDuration_ms": round(dur[rank], 1),
                "entryFixationCount": c,
                "entryMeanFixationDuration_ms": round(dur[rank] / c, 1) if c > 0 else 0.0,
            })

        # Brief per-query statistics
        total_dur = sum(dur.values())
        total_cnt = sum(cnt.values())
        top_rank = max(dur, key=dur.get) if total_dur > 0 else None
        print(f"[{pid} {qid}] 注视点 {len(fixations)} 个，落入条目 {n_in} 个；"
              f"条目内总注视时长 {total_dur:.0f}ms / 总个数 {total_cnt}；"
              f"关注最多条目 rank={top_rank}（{dur[top_rank]:.0f}ms）" if top_rank else
              f"[{pid} {qid}] 注视点 {len(fixations)} 个，条目内无注视")

    features = pd.DataFrame(all_rows)
    os.makedirs(OUT_DIR, exist_ok=True)
    features.to_csv(OUT_PATH, index=False, encoding="utf-8-sig")
    print(f"\n已输出: {OUT_PATH}（共 {len(features)} 行）\n")

    print("=== 每查询条目注视时长分布（ms）===")
    pivot = features.pivot_table(index="queryId", columns="rank", values="entryFixationDuration_ms", aggfunc="sum")
    print(pivot.to_string())
    print()

    print("=== 异常检查 ===")
    total_zero = features.groupby("queryId")["entryFixationDuration_ms"].sum()
    print(total_zero.to_string())
    print(f"全为 0 的查询数: {(total_zero == 0).sum()}（应为 0）")
    print(f"无注视条目数（count=0）: {(features['entryFixationCount'] == 0).sum()} / {len(features)}")


if __name__ == "__main__":
    main()
