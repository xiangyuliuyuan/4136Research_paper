# -*- coding: utf-8 -*-
"""Export (append) a single test_result_*.json to the Raw_data CSVs, with logic aligned to CsvExporter.cs.
Usage: python Tools/export_json_to_csv.py <json path>
"""
import csv
import json
import os
import sys

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

BASE = r"D:\postgraduate\3D\secondstage\PDEyeTracking\PDEyeTracking"
RAW = os.path.join(BASE, "Raw_data1")


def ensure_raw():
    os.makedirs(RAW, exist_ok=True)


def append_csv(filename, header, rows):
    path = os.path.join(RAW, filename)
    is_new = (not os.path.exists(path)) or os.path.getsize(path) == 0
    try:
        with open(path, "a", encoding="utf-8", newline="") as f:
            w = csv.writer(f)
            if is_new:
                w.writerow(header)
            for r in rows:
                w.writerow(r)
        return True
    except PermissionError:
        print(f"[跳过] {filename} 被其他程序占用（可能正用 Excel 打开），请关闭后重试")
        return False


def list_float(l):
    return "[" + ",".join(str(x) for x in l) + "]" if l else ""


def list_long(l):
    return "[" + ",".join(str(x) for x in l) + "]" if l else ""


def list_str(l):
    return "[" + ",".join('"' + s + '"' for s in l) + "]" if l else ""


