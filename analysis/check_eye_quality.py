# -*- coding: utf-8 -*-
"""Quick eye-movement data quality check (run once after each participant is collected, to judge immediately whether the data is usable).

Core metric: per-frame displacement speed of gazeLocalX/Y (visual angle °/s).
  - Lower median speed -> more stable fixation -> better data;
  - High median speed (>=30°/s) -> jittery eye data (calibration/tracking issues) -> fixation detection nearly fails.

Verdict (by median displacement speed in the reading scene):
  ✅ Pass: median < 20°/s
  ⚠️ Marginal: 20 <= median < 30°/s
  ❌ Fail: median >= 30°/s (recommend recalibration / re-collection)

Usage: python Tools/check_eye_quality.py
Output: features/eye_quality_check.csv + console verdict table.
"""
import os
import sys

import numpy as np
import pandas as pd

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
RAW = os.path.join(BASE, "Raw_data1")
OUT = os.path.join(BASE, "features", "eye_quality_check.csv")
DISTANCE_MM = 2000.0
SPEED_THRESHOLD = 30.0
SMOOTH_WINDOW = 7  # median-smoothing window consistent with fixation detection


def smooth_gaze(gx, gy, valid, window=SMOOTH_WINDOW):
    if window <= 1:
        return gx, gy
    for arr in (gx, gy):
        v = np.where(valid, arr, np.nan)
        sm = pd.Series(v).rolling(window, center=True, min_periods=1).median().values
        arr[:] = np.where(np.isnan(sm), arr, sm)
    return gx, gy


def displacement_speed(df):
    """Return the per-frame displacement speed array (°/s), keeping only valid frame pairs."""
    df = df.sort_values("UnixMs").reset_index(drop=True)
    gx = df["gazeLocalX"].astype(float).values
    gy = df["gazeLocalY"].astype(float).values
    u = df["UnixMs"].astype(np.int64).values
    n = len(df)
    if n < 2:
        return np.array([])
    valid = (gx != -9999.0) & (gy != -9999.0)
    dt = (u[1:] - u[:-1]) / 1000.0
    disp = np.sqrt((gx[1:] - gx[:-1]) ** 2 + (gy[1:] - gy[:-1]) ** 2)
    speed = disp / (np.pi / 180.0 * DISTANCE_MM) / np.maximum(dt, 1e-6)
    ok = valid[1:] & valid[:-1] & (dt > 0)
    return speed[ok]


def ivt_fixation_stats(df):
    """Simplified I-VT: return (fixation count, total fixation duration ms)."""
    df = df.sort_values("UnixMs").reset_index(drop=True)
    unix = df["UnixMs"].astype(np.int64).values
    gx = df["gazeLocalX"].astype(float).values
    gy = df["gazeLocalY"].astype(float).values
    n = len(df)
    if n < 2:
        return 0, 0.0
    valid = (gx != -9999.0) & (gy != -9999.0)
    gx, gy = smooth_gaze(gx, gy, valid)  # detect fixations after smoothing, consistent with the pipeline
    is_fix = np.zeros(n, dtype=bool)
    is_fix[0] = valid[0]
    dt_arr = (unix[1:] - unix[:-1]) / 1000.0
    disp = np.sqrt((gx[1:] - gx[:-1]) ** 2 + (gy[1:] - gy[:-1]) ** 2)
    speed = disp / (np.pi / 180.0 * DISTANCE_MM) / np.maximum(dt_arr, 1e-6)
    is_fix[1:] = valid[1:] & valid[:-1] & (dt_arr > 0) & (speed <= SPEED_THRESHOLD)
    frame_interval = float(np.median(np.diff(unix)))
    # merge consecutive fixation frames
    starts = is_fix & ~np.concatenate([[False], is_fix[:-1]])
    seg = np.cumsum(starts)
    n_fix = 0
    total_ms = 0.0
    for s in pd.Series(seg[is_fix]).unique():
        cnt = int((seg[is_fix] == s).sum())
        dur = cnt * frame_interval
        if dur >= 100.0:
            n_fix += 1
            total_ms += dur
    return n_fix, total_ms


def verdict(r):
    """Composite verdict: first check whether gaze is on the text (inAOI), then the smoothed fixation ratio."""
    if r["inAOI_Pct"] < 50:
        return "❌ 视线不在文本（非抖动问题，查校准/是否在看）"
    if r["fixationRatioPct"] < 10:
        return "⚠️ 平滑后注视仍偏少"
    return "✅ 可用"


def check_scene(eye, scene_name):
    rows = []
    for pid, g in eye.groupby("participantID"):
        s = displacement_speed(g)
        n_fix, total_ms = ivt_fixation_stats(g)
        n = len(g)
        valid = int(((g["gazeLocalX"] != -9999) & (g["gazeLocalY"] != -9999)).sum())
        inaoi = int((g["inAOI"].astype(str).str.lower() == "true").sum())
        span_ms = (g["UnixMs"].max() - g["UnixMs"].min())
        rows.append({
            "participantID": pid, "scene": scene_name,
            "frames": n,
            "validGazePct": round(100 * valid / max(n, 1), 1),
            "inAOI_Pct": round(100 * inaoi / max(n, 1), 1),
            "speedMedian": round(float(np.median(s)), 1) if len(s) else np.nan,
            "speedOver30Pct": round(100 * float((s > 30).mean()), 1) if len(s) else np.nan,
            "nFixations": n_fix,
            "fixationMs": round(total_ms, 0),
            "fixationRatioPct": round(100 * total_ms / max(span_ms, 1), 1),
        })
    return pd.DataFrame(rows)


def main():
    rows_all = []
    for scene, fname in [("阅读", "eye_reading.csv"), ("搜索", "eye_search.csv")]:
        path = os.path.join(RAW, fname)
        if not os.path.exists(path):
            print(f"[跳过] {fname} 不存在")
            continue
        eye = pd.read_csv(path, encoding="utf-8-sig")
        rows_all.append(check_scene(eye, scene))

    if not rows_all:
        print("无眼动数据")
        return

    out = pd.concat(rows_all, ignore_index=True)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    out.to_csv(OUT, index=False, encoding="utf-8-sig")

    print("=== 眼动数据质量检查（已含 7 帧中值平滑）===\n")
    read = out[out["scene"] == "阅读"]
    for _, r in read.iterrows():
        print(f"{r['participantID']}: inAOI {r['inAOI_Pct']:.0f}%  平滑后注视点 {r['nFixations']}  "
              f"注视占比 {r['fixationRatioPct']:.0f}%（原始中位速度 {r['speedMedian']:.1f}°/s）"
              f"  → {verdict(r)}")
    print()
    print("=== 完整表 ===\n" + out.to_string(index=False))
    print(f"\n已输出: {OUT}")


if __name__ == "__main__":
    main()
