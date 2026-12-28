# -*- coding: utf-8 -*-
"""Step 1: read the cleaned data (cleaned_data/) and verify the fields, file structure, types, and timestamps."""
import csv
import os
import sys

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

DATA = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking\cleaned_data"


def read_csv(filename):
    path = os.path.join(DATA, filename)
    if not os.path.exists(path):
        print(f"[缺失] {filename} 不存在")
        return None, None
    with open(path, encoding="utf-8-sig", newline="") as f:
        reader = csv.reader(f)
        header = next(reader)
        rows = list(reader)
    return header, rows


def check_file(filename, required, type_of=None):
    header, rows = read_csv(filename)
    if header is None:
        print()
        return
    print(f"[检查] {filename}: {len(rows)} 行")
    missing = [c for c in required if c not in header]
    if missing:
        print(f"    ❌ 缺少字段: {missing}")
    else:
        print(f"    ✅ 必需字段齐全")
    if rows and type_of:
        first = rows[0]
        col = {c: header.index(c) for c in header}
        for field, typ in type_of.items():
            if field not in col:
                continue
            val = first[col[field]]
            ok = True
            try:
                if typ == "int":
                    int(val)
                elif typ == "float":
                    float(val)
                elif typ == "bool":
                    assert val.lower() in ("true", "false")
            except (ValueError, AssertionError):
                ok = False
            print(f"    {'✅' if ok else '❌'} {field} = {val}  (期望 {typ})")
    print()


def check_timestamps():
    header, eye_rows = read_csv("eye_global.csv")
    if header is None:
        return
    unix_idx = header.index("UnixMs")
    unix = [int(r[unix_idx]) for r in eye_rows if len(r) > unix_idx]
    if not unix:
        print("[时间轴] eye_global 无数据")
        return
    lo, hi = min(unix), max(unix)
    mono = all(unix[i] <= unix[i + 1] for i in range(len(unix) - 1))
    print(f"[时间轴] eye_global UnixMs 范围: {lo} ~ {hi}（{hi - lo} ms）  单调递增: {mono}")

    for fname, col in [("reading_trials.csv", "textDisplayStartUnixMs"),
                       ("search_queries.csv", "queryStartUnixMs")]:
        h, rows = read_csv(fname)
        if h is None:
            continue
        idx = h.index(col)
        ts = [int(r[idx]) for r in rows if len(r) > idx and r[idx].lstrip('-').isdigit()]
        inside = all(lo <= t <= hi for t in ts)
        print(f"[时间轴] {fname} 的 {col}: {len(ts)} 个，全部落在眼动范围内: {inside}")
    print()


if __name__ == "__main__":
    check_file(
        "eye_reading.csv",
        ["participantID", "UnixMs", "TimeStampStr", "gazeX", "gazeY", "EyeSpeed", "PhaseTag", "AOIId", "inAOI", "gazeLocalX", "gazeLocalY"],
        {"UnixMs": "int", "EyeSpeed": "float", "inAOI": "bool", "gazeLocalX": "float", "gazeLocalY": "float"},
    )
    check_file(
        "eye_search.csv",
        ["participantID", "UnixMs", "TimeStampStr", "gazeX", "gazeY", "EyeSpeed", "PhaseTag", "AOIId", "inAOI", "gazeLocalX", "gazeLocalY"],
        {"UnixMs": "int", "EyeSpeed": "float", "inAOI": "bool", "gazeLocalX": "float", "gazeLocalY": "float"},
    )
    check_file(
        "reading_trials.csv",
        ["participantID", "trialIndex", "documentID", "documentTitle", "wordCount", "readingTime", "timeout", "completion", "textDisplayStartUnixMs", "readingEndUnixMs"],
        {"textDisplayStartUnixMs": "int", "readingEndUnixMs": "int"},
    )
    check_file(
        "search_results_judgments.csv",
        ["participantID", "queryId", "rank", "docId", "fromPersonalMemory", "bm25Score", "participantJudgment", "judgmentTime", "judgmentTimestampUnixMs", "standardRelevance", "judgmentCorrect"],
        {"rank": "int", "bm25Score": "float", "standardRelevance": "int", "fromPersonalMemory": "bool", "judgmentCorrect": "bool"},
    )
    check_file(
        "search_queries.csv",
        ["participantID", "queryId", "queryText", "queryStartUnixMs", "queryEndUnixMs", "queryDuration", "timeout"],
        {"queryStartUnixMs": "int", "queryEndUnixMs": "int"},
    )
    check_file(
        "query_metadata.csv",
        ["queryId", "queryText", "standardRelevantDocumentIDs", "queryType", "bm25Parameters", "resultListOrder"],
    )
    check_file(
        "document_metadata.csv",
        ["documentID", "title", "summary", "body", "wordCount"],
        {"wordCount": "int"},
    )
    check_timestamps()
    print("Step 1 校验完成。")
