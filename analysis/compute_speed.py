# -*- coding: utf-8 -*-
"""Compute per-frame fixation displacement speed (visual angle °/s):
1) Add a displacementSpeedDegS column to eye_reading.csv and output eye_reading_speed.csv;
2) Print speed distribution statistics (quantiles + histogram).
Speed formula: speed(°/s) = adjacent-frame displacement(mm) / (π/180 × D) / frame interval(s), D = vertical distance from participant to Canvas (mm).
"""
import os
import sys

import numpy as np
import pandas as pd

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

DATA = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking\cleaned_data"
OUT_DIR = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking\fixations"  # step-2 results directory
DISTANCE_MM = 2000.0
SMOOTH_WINDOW = 7  # median-smoothing window (frames), removes high-frequency vertical-axis jitter


def main():
    eye = pd.read_csv(os.path.join(DATA, "eye_reading.csv"), encoding="utf-8-sig")
    eye = eye.sort_values("UnixMs").reset_index(drop=True)
    gx = eye["gazeLocalX"].astype(float).values
    gy = eye["gazeLocalY"].astype(float).values
    u = eye["UnixMs"].astype(np.int64).values
    n = len(eye)
    valid = (gx != -9999.0) & (gy != -9999.0)

    # median smoothing to remove high-frequency jitter
    for arr in (gx, gy):
        v = np.where(valid, arr, np.nan)
        sm = pd.Series(v).rolling(SMOOTH_WINDOW, center=True, min_periods=1).median().values
        arr[:] = np.where(np.isnan(sm), arr, sm)

    speed = np.full(n, np.nan)
    if n > 1:
        dt = (u[1:] - u[:-1]) / 1000.0
        disp = np.sqrt((gx[1:] - gx[:-1]) ** 2 + (gy[1:] - gy[:-1]) ** 2)
        ok = valid[1:] & valid[:-1] & (dt > 0)
        speed[1:] = np.where(ok, disp / (np.pi / 180.0 * DISTANCE_MM) / np.maximum(dt, 1e-6), np.nan)

    eye["displacementSpeedDegS"] = np.round(speed, 2)
    os.makedirs(OUT_DIR, exist_ok=True)
    out = os.path.join(OUT_DIR, "eye_reading_speed.csv")
    eye.to_csv(out, index=False, encoding="utf-8-sig")
    print(f"已输出（含 displacementSpeedDegS 列）: {out}\n")

    s = speed[~np.isnan(speed)]
    print(f"有效速度帧数: {len(s)}（总帧 {n}，无效/首帧 {n - len(s)}）")
    qs = [10, 25, 50, 75, 90, 95, 99]
    vals = np.percentile(s, qs)
    print("分位数(°/s): " + "  ".join(f"{q}%={v:.1f}" for q, v in zip(qs, vals)))

    bins = [0, 10, 20, 30, 40, 50, 60, 80, 100, 200, 500, 1000, np.inf]
    labels = ["0-10", "10-20", "20-30", "30-40", "40-50", "50-60", "60-80", "80-100", "100-200", "200-500", "500-1000", ">1000"]
    hist, _ = np.histogram(s, bins=bins)
    print("\n速度直方图（°/s）:")
    for lbl, cnt in zip(labels, hist):
        print(f"  {lbl:>8}: {cnt:>6}  ({100 * cnt / len(s):.1f}%)")


if __name__ == "__main__":
    main()