def main(json_path):
    ensure_raw()
    d = json.load(open(json_path, encoding="utf-8"))
    pid = d["participantID"]
    print(f"导出 participantID = {pid}, cultureGroup = {d.get('cultureGroup')}")

    # 1) participants.csv
    append_csv("participants.csv",
               ["participantID", "cultureGroup", "age", "educationLevel", "vrExperience", "englishProficiency"],
               [[pid, d.get("cultureGroup"), d.get("UserAge"), d.get("educationLevel"), d.get("vrExperience"), d.get("englishProficiency")]])

    # 2) SART
    sart = d.get("SARTTrialList") or []
    append_csv("sart_trials.csv",
               ["participantID", "trialIndex", "digit", "isNoGo", "pressed", "reactionTime", "correct", "stimulusOnsetUnixMs", "responseUnixMs"],
               [[pid, t["trialIndex"], t["digit"], t["isNoGo"], t["pressed"], t["reactionTime"], t["correct"], t["stimulusOnsetUnixMs"], t["responseUnixMs"]] for t in sart])
    s = d.get("SARTSummary")
    if s:
        append_csv("sart_summary.csv",
                   ["participantID", "totalTrials", "noGoCount", "goCount", "noGoCorrectCount", "noGoCommissionCount", "goOmissionCount", "goReactionTimeMean", "goReactionTimeCV", "scoreCorrectInhibition", "scoreCV", "scoreOmission", "totalScore"],
                   [[pid, s["totalTrials"], s["noGoCount"], s["goCount"], s["noGoCorrectCount"], s["noGoCommissionCount"], s["goOmissionCount"], s["goReactionTimeMean"], s["goReactionTimeCV"], s["scoreCorrectInhibition"], s["scoreCV"], s["scoreOmission"], s["totalScore"]]])

    # 3) Stroop
    st = d.get("StroopTrialList") or []
    append_csv("stroop_trials.csv",
               ["participantID", "trialIndex", "word", "fontColor", "isCongruent", "responseColor", "reactionTime", "correct", "stimulusOnsetUnixMs", "responseUnixMs"],
               [[pid, t["trialIndex"], t["word"], t["fontColor"], t["isCongruent"], t["responseColor"], t["reactionTime"], t["correct"], t["stimulusOnsetUnixMs"], t["responseUnixMs"]] for t in st])
    s = d.get("StroopSummary")
    if s:
        append_csv("stroop_summary.csv",
                   ["participantID", "totalTrials", "correctCount", "accuracyRate", "congruentRTMean", "incongruentRTMean", "interferenceRT", "interferenceRatio", "scoreAccuracy", "scoreInterference", "totalScore"],
                   [[pid, s["totalTrials"], s["correctCount"], s["accuracyRate"], s["congruentRTMean"], s["incongruentRTMean"], s["interferenceRT"], s["interferenceRatio"], s["scoreAccuracy"], s["scoreInterference"], s["totalScore"]]])

    # 4) Reading
    rt = d.get("ReadingTrialList") or []
    append_csv("reading_trials.csv",
               ["participantID", "trialIndex", "documentID", "documentTitle", "wordCount", "readingTime", "timeout", "completion", "textDisplayStartUnixMs", "readingEndUnixMs", "nextTrialReadyUnixMs"],
               [[pid, t["trialIndex"], t["documentID"], t["documentTitle"], t["wordCount"], t["readingTime"], t["timeout"], t["completion"], t["textDisplayStartUnixMs"], t["readingEndUnixMs"], t["nextTrialReadyUnixMs"]] for t in rt])
    s = d.get("ReadingSummary")
    if s:
        append_csv("reading_summary.csv",
                   ["participantID", "totalDocuments", "totalReadingTime", "averageReadingTime", "timeoutCount", "completedCount"],
                   [[pid, s["totalDocuments"], s["totalReadingTime"], s["averageReadingTime"], s["timeoutCount"], s["completedCount"]]])
    raoi = d.get("ReadingAOIList") or []
    append_csv("reading_aoi_metadata.csv",
               ["participantID", "documentID", "documentTitle", "paragraphIndex", "culture", "minX", "maxX", "minY", "maxY"],
               [[pid, a.get("documentID", ""), a.get("documentTitle", ""), a.get("paragraphIndex", ""), a.get("culture", ""), a["minX"], a["maxX"], a["minY"], a["maxY"]] for a in raoi])

    # 5) Search (retrieval judgments)
    sq = d.get("SearchQueryList") or []
    append_csv("search_queries.csv",
               ["participantID", "queryId", "queryText", "queryStartUnixMs", "queryEndUnixMs", "queryDuration", "timeout"],
               [[pid, q["queryId"], q["queryText"], q["queryStartUnixMs"], q["queryEndUnixMs"], q["queryDuration"], q["timeout"]] for q in sq])
    sj = d.get("SearchResultJudgmentList") or []
    append_csv("search_results_judgments.csv",
               ["participantID", "queryId", "rank", "docId", "fromPersonalMemory", "bm25Score", "participantJudgment", "judgmentTime", "judgmentTimestampUnixMs", "standardRelevance", "judgmentCorrect"],
               [[pid, r["queryId"], r["rank"], r["docId"], r["fromPersonalMemory"], r["bm25Score"], r["participantJudgment"], r["judgmentTime"], r["judgmentTimestampUnixMs"], r["standardRelevance"], r["judgmentCorrect"]] for r in sj])
    saoi = d.get("SearchResultAOIList") or []
    append_csv("result_aoi_metadata.csv",
               ["participantID", "queryId", "rank", "docId", "minX", "maxX", "minY", "maxY"],
               [[pid, a["queryId"], a["rank"], a["docId"], a["minX"], a["maxX"], a["minY"], a["maxY"]] for a in saoi])

    # 6) Book search (Scene 3; not yet part of the eye-movement analysis, but data is exported anyway)
    bt = d.get("BookSearchTrialList") or []
    append_csv("book_search_trials.csv",
               ["participantID", "trialIndex", "keyword", "isPractice", "targetBookID", "targetGridPosition", "targetFound", "timeToFind", "timeout", "errorGrabs", "totalTrialTime", "trialStartUnixMs", "searchStartUnixMs", "trialEndUnixMs", "randomSeed", "keywordPosition", "grabTimestamps", "grabbedBookIDs", "grabUnixTimestamps", "bookLayout", "bookMetadata"],
               [[pid, t["trialIndex"], t["keyword"], t["isPractice"], t["targetBookID"], t["targetGridPosition"], t["targetFound"], t["timeToFind"], t["timeout"], t["errorGrabs"], t["totalTrialTime"], t["trialStartUnixMs"], t["searchStartUnixMs"], t["trialEndUnixMs"], t["randomSeed"], t["keywordPosition"], list_float(t.get("grabTimestamps")), list_str(t.get("grabbedBookIDs")), list_long(t.get("grabUnixTimestamps")), t.get("bookLayout", ""), t.get("bookMetadata", "")] for t in bt])
    s = d.get("BookSearchSummary")
    if s:
        append_csv("book_search_summary.csv",
                   ["participantID", "totalTrials", "foundCount", "timeoutCount", "totalErrorGrabs", "foundScore", "errorPenalty", "bonus", "totalScore"],
                   [[pid, s["totalTrials"], s["foundCount"], s["timeoutCount"], s["totalErrorGrabs"], s["foundScore"], s["errorPenalty"], s["bonus"], s["totalScore"]]])

    # 7) Eye data (split by PhaseTag)
    eye = d.get("EyeMovementDataPointList") or []
    eye_header = ["participantID", "UnixMs", "TimeStampStr", "gazeX", "gazeY", "EyeSpeed", "PhaseTag", "AOIId", "inAOI", "gazeLocalX", "gazeLocalY"]
    def eye_row(e):
        gp = e.get("ScreenSpaceGazePoint") or {}
        return [pid, e["UnixMs"], e["TimeStampStr"], gp.get("x", 0), gp.get("y", 0), e["EyeSpeed"], e.get("PhaseTag", ""), e.get("AOIId", ""), e["InAOI"], e["GazeLocalX"], e["GazeLocalY"]]
    append_csv("eye_reading.csv", eye_header, [eye_row(e) for e in eye if e.get("PhaseTag") == "Reading"])
    append_csv("eye_booksearch.csv", eye_header, [eye_row(e) for e in eye if e.get("PhaseTag") == "BookSearch"])
    append_csv("eye_search.csv", eye_header, [eye_row(e) for e in eye if e.get("PhaseTag") == "SearchJudgment"])
    append_csv("eye_global.csv", eye_header, [eye_row(e) for e in eye])

    print("✅ 导出完成")


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print("用法: python Tools/export_json_to_csv.py <json路径>")
        sys.exit(1)
    main(sys.argv[1])
