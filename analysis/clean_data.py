# -*- coding: utf-8 -*-
"""Data cleaning (supports multiple testers, at least 40 participants, processed per participantID):
1) Remove anomalous spike frames with EyeSpeed >= 1000°/s from eye data (per frame, no need to split by participant);
2) Remove RT outliers from SART/Stroop trials (<200ms or > individual mean ± 3SD, grouped by participantID; no-go / timed-out RT<=0 are excluded from statistics).
Output to cleaned_data/, without modifying the original files.
"""
import csv
import os
import math
from collections import defaultdict

RAW = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking\Raw_data1"
OUT = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking\cleaned_data"
os.makedirs(OUT, exist_ok=True)


def clean_eye(filename):
    src = os.path.join(RAW, filename)
    if not os.path.exists(src):
        print(f"[跳过] {filename} 不存在")
        return
    dst = os.path.join(OUT, filename)
    total = removed = 0
    with open(src, encoding="utf-8-sig", newline="") as fin, \
         open(dst, "w", encoding="utf-8", newline="") as fout:
        reader = csv.reader(fin)
        writer = csv.writer(fout)
        header = next(reader)
        writer.writerow(header)
        speed_idx = header.index("EyeSpeed")
        for row in reader:
            total += 1
            try:
                speed = float(row[speed_idx])
            except ValueError:
                speed = 0.0
            if speed >= 1000.0:
                removed += 1
                continue
            writer.writerow(row)
    print(f"[眼动] {filename}: 总 {total} 帧，剔除 {removed}（>=1000°/s），保留 {total - removed}")


def parse_rt(s):
    try:
        return float(s)
    except ValueError:
        return -1.0


def clean_rt(filename):
    src = os.path.join(RAW, filename)
    if not os.path.exists(src):
        print(f"[跳过] {filename} 不存在")
        return
    dst = os.path.join(OUT, filename)
    with open(src, encoding="utf-8-sig", newline="") as fin:
        reader = csv.reader(fin)
        header = next(reader)
        rows = list(reader)
    pid_idx = header.index("participantID")
    rt_idx = header.index("reactionTime")

    # collect valid RTs per participant (>0 included in statistics)
    rt_by_pid = defaultdict(list)
    for r in rows:
        rt = parse_rt(r[rt_idx])
        if rt > 0:
            rt_by_pid[r[pid_idx]].append(rt)

    # compute mean ± 3SD per participant
    stats = {}
    for pid, rts in rt_by_pid.items():
        mean = sum(rts) / len(rts)
        sd = math.sqrt(sum((x - mean) ** 2 for x in rts) / len(rts))
        stats[pid] = (mean, sd)

    removed = 0
    with open(dst, "w", encoding="utf-8", newline="") as fout:
        writer = csv.writer(fout)
        writer.writerow(header)
        for r in rows:
            rt = parse_rt(r[rt_idx])
            pid = r[pid_idx]
            if rt > 0 and pid in stats:
                mean, sd = stats[pid]
                lo, hi = 200.0, mean + 3.0 * sd
                if rt < lo or rt > hi:
                    removed += 1
                    continue
            writer.writerow(r)

    print(f"[行为] {filename}: 共 {len(stats)} 名参与者，剔除 RT 异常 {removed} 试次")
    for pid in sorted(stats):
        mean, sd = stats[pid]
        print(f"    {pid}: 有效RT均值 {mean:.1f}ms  SD {sd:.1f}ms")


if __name__ == "__main__":
    for f in ["eye_booksearch.csv", "eye_reading.csv", "eye_search.csv", "eye_global.csv"]:
        clean_eye(f)
    clean_rt("sart_trials.csv")
    clean_rt("stroop_trials.csv")

    # the following files need no cleaning; copy them directly to cleaned_data/ so everything is read from one directory
    import shutil
    no_clean = [
        "reading_trials.csv", "reading_summary.csv", "reading_aoi_metadata.csv",
        "search_queries.csv", "search_results_judgments.csv", "result_aoi_metadata.csv",
        "book_search_trials.csv", "book_search_summary.csv",
        "sart_summary.csv", "stroop_summary.csv", "participants.csv",
    ]
    for f in no_clean:
        src = os.path.join(RAW, f)
        dst = os.path.join(OUT, f)
        if os.path.exists(src):
            shutil.copyfile(src, dst)
            print(f"[复制] {f}")
        else:
            print(f"[跳过] {f} 不存在")

    # static metadata
    sm = os.path.join(RAW, "Static metadata")
    for f in ["query_metadata.csv", "document_metadata.csv"]:
        src = os.path.join(sm, f)
        dst = os.path.join(OUT, f)
        if os.path.exists(src):
            shutil.copyfile(src, dst)
            print(f"[复制] Static metadata/{f}")
        else:
            print(f"[跳过] Static metadata/{f} 不存在")

    print(f"\n清洗+复制完成，输出目录：{OUT}")
