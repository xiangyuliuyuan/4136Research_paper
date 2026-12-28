# -*- coding: utf-8 -*-
"""Step 2: fixation detection (I-VT, based on fixation-point displacement speed, converted to visual-angle speed in deg/s).
Rationale: EyeSpeed is the "in-head eye angular velocity"; in VR participants turn their heads to look at the screen, so in-head eye movement is mostly 0 and is unsuitable for on-screen fixation detection.
Instead use the displacement speed of gazeLocalX/Y (mm/s -> visual angle in deg/s), threshold 30 deg/s + minimum fixation 100 ms.
"""
import os
import sys

import numpy as np
import pandas as pd

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

DATA = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking\cleaned_data"
OUT_DIR = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking\fixations"  # output directory for Step 2
DISTANCE_MM = 2000.0      # vertical distance from the participant to the Canvas plane (mm), approximate
SPEED_THRESHOLD = 30.0    # visual-angle speed threshold in deg/s
MIN_DURATION_MS = 100.0   # minimum fixation duration
SMOOTH_WINDOW = 7         # median smoothing window (frames), removes high-frequency jitter (especially on the vertical axis)


def load_csv(name):
    return pd.read_csv(os.path.join(DATA, name), encoding="utf-8-sig")


def smooth_gaze(gx, gy, valid, window=SMOOTH_WINDOW):
    """Apply median smoothing to gazeLocalX/Y of valid frames to remove high-frequency jitter (lens reflection/eyelashes/eyelids and other vertical noise).
    -9999 is treated as NaN and excluded from smoothing; it remains -9999 after smoothing."""
    if window <= 1:
        return gx, gy
    gx_s = gx.copy()
    gy_s = gy.copy()
    for arr in (gx_s, gy_s):
        v = np.where(valid, arr, np.nan)
        sm = pd.Series(v).rolling(window, center=True, min_periods=1).median().values
        arr[:] = np.where(np.isnan(sm), arr, sm)
    return gx_s, gy_s


def detect_fixations_ivt(df, distance_mm=DISTANCE_MM, speed_threshold=SPEED_THRESHOLD,
                         min_duration_ms=MIN_DURATION_MS, smooth_window=SMOOTH_WINDOW):
    if df.empty:
        return pd.DataFrame()

    df = df.sort_values("UnixMs").reset_index(drop=True)
    unix = df["UnixMs"].astype(np.int64).values
    gx = df["gazeLocalX"].astype(float).values
    gy = df["gazeLocalY"].astype(float).values
    in_aoi = df["inAOI"].astype(str).str.lower().map({"true": True, "false": False}).astype(bool).values

    n = len(df)
    valid = (gx != -9999.0) & (gy != -9999.0)  # frames where the gaze falls on the canvas

    # Smooth to remove high-frequency jitter before computing speed (vertical-axis noise is the main cause of fixation-detection failures)
    gx, gy = smooth_gaze(gx, gy, valid, smooth_window)

    # displacement speed between adjacent frames (visual angle in deg/s)
    is_fix = np.zeros(n, dtype=bool)
    is_fix[0] = valid[0]  # treat the first frame as a fixation start if it is valid
    if n > 1:
        dt_arr = (unix[1:] - unix[:-1]) / 1000.0
        disp = np.sqrt((gx[1:] - gx[:-1]) ** 2 + (gy[1:] - gy[:-1]) ** 2)
        # visual-angle speed = displacement(mm) / (pi/180 * D) / frame interval(s)
        speed = disp / (np.pi / 180.0 * distance_mm) / np.maximum(dt_arr, 1e-6)
        is_fix[1:] = valid[1:] & valid[:-1] & (dt_arr > 0) & (speed <= speed_threshold)

    # frame interval (used for duration estimation)
    frame_interval = float(np.median(np.diff(unix))) if n > 1 else 20.0

    # group consecutive fixation frames
    starts = is_fix & ~np.concatenate([[False], is_fix[:-1]])
    seg = np.cumsum(starts)

    fix_mask = is_fix
    idx = np.where(fix_mask)[0]
    if len(idx) == 0:
        return pd.DataFrame()

    sub = pd.DataFrame({
        "seg": seg[fix_mask],
        "unix": unix[fix_mask],
        "gx": gx[fix_mask],
        "gy": gy[fix_mask],
        "in_aoi": in_aoi[fix_mask],
    })

    def agg(g):
        nf = len(g)
        valid_g = (g["gx"] != -9999.0) & (g["gy"] != -9999.0)
        mean_gx = float(g.loc[valid_g, "gx"].mean()) if valid_g.any() else -9999.0
        mean_gy = float(g.loc[valid_g, "gy"].mean()) if valid_g.any() else -9999.0
        return pd.Series({
            "startUnixMs": int(g["unix"].iloc[0]),
            "endUnixMs": int(g["unix"].iloc[-1]),
            "duration_ms": nf * frame_interval,
            "mean_gazeLocalX": mean_gx,
            "mean_gazeLocalY": mean_gy,
            "n_frames": nf,
            "inAOI_ratio": float(g["in_aoi"].mean()),
        })

    fixations = sub.groupby("seg", sort=False).apply(agg, include_groups=False).reset_index(drop=True)
    fixations = fixations[fixations["duration_ms"] >= min_duration_ms].reset_index(drop=True)
    return fixations


def main():
    eye = load_csv("eye_reading.csv")
    trials = load_csv("reading_trials.csv")

    all_fix = []
    for _, t in trials.iterrows():
        doc_eye = eye[(eye["UnixMs"] >= int(t["textDisplayStartUnixMs"])) &
                      (eye["UnixMs"] <= int(t["readingEndUnixMs"]))].copy()
        if doc_eye.empty:
            continue
        fix = detect_fixations_ivt(doc_eye)
        if fix.empty:
            continue
        fix.insert(0, "documentID", t["documentID"])
        fix.insert(0, "participantID", t["participantID"])
        all_fix.append(fix)

    if not all_fix:
        print("无注视点输出")
        return

    result = pd.concat(all_fix, ignore_index=True)
    os.makedirs(OUT_DIR, exist_ok=True)
    out_path = os.path.join(OUT_DIR, "fixations_reading.csv")
    result.to_csv(out_path, index=False, encoding="utf-8-sig")
    print(f"已输出: {out_path}（共 {len(result)} 个注视点）\n")

    print("=== 每篇文档注视点统计 ===")
    for doc, g in result.groupby("documentID"):
        print(f"{doc}: 注视点 {len(g)} 个，平均注视时长 {g['duration_ms'].mean():.1f} ms，中位 {g['duration_ms'].median():.1f} ms，平均 inAOI 占比 {g['inAOI_ratio'].mean():.2f}")
    print()


if __name__ == "__main__":
    main()
